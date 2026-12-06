using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance { get; private set; }

    public enum GameState { Waiting, Countdown, Playing, HoleResult, GameResult }

    // --- ネットワーク同期変数 ---
    [Networked] public GameState CurrentState { get; set; }
    [Networked] public int CurrentHole { get; set; } = 1;
    [Networked] public int MaxHoles { get; set; } = 3;
    [Networked] public TickTimer StateTimer { get; set; }
    [Networked] public NetworkBool IsFirstHitClaimed { get; set; }

    [Header("設定")]
    [SerializeField] private int defaultMaxHoles = 3;

    // UIアニメーションの「3, 2, 1, GO! (消滅)」の全演出時間(4.2秒)に合わせて設定
    [SerializeField] private float countdownTime = 3.0f;
    [SerializeField] private float holeTimeLimit = 120f; // 1ホールの制限時間
    [SerializeField] private float resultTime = 10f; // リザルト画面の表示時間

    [Header("シーン遷移設定（フォールバック用）")]
    [Tooltip("CourseSettings未指定時に使用するデフォルトのシーン一覧")]
    [SerializeField] private List<string> holeSceneNames = new List<string>();
    [SerializeField] private string lobbySceneName = "LobbyScene";

    [Header("Course Database")]
    [SerializeField] private CourseDatabase courseDatabase;

    // FusionのNetworkDictionaryを使用して全クライアントにスコアを同期
    [Networked, Capacity(10)]
    public NetworkDictionary<PlayerRef, NetworkPlayerData> PlayerDatas { get; }

    [Networked, Capacity(10)]
    private NetworkDictionary<PlayerRef, NetworkBool> IntroReadyPlayers { get; }

    [Networked, Capacity(10)]
    private NetworkDictionary<PlayerRef, NetworkBool> SpawnedPlayers { get; }

    private float holeStartTime;
    private readonly List<string> tournamentCourseQueue = new();
    [Networked] public NetworkBool IsTournamentRunning { get; set; }

    public int CurrentHoleNumber => CurrentHole;
    public int TotalHoles => MaxHoles;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject); // シーン遷移しても破棄させない
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public override void Spawned()
    {
        Debug.Log(
            $"[GameManager Spawned] " +
            $"IsServer={Runner.IsServer}, " +
            $"LocalPlayer={Runner.LocalPlayer}, " +
            $"PlayerName={PlayerNameData.CurrentName}"
        );

        if (HasStateAuthority)
        {
            CurrentState = GameState.Waiting;
        }

        RpcSetPlayerName(
            Runner.LocalPlayer,
            PlayerNameData.CurrentName
        );
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RpcSetPlayerName(PlayerRef player, string name)
    {
        if (PlayerDatas.TryGet(player, out var data))
        {
            data.PlayerName = name;
            PlayerDatas.Set(player, data);
        }
        else
        {
            PlayerDatas.Add(player, new NetworkPlayerData
            {
                PlayerRef = player,
                PlayerName = name,
                TotalScore = 0
            });
        }
    }

    /// <summary>既存呼び出しとの互換用（Inspectorのデフォルト設定で開始）</summary>
    public bool StartTournament()
    {
        return StartTournament(null, shuffleCourses: false);
    }

    /// <summary>
    /// ロビーから呼ばれる：コース設定を反映したトーナメント全体の開始
    /// </summary>
    public bool StartTournament(TournamentSettingsData rawSettings, bool shuffleCourses = true)
    {
        if (!HasStateAuthority)
        {
            Debug.LogWarning("[GameManager] 非ホストからの StartTournament 呼び出しを拒否しました。");
            return false;
        }

        if (IsTournamentRunning)
        {
            Debug.LogWarning("[GameManager] すでにトーナメントが進行中です。");
            return false;
        }

        List<string> pool;
        int requestedHoles;

        if (rawSettings != null)
        {
            TournamentSettingsData validated = rawSettings.Sanitize(courseDatabase, checkBuildSettings: true);
            pool = new List<string>(validated.enabledSceneNames);
            requestedHoles = validated.holeCount;
        }
        else
        {
            pool = new List<string>(holeSceneNames);
            requestedHoles = defaultMaxHoles;
        }

        if (pool.Count == 0)
        {
            Debug.LogError("[GameManager] 有効なマップシーンが存在しないため開始を中止しました。");
            return false;
        }

        if (shuffleCourses)
        {
            Shuffle(pool);
        }

        tournamentCourseQueue.Clear();
        int targetHoles = Mathf.Clamp(requestedHoles, 1, pool.Count);
        for (int i = 0; i < targetHoles; i++)
        {
            tournamentCourseQueue.Add(pool[i]);
        }

        CurrentHole = 1;
        MaxHoles = tournamentCourseQueue.Count;
        IsTournamentRunning = true;

        // ロビーにいる全員をデータに登録
        foreach (var player in Runner.ActivePlayers)
        {
            RegisterPlayer(player);
        }

        UpdateSessionInGameProperty(true);

        Debug.Log($"[GameManager] トーナメント開始: {MaxHoles}ホール / コース順: {string.Join(" -> ", tournamentCourseQueue)}");

        CurrentState = GameState.Waiting;
        LoadingUI.Instance?.SetNextMessage("コースへ移動中...");
        LoadScene(tournamentCourseQueue[0]);
        return true;
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void UpdateSessionInGameProperty(bool isInGame)
    {
        if (!HasStateAuthority || Runner == null || !Runner.IsRunning || !Runner.SessionInfo.IsValid)
            return;

        var props = new Dictionary<string, SessionProperty>();
        foreach (var kvp in Runner.SessionInfo.Properties)
        {
            props[kvp.Key] = kvp.Value;
        }
        props[MatchmakingKeys.IS_IN_GAME] = isInGame;
        Runner.SessionInfo.UpdateCustomProperties(props);
    }

    public bool AllPlayersSpawned
    {
        get
        {
            if (Runner == null || !Runner.IsRunning || SpawnedPlayers.Count == 0)
                return false;
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (!SpawnedPlayers.TryGet(player, out NetworkBool spawned) || !spawned)
                    return false;
            }
            return true;
        }
    }

    public void BeginSpawnTracking()
    {
        if (!HasStateAuthority || Runner == null || !Runner.IsRunning)
            return;

        SpawnedPlayers.Clear();
        foreach (PlayerRef player in Runner.ActivePlayers)
        {
            bool alreadySpawned = Runner.GetPlayerObject(player) != null;
            SpawnedPlayers.Add(player, alreadySpawned);
        }

        Debug.Log($"[GameManager] Spawn追跡開始: {SpawnedPlayers.Count}人");
    }

    public void RegisterSpawnExpected(PlayerRef player)
    {
        if (!HasStateAuthority || !player.IsValid)
            return;
        if (!SpawnedPlayers.ContainsKey(player))
            SpawnedPlayers.Add(player, false);
    }

    public void ReportPlayerSpawned(PlayerRef player)
    {
        if (!HasStateAuthority || !player.IsValid)
            return;
        if (!SpawnedPlayers.ContainsKey(player))
            SpawnedPlayers.Add(player, false);
        SpawnedPlayers.Set(player, true);
        Debug.Log($"[GameManager] Spawn完了: {player}");
    }

    public void RemovePlayerFromSpawnTracking(PlayerRef player)
    {
        if (!HasStateAuthority)
            return;
        if (SpawnedPlayers.ContainsKey(player))
            SpawnedPlayers.Remove(player);
        if (IntroReadyPlayers.ContainsKey(player))
            IntroReadyPlayers.Remove(player);
    }

    public void InitializeHole()
    {
        if (!HasStateAuthority) return;

        CurrentState = GameState.Waiting;
        StateTimer = TickTimer.None;
        IsFirstHitClaimed = false;
        IntroReadyPlayers.Clear();

        foreach (PlayerRef player in Runner.ActivePlayers)
            IntroReadyPlayers.Add(player, false);

        Debug.Log($"第 {CurrentHole}/{MaxHoles} ホール準備完了。イントロ終了待ち ({IntroReadyPlayers.Count}人)");
    }

    // MapIntroControllerから各プレイヤーがローカルカメラ復帰完了時に呼び出す。
    public void ReportIntroFinished()
    {
        if (Runner == null || !Runner.IsRunning)
            return;

        RpcReportIntroFinished(Runner.LocalPlayer);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RpcReportIntroFinished(PlayerRef player)
    {
        if (!HasStateAuthority || CurrentState != GameState.Waiting)
            return;

        if (!Runner.ActivePlayers.Contains(player))
            return;

        if (!IntroReadyPlayers.ContainsKey(player))
            IntroReadyPlayers.Add(player, false);

        IntroReadyPlayers.Set(player, true);
        Debug.Log($"[GameManager] Intro ready: {player}");

        foreach (PlayerRef activePlayer in Runner.ActivePlayers)
        {
            if (!IntroReadyPlayers.TryGet(activePlayer, out NetworkBool ready) || !ready)
                return;
        }

        StartCountdown();
    }

    private void StartCountdown()
    {
        if (!HasStateAuthority || CurrentState != GameState.Waiting)
            return;

        CurrentState = GameState.Countdown;
        StateTimer = TickTimer.CreateFromSeconds(Runner, countdownTime);
        IsFirstHitClaimed = false;

        foreach (var kvp in PlayerDatas)
        {
            var data = kvp.Value;
            data.IsFinished = false;
            data.CurrentHoleScore = 0;
            PlayerDatas.Set(kvp.Key, data);
        }
        UnlockAllPlayersFromResult();
        Debug.Log($"第 {CurrentHole}/{MaxHoles} ホール開始カウントダウン！全員のカメラ復帰完了");
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;

        switch (CurrentState)
        {
            case GameState.Countdown:
                if (StateTimer.Expired(Runner))
                {
                    CurrentState = GameState.Playing;
                    StateTimer = TickTimer.CreateFromSeconds(Runner, holeTimeLimit);
                    holeStartTime = Time.time;
                    Debug.Log($"第 {CurrentHole}/{MaxHoles} ホールスタート！ 制限時間スタート");
                }
                break;

            case GameState.Playing:
                if (StateTimer.Expired(Runner) || CheckAllPlayersFinished())
                {
                    EndHole();
                }
                break;

            case GameState.HoleResult:
                if (StateTimer.Expired(Runner))
                {
                    ProceedToNextHoleOrFinish();
                }
                break;

            case GameState.GameResult:
                if (StateTimer.Expired(Runner))
                {
                    ReturnToLobby();
                }
                break;
        }
    }

    public void RegisterPinHit(PlayerRef player, int rawPinCount)
    {
        if (!HasStateAuthority || !PlayerDatas.TryGet(player, out var data)) return;
        if (data.IsFinished) return;

        float multiplier = 1.0f;
        if (!IsFirstHitClaimed)
        {
            IsFirstHitClaimed = true;
            multiplier = 1.5f;
            data.FirstPlaceCount++;
            Debug.Log($"Player {player} が最初のピン撃破！(1.5倍ボーナス・1位獲得)");

            if (CurrentState == GameState.Playing)
            {
                float? remainingTimeOrNull = StateTimer.RemainingTime(Runner);
                if (remainingTimeOrNull.HasValue && remainingTimeOrNull.Value > 40f)
                {
                    StateTimer = TickTimer.CreateFromSeconds(Runner, 40f);
                    Debug.Log("最初のプレイヤーがゴールしたため、残り時間を40秒に短縮しました！");
                }
            }
        }

        int finalScore = Mathf.RoundToInt(rawPinCount * multiplier);
        data.CurrentHoleScore = finalScore;
        data.TotalScore += finalScore;

        if (finalScore > data.BestHoleScore)
            data.BestHoleScore = finalScore;

        if (rawPinCount > 0) data.PinHitCount++;

        float finishTime = Time.time - holeStartTime;
        data.TotalFinishTime += finishTime;
        data.FinishedHolesCount++;
        data.IsFinished = true;

        PlayerDatas.Set(player, data);

        Debug.Log(
            $"Player {player} Finish! " +
            $"Score={finalScore}, " +
            $"FinishTime={finishTime:F2}s, " +
            $"Average={data.AverageFinishTime:F2}s"
        );

        if (CheckAllPlayersFinished())
        {
            EndHole();
        }
    }

    private bool CheckAllPlayersFinished()
    {
        if (PlayerDatas.Count == 0) return false;

        foreach (var kvp in PlayerDatas)
        {
            if (!kvp.Value.IsFinished) return false;
        }
        return true;
    }

    private void EndHole()
    {
        StateTimer = TickTimer.CreateFromSeconds(Runner, resultTime);

        if (CurrentHole < tournamentCourseQueue.Count)
        {
            CurrentState = GameState.HoleResult;
            Debug.Log($"第 {CurrentHole}/{MaxHoles} ホール終了！「次のホールまで」表示中");
        }
        else
        {
            CurrentState = GameState.GameResult;
            Debug.Log("全ホール終了！「ロビー帰還まで」表示中");
        }
        LockAllPlayersForResult();
    }

    private void ProceedToNextHoleOrFinish()
    {
        CurrentState = GameState.Waiting;

        if (CurrentHole < tournamentCourseQueue.Count)
        {
            string nextScene = tournamentCourseQueue[CurrentHole];
            CurrentHole++;
            LoadingUI.Instance?.SetNextMessage($"HOLE {CurrentHole} へ移動中...");
            LoadScene(nextScene);
        }
        else
        {
            CurrentState = GameState.GameResult;
            StateTimer = TickTimer.CreateFromSeconds(Runner, resultTime);
            LockAllPlayersForResult();
            Debug.Log("全ホール終了！最終リザルト表示");
        }
    }

    private void LockAllPlayersForResult()
    {
        if (!HasStateAuthority || Runner == null || !Runner.IsRunning) return;

        foreach (var player in Runner.ActivePlayers)
        {
            var playerObj = Runner.GetPlayerObject(player);
            if (playerObj != null && playerObj.TryGetComponent(out PlayerMovement movement))
            {
                movement.BeginResultLock();
            }
        }
    }

    private void UnlockAllPlayersFromResult()
    {
        if (!HasStateAuthority || Runner == null || !Runner.IsRunning) return;

        foreach (var player in Runner.ActivePlayers)
        {
            var playerObj = Runner.GetPlayerObject(player);
            if (playerObj != null && playerObj.TryGetComponent(out PlayerMovement movement))
            {
                movement.ClearResultLock();
            }
        }
    }

    private void ReturnToLobby()
    {
        IsTournamentRunning = false;
        CurrentState = GameState.Waiting;

        if (HasStateAuthority)
        {
            UpdateSessionInGameProperty(false);

            foreach (var player in Runner.ActivePlayers)
            {
                var playerObj = Runner.GetPlayerObject(player);
                if (playerObj != null)
                {
                    Runner.Despawn(playerObj);
                    Runner.SetPlayerObject(player, null);
                }
            }
        }
        LoadingUI.Instance?.SetNextMessage("ロビーへ帰還中...");
        LoadScene(lobbySceneName);
        Runner.Despawn(Object); // GameManager自身の破棄
    }

    private void LoadScene(string scenePathOrName)
    {
        int index = ResolveBuildIndex(scenePathOrName);
        if (index >= 0)
        {
            Runner.LoadScene(SceneRef.FromIndex(index));
        }
        else
        {
            Debug.LogError($"シーン '{scenePathOrName}' がBuild Settingsに登録されていません。");
        }
    }

    private static int ResolveBuildIndex(string scenePathOrName)
    {
        if (string.IsNullOrEmpty(scenePathOrName)) return -1;

        int directIndex = SceneUtility.GetBuildIndexByScenePath(scenePathOrName);
        if (directIndex >= 0) return directIndex;

        string targetName = Path.GetFileNameWithoutExtension(scenePathOrName);
        int count = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < count; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (string.Equals(Path.GetFileNameWithoutExtension(path), targetName, System.StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    public void RegisterPlayer(PlayerRef player)
    {
        if (!PlayerDatas.ContainsKey(player))
        {
            PlayerDatas.Add(player, new NetworkPlayerData { PlayerRef = player, TotalScore = 0 });
        }
    }

    public void RegisterShot(PlayerRef player)
    {
        if (!HasStateAuthority) return;
        if (!PlayerDatas.TryGet(player, out var data)) return;

        data.ShotsToGoal++;
        PlayerDatas.Set(player, data);
    }

    public void RegisterHitDistance(PlayerRef player, float distance)
    {
        if (!HasStateAuthority) return;
        if (!PlayerDatas.TryGet(player, out var data)) return;

        if (distance > data.MaxHitDistance)
            data.MaxHitDistance = distance;

        PlayerDatas.Set(player, data);
    }

    public void RecordItemPickup(PlayerRef player)
    {
        if (!HasStateAuthority) return;

        if (PlayerDatas.TryGet(player, out var data))
        {
            data.ItemCount++;
            PlayerDatas.Set(player, data);
            Debug.Log($"[Stats] Player {player} がアイテムを獲得！ 総獲得数: {data.ItemCount}");
        }
        else
        {
            Debug.LogWarning($"[Stats] Player {player} のデータが見つかりません(ItemPickup)。");
        }
    }

    public void RecordItemUse(PlayerRef player)
    {
        if (!HasStateAuthority) return;

        if (PlayerDatas.TryGet(player, out var data))
        {
            data.KnockoutAttempts++;
            PlayerDatas.Set(player, data);
            Debug.Log($"[Stats] Player {player} が妨害アイテムを使用！ 試行回数: {data.KnockoutAttempts}");
        }
    }

    public void RecordInterference(PlayerRef player)
    {
        if (!HasStateAuthority) return;

        if (PlayerDatas.TryGet(player, out var data))
        {
            data.InterferenceCount++;
            data.KnockoutSuccesses++;
            PlayerDatas.Set(player, data);
            Debug.Log($"[Stats] Player {player} の妨害が成功！ ノックアウト成功数: {data.KnockoutSuccesses} / 率: {data.KnockoutRate:F2}");
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}