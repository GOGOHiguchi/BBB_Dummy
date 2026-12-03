using UnityEngine.InputSystem; 
using UnityEngine.EventSystems;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class TextChatUI : MonoBehaviour
{
    public static TextChatUI Instance { get; private set; }
    public static bool IsChatInputFocused { get; private set; }

    [Header("チャットログUI")]
    [SerializeField] private CanvasGroup chatLogCanvasGroup;
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Transform messageContainer;
    [SerializeField] private TMP_Text messagePrefab;

    [Header("入力UI")]
    [SerializeField] private GameObject inputAreaRoot;
    [SerializeField] private TMP_InputField chatInputField;
    [SerializeField] private Button sendButton;

    [Header("表示・フェード設定")]
    [SerializeField] private float displayDuration = 5f;
    [SerializeField] private float fadeDuration = 1f;
    [SerializeField] private int maxMessages = 30;
    [SerializeField] private int maxMessageLength = 100;

    [Header("操作設定")]
    [SerializeField] private Key openChatKey = Key.T;
    [SerializeField] private bool allowEnterToOpen = true;
    [SerializeField] private bool unlockCursorWhileTyping = true;

    [Header("終了判定")]
    [Tooltip("このシーンに戻ったらチャットUIを破棄します（空の場合は Build Index 0 で破棄）")]
    [SerializeField] private string titleSceneName = "Title";

    private readonly Queue<TMP_Text> _spawnedMessages = new Queue<TMP_Text>();
    private float _hideTimer;
    private bool _isInputOpen;
    private int _lastClosedFrame = -1;

    private CursorLockMode _prevLockMode;
    private bool _prevCursorVisible;
    private Coroutine _focusCoroutine;

    private void Awake()
    {
        // ロビーへ戻ってきた際などに重複生成されるのを防ぐ
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (chatInputField != null)
        {
            chatInputField.characterLimit = maxMessageLength;
            chatInputField.onSubmit.AddListener(OnInputSubmit);
        }

        if (sendButton != null)
        {
            sendButton.onClick.AddListener(SubmitCurrentInput);
        }

        // 初期状態はログ・入力欄ともに非表示
        if (chatLogCanvasGroup != null)
        {
            chatLogCanvasGroup.alpha = 0f;
            chatLogCanvasGroup.blocksRaycasts = false;
            chatLogCanvasGroup.interactable = false;
        }

        if (inputAreaRoot != null)
        {
            inputAreaRoot.SetActive(false);
        }

        IsChatInputFocused = false;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (Instance == this)
        {
            Instance = null;
            IsChatInputFocused = false;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool isTitleScene = string.IsNullOrEmpty(titleSceneName)
            ? scene.buildIndex == 0
            : scene.name == titleSceneName;

        if (isTitleScene)
        {
            Destroy(gameObject);
        }
    }

    private void Update()
    {
        // サーバー切断済み（NetworkRunnerが存在しない/停止）なら閉じる
        if (!HasActiveRunner())
        {
            if (_isInputOpen) CloseInput(false);
            return;
        }

        HandleInputToggle();
        UpdateFade();
    }

    private bool HasActiveRunner()
    {
        NetworkRunner runner = FindFirstObjectByType<NetworkRunner>();
        return runner != null && runner.IsRunning;
    }

    private void HandleInputToggle()
    {
        // キーボードが接続されていない場合は処理しない
        if (Keyboard.current == null) return;

        bool pressedToggleKey = openChatKey != Key.None &&
                                Keyboard.current[openChatKey].wasPressedThisFrame;

        if (!_isInputOpen)
        {
            if (Time.frameCount == _lastClosedFrame) return;

            bool pressedOpenKey = pressedToggleKey ||
                (allowEnterToOpen && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame));

            if (pressedOpenKey)
            {
                OpenInput();
            }
        }
        else
        {
            bool canCloseWithToggle = pressedToggleKey &&
                                    (chatInputField == null || string.IsNullOrEmpty(chatInputField.text));
            if (Keyboard.current.escapeKey.wasPressedThisFrame || canCloseWithToggle)
            {
                CloseInput(restoreCursor: true);
            }
        }
    }

    public void OpenInput()
    {
        if (_isInputOpen) return;

        _isInputOpen = true;
        IsChatInputFocused = true;

        if (unlockCursorWhileTyping)
        {
            _prevLockMode = Cursor.lockState;
            _prevCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (inputAreaRoot != null)
        {
            inputAreaRoot.SetActive(true);
        }

        if (chatInputField != null)
        {
            chatInputField.text = string.Empty;
        }

        if (_focusCoroutine != null)
        {
            StopCoroutine(_focusCoroutine);
        }
        _focusCoroutine = StartCoroutine(FocusInputNextFrame());
        // 入力中はログを表示状態にする
        ShowChatLog();
    }

    private IEnumerator FocusInputNextFrame()
    {
        yield return null;
        _focusCoroutine = null;

        if (_isInputOpen && chatInputField != null)
        {
            chatInputField.text = string.Empty;
            chatInputField.Select();
            chatInputField.ActivateInputField();
        }
    }

    public void CloseInput(bool restoreCursor = true)
    {
        if (!_isInputOpen) return;

        _isInputOpen = false;
        IsChatInputFocused = false;
        _lastClosedFrame = Time.frameCount;

        if (_focusCoroutine != null)
        {
            StopCoroutine(_focusCoroutine);
            _focusCoroutine = null;
        }

        if (chatInputField != null)
        {
            chatInputField.DeactivateInputField();
            chatInputField.text = string.Empty;
        }

        if (inputAreaRoot != null)
        {
            inputAreaRoot.SetActive(false);
        }

        if (unlockCursorWhileTyping && restoreCursor)
        {
            Cursor.lockState = _prevLockMode;
            Cursor.visible = _prevCursorVisible;
        }

        // 入力終了後にフェードアウトまでの猶予タイマーを再設定
        if (_spawnedMessages.Count > 0)
        {
            _hideTimer = displayDuration;
        }
    }

    private void OnInputSubmit(string text)
    {
        if (chatInputField != null && chatInputField.wasCanceled) return;

        var input = EventSystem.current?.currentInputModule?.input;
        if (input != null && !string.IsNullOrEmpty(input.compositionString)) return;

        SubmitCurrentInput();
    }

    public void SubmitCurrentInput()
    {
        if (chatInputField == null) return;

        string text = chatInputField.text.Trim();
        if (!string.IsNullOrEmpty(text) && PlayerMovement.LocalPlayer != null)
        {
            PlayerMovement.LocalPlayer.SendChatMessage(text);
        }

        CloseInput(restoreCursor: true);
    }

    public void AddMessage(string senderName, string message)
    {
        if (messagePrefab == null || messageContainer == null) return;

        TMP_Text item = Instantiate(messagePrefab, messageContainer);
        item.gameObject.SetActive(true);
        // 入力内の <color> などのタグ悪用を防ぐため <noparse> を使用
        item.text = $"<b><noparse>{senderName}</noparse></b>：<noparse>{message}</noparse>";

        _spawnedMessages.Enqueue(item);

        while (_spawnedMessages.Count > maxMessages)
        {
            TMP_Text oldest = _spawnedMessages.Dequeue();
            if (oldest != null)
            {
                Destroy(oldest.gameObject);
            }
        }

        // レイアウト更新後に最下部へスクロール
        Canvas.ForceUpdateCanvases();
        if (scrollRect != null)
        {
            scrollRect.verticalNormalizedPosition = 0f;
        }

        ShowChatLog();
    }

    private void ShowChatLog()
    {
        _hideTimer = displayDuration;

        if (chatLogCanvasGroup != null)
        {
            chatLogCanvasGroup.alpha = 1f;
        }
    }

    private void UpdateFade()
    {
        if (chatLogCanvasGroup == null) return;

        // 入力中は常に表示したままにする
        if (_isInputOpen)
        {
            chatLogCanvasGroup.alpha = 1f;
            return;
        }

        if (chatLogCanvasGroup.alpha <= 0f) return;

        if (_hideTimer > 0f)
        {
            _hideTimer -= Time.deltaTime;
            return;
        }

        float fadeSpeed = fadeDuration > 0f ? 1f / fadeDuration : 100f;
        chatLogCanvasGroup.alpha = Mathf.MoveTowards(chatLogCanvasGroup.alpha, 0f, fadeSpeed * Time.deltaTime);
    }
}