using System;
using System.Collections;
using BBB.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LoadingUI : MonoBehaviour
{
    public static LoadingUI Instance { get; private set; }

    [Header("UI参照")]
    [SerializeField] private GameObject loadingPanel;
    [SerializeField] private BowlingScreenTransition screenTransition;
    [SerializeField] private Slider progressSlider;
    [SerializeField] private TMP_Text percentageText;
    [SerializeField] private TMP_Text messageText;

    [Header("ランダム背景設定（任意）")]
    [SerializeField] private Image randomBgImage;
    [SerializeField] private Sprite[] loadingSprites;

    [Header("アニメーション・進捗設定")]
    [SerializeField] private string defaultMessage = "Now Loading";
    [Tooltip("ドットが切り替わる間隔（秒）")]
    [SerializeField] private float dotInterval = 0.4f;
    [Tooltip("0%〜95%までの目安時間（秒）。Fusion遷移なら3〜5秒が自然です")]
    [SerializeField] private float estimatedLoadDuration = 3.5f;
    [SerializeField] private float completeHoldDuration = 0.2f;

    public static bool IsLoadingOrTransitioning =>
        Instance != null && (Instance._isShowing || Instance._isTransitioning);

    private bool _isShowing;
    private bool _isTransitioning;
    private bool _isFusionSceneLoading;
    private float _currentProgress; // 0〜100 で管理
    private string _baseMessage;
    private string _nextSceneMessage;

    private Coroutine _dotCoroutine;
    private Coroutine _progressCoroutine;
    private Coroutine _completeCoroutine;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (loadingPanel != null)
            loadingPanel.SetActive(false);

        if (screenTransition != null && screenTransition.TryGetComponent<CanvasGroup>(out var cg))
        {
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
        }
    }

    public void SetNextMessage(string message)
    {
        _nextSceneMessage = message;
    }

    public void Show(string message = null)
    {
        if (_completeCoroutine != null)
        {
            StopCoroutine(_completeCoroutine);
            _completeCoroutine = null;
        }

        _isTransitioning = false;

        string rawMsg = !string.IsNullOrWhiteSpace(message)
            ? message
            : (!string.IsNullOrWhiteSpace(_nextSceneMessage) ? _nextSceneMessage : defaultMessage);
        _nextSceneMessage = null;

        // 末尾の「.」を取り除いてドットアニメーション用のベース文字列にする
        _baseMessage = rawMsg.TrimEnd('.', '…');

        SetRandomBackground();

        if (!_isShowing)
        {
            _isShowing = true;
            _currentProgress = 0f;
            UpdateProgressUI(0f);

            if (loadingPanel != null)
                loadingPanel.SetActive(true);

            StartLoadingAnimations();
        }
        else if (messageText != null)
        {
            messageText.text = $"{_baseMessage}.";
        }
    }

    private void SetRandomBackground()
    {
        if (randomBgImage != null && loadingSprites != null && loadingSprites.Length > 0)
        {
            randomBgImage.sprite = loadingSprites[UnityEngine.Random.Range(0, loadingSprites.Length)];
        }
    }

    private void StartLoadingAnimations()
    {
        StopLoadingAnimations();
        _dotCoroutine = StartCoroutine(AnimateTextRoutine());
        _progressCoroutine = StartCoroutine(AnimateProgressRoutine());
    }

    private void StopLoadingAnimations()
    {
        if (_dotCoroutine != null)
        {
            StopCoroutine(_dotCoroutine);
            _dotCoroutine = null;
        }
        if (_progressCoroutine != null)
        {
            StopCoroutine(_progressCoroutine);
            _progressCoroutine = null;
        }
    }

    public void CompleteAndHide(Action onComplete = null)
    {
        if (_isFusionSceneLoading)
            return;
        
        if (_isTransitioning)
        return;

        if (!_isShowing)
        {
            onComplete?.Invoke();
            return;
        }

        if (_completeCoroutine != null)
            StopCoroutine(_completeCoroutine);

        _completeCoroutine = StartCoroutine(CompleteRoutine(onComplete));
    }

    public void HideImmediate()
    {
        StopLoadingAnimations();

        if (_completeCoroutine != null)
        {
            StopCoroutine(_completeCoroutine);
            _completeCoroutine = null;
        }

        _isShowing = false;
        _isTransitioning = false;
        _isFusionSceneLoading = false;
        _currentProgress = 0f;

        if (loadingPanel != null)
            loadingPanel.SetActive(false);
    }

    // --- Photon Fusion シーンロード連携用 ---

    public void NotifyFusionSceneLoadStart()
    {
        _isFusionSceneLoading = true;
        if (!_isShowing)
            {
                Show(); // 未表示のときだけデフォルト（Now Loading）で開く
            }
    }

    public void NotifyFusionSceneLoadDone()
    {
        _isFusionSceneLoading = false;
        CompleteAndHide();
    }

    // --- 通常の Unity SceneManager 遷移用 ---

    public void LoadSceneWithTransition(string sceneName, string message = "タイトルへ戻っています")
    {
        Show(message);
        StartCoroutine(LoadLocalSceneRoutine(sceneName));
    }

    private IEnumerator LoadLocalSceneRoutine(string sceneName)
    {
        yield return null;
        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
        if (op != null)
        {
            while (!op.isDone)
                yield return null;
        }
        yield return null;
        CompleteAndHide();
    }

    // ドット「.」→「..」→「...」のアニメーション（unscaled時間対応）
    private IEnumerator AnimateTextRoutine()
    {
        int dotCount = 1;
        while (true)
        {
            if (messageText != null)
            {
                messageText.text = $"{_baseMessage}{new string('.', dotCount)}";
            }
            yield return new WaitForSecondsRealtime(dotInterval);
            dotCount = (dotCount % 3) + 1;
        }
    }

    // 緩急をつけて上がり、95%からは超低速で99%を目指す処理（前のloading.csの良い点を移植）
    private IEnumerator AnimateProgressRoutine()
    {
        float totalTime = Mathf.Max(0.5f, estimatedLoadDuration);

        float p1 = UnityEngine.Random.Range(20f, 35f);
        float p2 = UnityEngine.Random.Range(40f, 58f);
        float p3 = UnityEngine.Random.Range(65f, 78f);
        float p4 = UnityEngine.Random.Range(82f, 88f);
        float p5 = 95f;

        float w1 = UnityEngine.Random.Range(0.5f, 1.5f);
        float w2 = UnityEngine.Random.Range(1.0f, 3.0f);
        float w3 = UnityEngine.Random.Range(0.8f, 2.0f);
        float w4 = UnityEngine.Random.Range(1.5f, 3.5f);
        float w5 = UnityEngine.Random.Range(4.0f, 8.0f);
        float sumWeight = w1 + w2 + w3 + w4 + w5;

        (float target, float duration)[] steps =
        {
            (p1, totalTime * (w1 / sumWeight)),
            (p2, totalTime * (w2 / sumWeight)),
            (p3, totalTime * (w3 / sumWeight)),
            (p4, totalTime * (w4 / sumWeight)),
            (p5, totalTime * (w5 / sumWeight))
        };

        UpdateProgressUI(0f);

        foreach (var step in steps)
        {
            float startProgress = _currentProgress;
            float elapsedTime = 0f;

            while (elapsedTime < step.duration)
            {
                elapsedTime += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsedTime / step.duration));
                _currentProgress = Mathf.Lerp(startProgress, step.target, t);
                UpdateProgressUI(_currentProgress);
                yield return null;
            }
        }

        // 95%到達後は1.5〜2.5秒ごとに1%ずつ99%まで粘る
        while (_currentProgress < 99f)
        {
            yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(1.5f, 2.5f));
            _currentProgress = Mathf.Min(99f, _currentProgress + 1f);
            UpdateProgressUI(_currentProgress);
        }
    }

    private IEnumerator CompleteRoutine(Action onComplete)
    {
        _isTransitioning = true;

        // 進捗コルーチンだけ止め、ドットアニメーションは演出が閉じるまで継続
        if (_progressCoroutine != null)
        {
            StopCoroutine(_progressCoroutine);
            _progressCoroutine = null;
        }

        float start = _currentProgress;
        float elapsed = 0f;
        const float finishDuration = 0.25f;

        while (elapsed < finishDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / finishDuration);
            _currentProgress = Mathf.Lerp(start, 100f, t);
            UpdateProgressUI(_currentProgress);
            yield return null;
        }
        UpdateProgressUI(100f);

        if (completeHoldDuration > 0f)
            yield return new WaitForSecondsRealtime(completeHoldDuration);

        if (screenTransition != null)
        {
            bool finished = false;
            screenTransition.PlayTransition(
                onMidpointSwitch: () =>
                {
                    StopLoadingAnimations();
                    if (loadingPanel != null)
                        loadingPanel.SetActive(false);
                    _isShowing = false;
                },
                onComplete: () =>
                {
                    finished = true;
                }
            );

            while (!finished)
                yield return null;
        }
        else
        {
            StopLoadingAnimations();
            if (loadingPanel != null)
                loadingPanel.SetActive(false);
            _isShowing = false;
        }

        _isTransitioning = false;
        _completeCoroutine = null;
        onComplete?.Invoke();
    }

    private void UpdateProgressUI(float progress)
    {
        if (percentageText != null)
            percentageText.text = $"{Mathf.FloorToInt(progress)}%";

        if (progressSlider != null)
            progressSlider.value = (progressSlider.maxValue == 1f) ? progress / 100f : progress;
    }
}