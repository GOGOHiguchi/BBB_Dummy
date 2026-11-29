using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LobbyManager : NetworkBehaviour
{
    [Header("UI参照")]
    [SerializeField] private Button readyButton;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text statusText;

    [Header("ゲームマネージャー設定")]
    [Tooltip("試合へ遷移する際にスポーンさせるGameManagerのプレハブ")]
    [SerializeField] private NetworkPrefabRef gameManagerPrefab;

    [Header("Course Settings連携")]
    [SerializeField] private CourseSettingsTabs courseSettingsTabs;

    private PlayerMovement localPlayer;
    private bool isStartingMatch;
    private string latestSettingsJson;

    private void OnEnable()
    {
        EnsureCourseSettingsReference();
    }

    private void OnDisable()
    {
        if (courseSettingsTabs != null)
            courseSettingsTabs.OnSettingsChangedByHost -= HandleHostSettingsChanged;
    }

    private void EnsureCourseSettingsReference()
    {
        if (courseSettingsTabs == null)
        {
            // 非アクティブなオブジェクトも含めてシーン内から自動検索
            courseSettingsTabs = FindFirstObjectByType<CourseSettingsTabs>(FindObjectsInactive.Include);
        }

        if (courseSettingsTabs != null)
        {
            // 二重登録を防ぎつつイベントを購読
            courseSettingsTabs.OnSettingsChangedByHost -= HandleHostSettingsChanged;
            courseSettingsTabs.OnSettingsChangedByHost += HandleHostSettingsChanged;
        }
    }

    public override void Spawned()
    {
        EnsureCourseSettingsReference();

        Debug.Log(
            $"[LobbyManager.Spawned] IsServer={Runner.IsServer}, " +
            $"ObjectValid={Object != null && Object.IsValid}, " +
            $"CourseSettingsTabs={(courseSettingsTabs != null ? courseSettingsTabs.name : "NULL")}"
        );

        if (startButton != null)
        {
            startButton.gameObject.SetActive(Runner.IsServer);
            startButton.onClick.RemoveListener(OnStartGameClicked);
            startButton.onClick.AddListener(OnStartGameClicked);
        }

        if (readyButton != null)
        {
            readyButton.onClick.RemoveListener(OnReadyClicked);
            readyButton.onClick.AddListener(OnReadyClicked);
        }

        RefreshHostAuthorityUI();
        FindLocalPlayer();

        if (!IsLocalPlayerHost())
        {
            RpcRequestCurrentSettings(Runner.LocalPlayer);
        }
    }

    public void RefreshHostAuthorityUI()
    {
        EnsureCourseSettingsReference();

        bool isHost = IsLocalPlayerHost();
        Debug.Log($"[LobbyManager.RefreshHostAuthorityUI] isHost={isHost}, tabs={(courseSettingsTabs != null ? courseSettingsTabs.name : "NULL")}");

        if (courseSettingsTabs != null)
            courseSettingsTabs.SetEditable(isHost);

        if (startButton != null)
        {
            startButton.gameObject.SetActive(isHost);
            startButton.interactable = isHost && !isStartingMatch && AreAllPlayersReady();
        }

        if (isHost && courseSettingsTabs != null)
        {
            HandleHostSettingsChanged(courseSettingsTabs.BuildValidatedSettings(checkBuildSettings: false));
        }
    }

    private bool IsLocalPlayerHost()
    {
        return Object != null && Object.IsValid && Runner != null && Runner.IsRunning && Runner.IsServer;
    }

    private void HandleHostSettingsChanged(TournamentSettingsData settings)
    {
        if (!IsLocalPlayerHost() || settings == null) return;

        latestSettingsJson = settings.ToJson();
        RpcBroadcastTournamentSettings(latestSettingsJson);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RpcBroadcastTournamentSettings(string settingsJson)
    {
        OnReceiveTournamentSettingsFromHost(settingsJson);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RpcRequestCurrentSettings(PlayerRef requester)
    {
        if (!IsLocalPlayerHost() || !requester.IsValid) return;

        if (string.IsNullOrEmpty(latestSettingsJson) && courseSettingsTabs != null)
        {
            latestSettingsJson = courseSettingsTabs
                .BuildValidatedSettings(checkBuildSettings: false)
                .ToJson();
        }

        if (!string.IsNullOrEmpty(latestSettingsJson))
        {
            RpcSendSettingsToTarget(requester, latestSettingsJson);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RpcSendSettingsToTarget([RpcTarget] PlayerRef target, string settingsJson)
    {
        OnReceiveTournamentSettingsFromHost(settingsJson);
    }

    /// <summary>
    /// ネットワーク経由でホストの設定を受信した際にクライアント側で反映する。
    /// </summary>
    public void OnReceiveTournamentSettingsFromHost(string settingsJson)
    {
        // ホスト自身が遅延パケットで自分の最新設定を巻き戻すのを防ぐ
        if (IsLocalPlayerHost()) return;
        if (courseSettingsTabs == null || string.IsNullOrEmpty(settingsJson)) return;

        var data = TournamentSettingsData.FromJson(settingsJson);
        courseSettingsTabs.ApplySyncedSettings(data);
    }

    private void FindLocalPlayer()
    {
        if (Object == null || !Object.IsValid || Runner == null || Runner.LocalPlayer == PlayerRef.None) return;

        NetworkObject playerObject = Runner.GetPlayerObject(Runner.LocalPlayer);
        if (playerObject != null)
        {
            localPlayer = playerObject.GetComponent<PlayerMovement>();
        }
    }

    private void OnReadyClicked()
    {
        if (localPlayer == null) FindLocalPlayer();
        if (localPlayer == null) return;

        localPlayer.RpcSetReady(!localPlayer.IsReady);
        UpdateReadyUI();
    }

    private void Update()
    {
        if (Object == null || !Object.IsValid || Runner == null || !Runner.IsRunning) return;
        UpdateReadyUI();
    }

    private void UpdateReadyUI()
    {
        if (Runner == null || !Runner.IsRunning) return;

        if (localPlayer == null || localPlayer.Object == null || !localPlayer.Object.IsValid)
        {
            FindLocalPlayer();
            return;
        }

        if (!localPlayer.Object.IsValid || !localPlayer.IsPlayerSpawned) return;

        if (statusText != null)
        {
            statusText.text = localPlayer.IsReady ? "READY!" : "NOT READY";
        }

        if (startButton != null && Runner.IsServer)
        {
            startButton.interactable = !isStartingMatch && AreAllPlayersReady();
        }
    }

    private bool AreAllPlayersReady()
    {
        if (Runner == null || !Runner.IsRunning) return false;

        foreach (PlayerRef player in Runner.ActivePlayers)
        {
            NetworkObject playerObject = Runner.GetPlayerObject(player);
            if (playerObject == null || !playerObject.IsValid) return false;

            PlayerMovement playerMovement = playerObject.GetComponent<PlayerMovement>();
            if (playerMovement == null || playerMovement.Object == null || !playerMovement.Object.IsValid) return false;
            if (!playerMovement.IsPlayerSpawned || !playerMovement.IsReady) return false;
        }

        return true;
    }

    private void OnStartGameClicked()
    {
        if (!IsLocalPlayerHost() || isStartingMatch) return;
        if (!AreAllPlayersReady()) return;

        if (!gameManagerPrefab.IsValid)
        {
            Debug.LogError("[LobbyManager] GameManagerプレハブが設定されていません。");
            return;
        }

        TournamentSettingsData validated = null;
        if (courseSettingsTabs != null)
        {
            validated = courseSettingsTabs.BuildValidatedSettings(checkBuildSettings: true);
            if (validated.enabledSceneNames == null || validated.enabledSceneNames.Count == 0)
            {
                Debug.LogError("[LobbyManager] ロード可能な有効コースが1つもありません。Build Settingsを確認してください。");
                return;
            }

            // 開始直前に最終確定設定をクライアントへ念押し同期
            latestSettingsJson = validated.ToJson();
            RpcBroadcastTournamentSettings(latestSettingsJson);
        }

        isStartingMatch = true;
        if (startButton != null) startButton.interactable = false;

        // GameManagerを先にスポーンして開始可否を確認する
        NetworkObject gmObj = Runner.Spawn(gameManagerPrefab);
        GameManager gm = gmObj != null ? gmObj.GetComponent<GameManager>() : null;

        if (gm == null)
        {
            Debug.LogError("[LobbyManager] GameManagerコンポーネントの取得に失敗しました。");
            isStartingMatch = false;
            RefreshHostAuthorityUI();
            return;
        }

        // ロビー用のプレイヤーオブジェクトを破棄
        foreach (var player in Runner.ActivePlayers)
        {
            var playerObj = Runner.GetPlayerObject(player);
            if (playerObj != null)
            {
                Runner.Despawn(playerObj);
                Runner.SetPlayerObject(player, null);
            }
        }

        bool started = gm.StartTournament(validated, shuffleCourses: true);
        if (!started)
        {
            Runner.Despawn(gmObj);
            isStartingMatch = false;
            RefreshHostAuthorityUI();
        }
    }
}