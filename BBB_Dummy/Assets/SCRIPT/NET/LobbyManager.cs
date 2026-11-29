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
    [Tooltip("BattleButtonが別パネルの子にある場合でも、自動でルートCanvas直下・最前面に移動して全画面で共通表示する")]
    [SerializeField] private bool detachStartButtonToRootCanvas = true;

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
    private bool wasTextInputFocusedLastFrame;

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
        EnsureStartButtonInFront();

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

    private void EnsureStartButtonInFront()
    {
        if (startButton == null || !detachStartButtonToRootCanvas) return;

        Canvas parentCanvas = startButton.GetComponentInParent<Canvas>(true);
        if (parentCanvas == null) return;

        Canvas rootCanvas = parentCanvas.rootCanvas;
        if (rootCanvas == null) return;

        if (startButton.transform.parent != rootCanvas.transform)
        {
            startButton.transform.SetParent(rootCanvas.transform, worldPositionStays: true);
        }

        startButton.transform.SetAsLastSibling();
    }

    public void RefreshHostAuthorityUI()
    {
        EnsureCourseSettingsReference();
        EnsureLobbyMenuReference();
        EnsureStartButtonInFront();

        bool isHost = IsLocalPlayerHost();

        if (courseSettingsTabs != null)
            courseSettingsTabs.SetEditable(isHost);

        UpdateStartButtonVisibility();

        if (startButton != null)
        {
            startButton.interactable = CanStartMatch();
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

    private bool HasEnabledCourses()
    {
        EnsureCourseSettingsReference();
        if (courseSettingsTabs == null) return true;
        return courseSettingsTabs.HasEnabledCourses;
    }

    private bool CanStartMatch()
    {
        return IsLocalPlayerHost() && !isStartingMatch && AreAllPlayersReady() && HasEnabledCourses();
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

        if (shouldShow)
        {
            EnsureStartButtonInFront();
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

    public void OnReceiveTournamentSettingsFromHost(string settingsJson)
    {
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
        if (lastReadyToggleFrame == Time.frameCount) return;

        if (localPlayer == null) FindLocalPlayer();
        if (localPlayer == null || localPlayer.Object == null || !localPlayer.Object.IsValid || !localPlayer.IsPlayerSpawned)
            return;

        lastReadyToggleFrame = Time.frameCount;
        localPlayer.RpcSetReady(!localPlayer.IsReady);

        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
        {
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected.GetComponent<TMP_InputField>() == null && selected.GetComponent<InputField>() == null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        UpdateReadyUI();
    }

    private bool IsTextInputCurrentlyFocused()
    {
        if (EventSystem.current == null) return false;

        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy) return false;

        var tmpInput = selected.GetComponent<TMP_InputField>();
        if (tmpInput != null && tmpInput.isFocused) return true;

        var legacyInput = selected.GetComponent<InputField>();
        if (legacyInput != null && legacyInput.isFocused) return true;

        return false;
    }

    private bool IsDropdownCurrentlyExpanded()
    {
        if (EventSystem.current == null) return false;

        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy) return false;

        var tmpDropdown = selected.GetComponentInParent<TMP_Dropdown>();
        if (tmpDropdown != null && tmpDropdown.IsExpanded) return true;

        return false;
    }

    private void HandleReadyShortcutInput()
    {
        bool isTextInputFocusedNow = IsTextInputCurrentlyFocused();

        if (!enableEnterKeyForReady || isStartingMatch || Keyboard.current == null)
        {
            wasTextInputFocusedLastFrame = isTextInputFocusedNow;
            return;
        }

        bool enterPressed =
            Keyboard.current.enterKey.wasPressedThisFrame ||
            Keyboard.current.numpadEnterKey.wasPressedThisFrame;

        if (enterPressed &&
            !isTextInputFocusedNow &&
            !wasTextInputFocusedLastFrame &&
            !IsDropdownCurrentlyExpanded())
        {
            if (readyButton == null || readyButton.interactable)
            {
                ToggleReady();
            }
        }

        wasTextInputFocusedLastFrame = isTextInputFocusedNow;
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
            startButton.interactable = CanStartMatch();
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
        if (!CanStartMatch()) return;

        if (!gameManagerPrefab.IsValid)
        {
            Debug.LogError("[LobbyManager] GameManagerプレハブが設定されていません。");
            return;
        }

        EnsureLobbyMenuReference();
        if (lobbyMenuUI != null)
        {
            lobbyMenuUI.ApplyCurrentSessionSettings();
        }

        TournamentSettingsData validated = null;
        if (courseSettingsTabs != null)
        {
            if (!courseSettingsTabs.HasEnabledCourses) return;

            validated = courseSettingsTabs.BuildValidatedSettings(checkBuildSettings: true);
            if (validated.enabledSceneNames == null || validated.enabledSceneNames.Count == 0)
            {
                Debug.LogError("[LobbyManager] ロード可能な有効コースが1つもありません。Build Settingsを確認してください。");
                return;
            }

            latestSettingsJson = validated.ToJson();
            RpcBroadcastTournamentSettings(latestSettingsJson);
        }

        isStartingMatch = true;
        if (startButton != null) startButton.interactable = false;

        NetworkObject gmObj = Runner.Spawn(gameManagerPrefab);
        GameManager gm = gmObj != null ? gmObj.GetComponent<GameManager>() : null;

        if (gm == null)
        {
            Debug.LogError("[LobbyManager] GameManagerコンポーネントの取得に失敗しました。");
            isStartingMatch = false;
            RefreshHostAuthorityUI();
            return;
        }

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