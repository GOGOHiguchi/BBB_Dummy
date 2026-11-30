using UnityEngine;
using TMPro;

/// <summary>
/// GameManagerのネットワーク同期済みCurrentState/StateTimerを参照して
/// カウントダウン表示だけを各クライアントで描画する。
/// ローカルCoroutineや独自の開始時計は使用しない。
/// </summary>
public class MapGameManager : MonoBehaviour
{
    [Header("UI設定")]
    [SerializeField] private TextMeshProUGUI countdownText;
    [SerializeField] private float goDisplayDuration = 1.0f;

    [Header("カウントダウン音（任意）")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip countSound;
    [SerializeField] private AudioClip goSound;

    public static bool IsGameStarted { get; private set; }
    private static bool IsInTournament
    {
        get
        {
            var gm = GameManager.Instance;
            return gm != null && gm.Runner != null && gm.Runner.IsRunning && gm.IsTournamentRunning;
        }
    }
    public static bool IsIntroLocked
    {
        get
        {
            if (MapIntroController.IsIntroPlaying) return true;
            if (!IsInTournament) return false;
            return GameManager.Instance.CurrentState == GameManager.GameState.Waiting;
        }
    }
    public static bool CanLook
    {
        get
        {
            if (IsIntroLocked) return false;
            if (!IsInTournament) return true; // ロビーは常に可
            var state = GameManager.Instance.CurrentState;
            return state == GameManager.GameState.Countdown || state == GameManager.GameState.Playing;
        }
    }
    public static bool CanCharge
    {
        get
        {
            // イントロ中はチャージ不可。ロビーまたはカウントダウン・プレイ中のみ可
            if (IsIntroLocked) return false;
            if (!IsInTournament) return true;
            var state = GameManager.Instance.CurrentState;
            return state == GameManager.GameState.Countdown || state == GameManager.GameState.Playing;
        }
    }
    public static bool CanMove => !MapIntroController.IsIntroPlaying && IsGameStarted;
    public static bool CanThrow => !MapIntroController.IsIntroPlaying && IsGameStarted;

    private string _lastDisplayedStage = string.Empty;
    private GameManager.GameState _lastState;
    private float _goDisplayTimer;

    private static bool IsCountdownOrPlaying()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null) return false;
        return gm.CurrentState == GameManager.GameState.Countdown
            || gm.CurrentState == GameManager.GameState.Playing;
    }

    private void Awake()
    {
        IsGameStarted = false;
        _lastDisplayedStage = string.Empty;

        if (countdownText != null)
            countdownText.gameObject.SetActive(false);
    }

    private void Update()
    {
        GameManager gameManager = GameManager.Instance;
        if (gameManager == null || gameManager.Runner == null)
        {
            IsGameStarted = false;
            SetCountdownVisible(false);
            return;
        }

        var currentState = gameManager.CurrentState;

        switch (currentState)
        {
            case GameManager.GameState.Countdown:
                IsGameStarted = false;
                _goDisplayTimer = 0f;
                UpdateCountdown(gameManager);
                break;

            case GameManager.GameState.Playing:
                IsGameStarted = true;

                // Countdown -> Playing に切り替わった瞬間に "GO!" を表示してSE再生
                if (_lastState == GameManager.GameState.Countdown)
                {
                    _goDisplayTimer = goDisplayDuration;
                    _lastDisplayedStage = "GO!";
                    if (countdownText != null)
                    {
                        countdownText.gameObject.SetActive(true);
                        countdownText.text = "GO!";
                    }
                    PlaySound(goSound);
                }

                if (_goDisplayTimer > 0f)
                {
                    _goDisplayTimer -= Time.deltaTime;
                    if (_goDisplayTimer <= 0f)
                        SetCountdownVisible(false);
                }
                else
                {
                    SetCountdownVisible(false);
                }
                break;

            default:
                IsGameStarted = false;
                _lastDisplayedStage = string.Empty;
                _goDisplayTimer = 0f;
                SetCountdownVisible(false);
                break;
        }

        _lastState = currentState;
    }

    private void UpdateCountdown(GameManager gameManager)
    {
        float remaining = gameManager.StateTimer.RemainingTime(gameManager.Runner) ?? 0f;
        // 3秒カウントダウン（3 -> 2 -> 1）
        string stage = remaining > 2f ? "3"
                     : remaining > 1f ? "2"
                     : "1";

        if (countdownText != null)
        {
            countdownText.gameObject.SetActive(true);
            countdownText.text = stage;
        }

        if (stage != _lastDisplayedStage)
        {
            PlaySound(countSound);
            _lastDisplayedStage = stage;
        }
    }

    private void SetCountdownVisible(bool visible)
    {
        if (countdownText != null && countdownText.gameObject.activeSelf != visible)
            countdownText.gameObject.SetActive(visible);
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip);
    }
}
