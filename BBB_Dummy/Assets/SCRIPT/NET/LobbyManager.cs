using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class LobbyManager : NetworkBehaviour
{
    public enum StartButtonDisplayMode
    {
        AlwaysInLobby,          // ロビー通常画面・メニュー・設定画面すべてをまたいで常時表示（ホストのみ）
        WhenMenuOrSettingsOpen, // メニューまたは対戦/コース設定が開いている間のみ表示（ホストのみ）
        WhenSettingsOpenOnly    // 対戦設定・コース設定のどちらかが開いている間のみ表示（ホストのみ）
    }

    [Header("UI参照")]
    [SerializeField] private Button readyButton;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text statusText;

    [Header("BattleButton（対戦開始）表示設定")]
    [SerializeField] private StartButtonDisplayMode startButtonDisplayMode = StartButtonDisplayMode.AlwaysInLobby;
    [Tooltip("同じ親Canvas内の他パネルより手前に表示する")]
    [SerializeField] private bool bringStartButtonToFront = true;

    [Header("Ready入力設定")]
    [SerializeField] private bool enableEnterKeyForReady = true;

    [Header("ゲームマネージャー設定")]
    [Tooltip("試合へ遷移する際にスポーンさせるGameManagerのプレハブ")]
    [SerializeField] private NetworkPrefabRef gameManagerPrefab;

    [Header("UI連携")]
    [SerializeField] private CourseSettingsTabs courseSettingsTabs;
    [SerializeField] private LobbyMenuUI lobbyMenuUI;

    private PlayerMovement localPlayer;
    private bool isStartingMatch;
    private string latestSettingsJson;
    private int lastReadyToggleFrame = -1;

    private void OnEnable()
    {
        EnsureCourseSettingsReference();
        EnsureLobbyMenuReference();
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
            courseSettingsTabs = FindFirstObjectByType<CourseSettingsTabs>(FindObjectsInactive.Include);
        }

        if (courseSettingsTabs != null)
        {
            courseSettingsTabs.OnSettingsChangedByHost -= HandleHostSettingsChanged;
            courseSettingsTabs.OnSettingsChangedByHost += HandleHostSettingsChanged;
        }
    }

    private void EnsureLobbyMenuReference()
    {
        if (lobbyMenuUI == null)
        {
            lobbyMenuUI = FindFirstObjectByType<LobbyMenuUI>(FindObjectsInactive.Include);
        }
    }

    public override void Spawned()
    {
        EnsureCourseSettingsReference();
        EnsureLobbyMenuReference();

        Debug.Log(
            $"[LobbyManager.Spawned] IsServer={Runner.IsServer}, " +
            $"ObjectValid={Object != null && Object.IsValid}, " +
            $"CourseSettingsTabs={(courseSettingsTabs != null ? courseSettingsTabs.name : "NULL")}"
        );

        if (startButton != null)
        {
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
        EnsureLobbyMenuReference();

        bool isHost = IsLocalPlayerHost();
        Debug.Log($"[LobbyManager.RefreshHostAuthorityUI] isHost={isHost}, tabs={(courseSettingsTabs != null ? courseSettingsTabs.name : "NULL")}");

        if (courseSettingsTabs != null)
            courseSettingsTabs.SetEditable(isHost);

        UpdateStartButtonVisibility();

        if (startButton != null)
        {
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

    private bool ShouldShowStartButton()
    {
        if (!IsLocalPlayerHost()) return false;

        switch (startButtonDisplayMode)
        {
            case StartButtonDisplayMode.AlwaysInLobby:
                return true;

            case StartButtonDisplayMode.WhenMenuOrSettingsOpen:
                EnsureLobbyMenuReference();
                return lobbyMenuUI != null && (lobbyMenuUI.IsMenuOpen || lobbyMenuUI.IsSettingsOpen);

            case StartButtonDisplayMode.WhenSettingsOpenOnly:
                EnsureLobbyMenuReference();
                return lobbyMenuUI != null && lobbyMenuUI.IsSettingsOpen;

            default:
                return true;
        }
    }

    private void UpdateStartButtonVisibility()
    {
        if (startButton == null) return;

        bool shouldShow = ShouldShowStartButton();
        if (startButton.gameObject.activeSelf != shouldShow)
        {
            startButton.gameObject.SetActive(shouldShow);
        }

        if (shouldShow && bringStartButtonToFront)
        {
            Transform buttonTransform = startButton.transform;
            if (buttonTransform.parent != null &&
                buttonTransform.GetSiblingIndex() != buttonTransform.parent.childCount - 1)
            {
                buttonTransform.SetAsLastSibling();
            }
        }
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
        ToggleReady();
    }

    private void ToggleReady()
    {
        // 同一フレーム内での二重実行（UI Submit と Enterキー検知の同時発火）を防止
        if (lastReadyToggleFrame == Time.frameCount) return;

        if (localPlayer == null) FindLocalPlayer();
        if (localPlayer == null || localPlayer.Object == null || !localPlayer.Object.IsValid || !localPlayer.IsPlayerSpawned)
            return;

        lastReadyToggleFrame = Time.frameCount;
        localPlayer.RpcSetReady(!localPlayer.IsReady);

        // Readyボタンが選択状態のままだと次回Enter時にUI Submitと競合しやすいため選択解除
        if (EventSystem.current != null &&
            readyButton != null &&
            EventSystem.current.currentSelectedGameObject == readyButton.gameObject)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        UpdateReadyUI();
    }

    private void HandleReadyShortcutInput()
    {
        if (!enableEnterKeyForReady || isStartingMatch) return;
        if (Keyboard.current == null) return;

        bool enterPressed =
            Keyboard.current.enterKey.wasPressedThisFrame ||
            Keyboard.current.numpadEnterKey.wasPressedThisFrame;

        if (!enterPressed) return;

        if (IsBlockedByFocusedUI()) return;

        if (readyButton != null && !readyButton.interactable) return;

        ToggleReady();
    }

    private bool IsBlockedByFocusedUI()
    {
        if (EventSystem.current == null) return false;

        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy) return false;

        // ルーム名などの文字入力中はEnterでReadyを切り替えない
        var tmpInput = selected.GetComponent<TMP_InputField>();
        if (tmpInput != null && tmpInput.isFocused) return true;

        var legacyInput = selected.GetComponent<InputField>();
        if (legacyInput != null && legacyInput.isFocused) return true;

        // Readyボタン以外のボタン・ドロップダウン選択中にEnterを押した際の競合を防ぐ
        if (readyButton == null || selected != readyButton.gameObject)
        {
            if (selected.GetComponent<Button>() != null ||
                selected.GetComponent<TMP_Dropdown>() != null ||
                selected.GetComponent<Dropdown>() != null)
            {
                return true;
            }
        }

        return false;
    }

    private void Update()
    {
        if (Object == null || !Object.IsValid || Runner == null || !Runner.IsRunning) return;

        HandleReadyShortcutInput();
        UpdateStartButtonVisibility();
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

        // 設定画面を閉じずに直接BattleButtonを押した場合でもルーム設定を反映
        EnsureLobbyMenuReference();
        if (lobbyMenuUI != null)
        {
            lobbyMenuUI.ApplyCurrentSessionSettings();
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