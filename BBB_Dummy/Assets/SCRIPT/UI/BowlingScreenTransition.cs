using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBB.UI
{
    /// <summary>
    /// BattleBowlingBreaker (BBB) 用・読み込み明け画面遷移（トランジション）コントローラー。
    /// 画面をボウリング演出で一度閉じた瞬間に onMidpointSwitch コールバックを呼び出し、
    /// ローディングCanvasを非表示にして対戦レーン画面へ切り替えてから開きます。
    ///
    /// 【セットアップ例（UGUI Overlay Canvas）】
    /// ・BallRollWipe   : rollingBallIcon に巨大ボウリングボール RectTransform を指定
    /// ・PinSetterGate  : topShutter に全画面シャッター RectTransform を指定
    /// ・StrikeXIris    : strikeMaskIcon に中央の「X」Image/マスク RectTransform を指定
    /// ・LaneArrowDoors : leftDoor / rightDoor に左右パネルの RectTransform を指定
    /// </summary>
    public class BowlingScreenTransition : MonoBehaviour
    {
        public enum TransitionStyle
        {
            BallRollWipe,   // 巨大ボウリングボールが高速回転しながら横切って一掃
            PinSetterGate,  // ボウリング場のピンセッター機械シャッターが降りて開く
            StrikeXIris,    // 中央のストライク「X」マークが拡大・収縮して開く
            TenPinSmash,    // 10本のピンが弾け飛んで開幕
            LaneArrowDoors  // スパット矢印型の左右ドアが中央で噛み合いスライド開閉
        }

        [Header("遷移スタイル設定")]
        [SerializeField] private TransitionStyle style = TransitionStyle.LaneArrowDoors;
        [SerializeField] private bool directOpenOnly = false;
        [SerializeField] private float totalDuration = 1.10f;
        [SerializeField] private bool useUnscaledTime = true;

        [Header("対象UIパーツ")]
        [SerializeField] private RectTransform rollingBallIcon; // BallRollWipe 用
        [SerializeField] private RectTransform topShutter;      // PinSetterGate 用
        [SerializeField] private RectTransform strikeMaskIcon;  // StrikeXIris 用
        [SerializeField] private RectTransform leftDoor;        // LaneArrowDoors 用
        [SerializeField] private RectTransform rightDoor;       // LaneArrowDoors 用
        [SerializeField] private CanvasGroup overlayGroup;

        [Header("TenPinSmash（10ピン・クラッシュ）用パーツ")]
        [SerializeField] private RectTransform pinContainer;    // 全画面Stretchの空パネル
        [SerializeField] private Image pinPrefab;               // ボウリングピン画像のPrefab
        [SerializeField] private RectTransform smashBallIcon;   // 中央に突っ込む巨大ボールImage
        [SerializeField] private int pinColumns = 5;
        [SerializeField] private int pinRows = 3;
        [SerializeField] private Color pinColorA = new Color(0.06f, 0.09f, 0.16f, 1f);
        [SerializeField] private Color pinColorB = new Color(0.98f, 0.80f, 0.08f, 1f);

        private Coroutine _runningCoroutine;
        private readonly System.Collections.Generic.List<RectTransform> _spawnedPins = new();
        private readonly System.Collections.Generic.List<Image> _spawnedPinImages = new();
        private readonly System.Collections.Generic.List<Vector2> _pinBasePositions = new();
        private readonly System.Collections.Generic.List<Vector2> _pinFlyDirs = new();

        /// <summary>
        /// ロード完了時に呼び出します。画面が閉じたタイミングで onMidpointSwitch が実行されます。
        /// </summary>
        public void PlayTransition(Action onMidpointSwitch = null, Action onComplete = null)
        {
            if (_runningCoroutine != null)
            {
                StopCoroutine(_runningCoroutine);
            }
            _runningCoroutine = StartCoroutine(TransitionRoutine(onMidpointSwitch, onComplete));
        }

        private IEnumerator TransitionRoutine(Action onMidpointSwitch, Action onComplete)
        {
            if (overlayGroup != null)
            {
                overlayGroup.alpha = 1f;
                overlayGroup.blocksRaycasts = true;
            }

            if (style == TransitionStyle.TenPinSmash)
            {
                EnsureSmashPinsInitialized();
            }

            if (style == TransitionStyle.BallRollWipe)
            {
                float elapsed = 0f;
                bool switched = false;
                while (elapsed < totalDuration)
                {
                    elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / totalDuration);
                    ApplyBallRoll(t);
                    if (!switched && t >= 0.48f)
                    {
                        switched = true;
                        onMidpointSwitch?.Invoke();
                    }
                    yield return null;
                }
            }
            else if (directOpenOnly)
            {
                // ロード画面から直接開くモード
                ApplyCloseAmount(1f, false);
                onMidpointSwitch?.Invoke();

                float elapsed = 0f;
                while (elapsed < totalDuration)
                {
                    elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / totalDuration);
                    float eased = 1f - Mathf.Pow(t, 1.4f);
                    ApplyCloseAmount(eased, false);
                    yield return null;
                }
                ApplyCloseAmount(0f, false);
            }
            else
            {
                float closeTime = totalDuration * 0.42f;
                float holdTime = totalDuration * 0.13f;
                float openTime = totalDuration * 0.45f;

                // 1. 画面を閉じるフェーズ（0 -> 1）
                float elapsed = 0f;
                while (elapsed < closeTime)
                {
                    elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / closeTime);
                    float eased = 1f - Mathf.Pow(1f - t, 2.2f);
                    ApplyCloseAmount(eased, true);
                    yield return null;
                }
                ApplyCloseAmount(1f, true);

                // 2. 完全に閉じた裏側でローディング画面を消し、対戦レーン画面を有効化
                onMidpointSwitch?.Invoke();

                float holdElapsed = 0f;
                while (holdElapsed < holdTime)
                {
                    holdElapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    yield return null;
                }

                // 3. ボウリングらしく開くフェーズ（1 -> 0）
                elapsed = 0f;
                while (elapsed < openTime)
                {
                    elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / openTime);
                    float eased = 1f - Mathf.Pow(t, 1.8f);
                    ApplyCloseAmount(eased, false);
                    yield return null;
                }
                ApplyCloseAmount(0f, false);
            }

            if (overlayGroup != null)
            {
                overlayGroup.alpha = 0f;
                overlayGroup.blocksRaycasts = false;
            }

            _runningCoroutine = null;
            onComplete?.Invoke();
        }

        private void EnsureSmashPinsInitialized()
        {
            if (_spawnedPins.Count > 0 || pinContainer == null || pinPrefab == null) return;

            float w = pinContainer.rect.width > 0 ? pinContainer.rect.width : Screen.width;
            float h = pinContainer.rect.height > 0 ? pinContainer.rect.height : Screen.height;
            float cellW = w / pinColumns;
            float cellH = h / pinRows;
            float pinSize = Mathf.Max(cellW, cellH) * 1.45f;

            for (int r = 0; r < pinRows; r++)
            {
                for (int c = 0; c < pinColumns; c++)
                {
                    Image img = Instantiate(pinPrefab, pinContainer);
                    img.gameObject.SetActive(true);
                    img.color = (r + c) % 2 == 0 ? pinColorA : pinColorB;

                    RectTransform rt = img.rectTransform;
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(pinSize, pinSize);

                    float bx = -w * 0.5f + (c + 0.5f) * cellW;
                    float by = h * 0.5f - (r + 0.5f) * cellH;
                    Vector2 basePos = new Vector2(bx, by);
                    rt.anchoredPosition = basePos;

                    Vector2 dir = new Vector2(
                        (c - (pinColumns - 1) * 0.5f) * 1.4f,
                        ((pinRows - 1) * 0.5f - r) * 1.4f + 0.3f
                    );

                    _spawnedPins.Add(rt);
                    _spawnedPinImages.Add(img);
                    _pinBasePositions.Add(basePos);
                    _pinFlyDirs.Add(dir);
                }
            }
        }

        private void ApplyBallRoll(float t)
        {
            if (rollingBallIcon == null) return;
            float span = Screen.width * 1.4f;
            float x = Mathf.Lerp(-span * 0.5f, span * 0.5f, t);
            rollingBallIcon.anchoredPosition = new Vector2(x, 0f);
            rollingBallIcon.localRotation = Quaternion.Euler(0f, 0f, -t * 540f);
        }

        private void ApplyCloseAmount(float closeAmount, bool isClosing)
        {
            float screenW = Screen.width;
            float screenH = Screen.height;

            switch (style)
            {
                case TransitionStyle.PinSetterGate:
                    if (topShutter != null)
                    {
                        float offsetY = Mathf.Lerp(screenH, 0f, closeAmount);
                        topShutter.anchoredPosition = new Vector2(0f, offsetY);
                    }
                    break;

                case TransitionStyle.StrikeXIris:
                    if (strikeMaskIcon != null)
                    {
                        float scale = Mathf.Lerp(22f, 0f, closeAmount);
                        strikeMaskIcon.localScale = Vector3.one * scale;
                        strikeMaskIcon.localRotation = Quaternion.Euler(0f, 0f, (1f - closeAmount) * 20f);
                    }
                    break;

                case TransitionStyle.TenPinSmash:
                    ApplyTenPinSmash(closeAmount, isClosing, screenW, screenH);
                    break;

                case TransitionStyle.LaneArrowDoors:
                    float halfW = screenW * 0.5f;
                    if (leftDoor != null)
                        leftDoor.anchoredPosition = new Vector2(Mathf.Lerp(-halfW, 0f, closeAmount), 0f);
                    if (rightDoor != null)
                        rightDoor.anchoredPosition = new Vector2(Mathf.Lerp(halfW, 0f, closeAmount), 0f);
                    break;
            }
        }

        private void ApplyTenPinSmash(float closeAmount, bool isClosing, float screenW, float screenH)
        {
            if (isClosing)
            {
                // 閉じるフェーズ：下からピンが競り上がって画面を覆い隠す
                float offsetY = -(1f - closeAmount) * screenH * 1.15f;
                for (int i = 0; i < _spawnedPins.Count; i++)
                {
                    int col = i % pinColumns;
                    float stagger = (col % 2) * 24f * (1f - closeAmount);
                    _spawnedPins[i].anchoredPosition = _pinBasePositions[i] + new Vector2(0f, offsetY - stagger);
                    _spawnedPins[i].localRotation = Quaternion.identity;
                    Color c = _spawnedPinImages[i].color;
                    c.a = 1f;
                    _spawnedPinImages[i].color = c;
                }
                if (smashBallIcon != null) smashBallIcon.gameObject.SetActive(false);
            }
            else
            {
                // 開くフェーズ：中央に巨大ボールが突っ込み、ピンが四方八方へ回転飛散！
                float openT = 1f - closeAmount;
                float alpha = Mathf.Clamp01(1f - openT * 1.15f);

                for (int i = 0; i < _spawnedPins.Count; i++)
                {
                    Vector2 dir = _pinFlyDirs[i];
                    Vector2 flyOffset = new Vector2(dir.x * openT * screenW * 0.6f, dir.y * openT * screenH * 0.7f);
                    float spin = (dir.x >= 0f ? -1f : 1f) * openT * 260f;

                    _spawnedPins[i].anchoredPosition = _pinBasePositions[i] + flyOffset;
                    _spawnedPins[i].localRotation = Quaternion.Euler(0f, 0f, spin);

                    Color c = _spawnedPinImages[i].color;
                    c.a = alpha;
                    _spawnedPinImages[i].color = c;
                }

                if (smashBallIcon != null)
                {
                    bool showBall = openT > 0.01f && openT < 0.78f;
                    smashBallIcon.gameObject.SetActive(showBall);
                    if (showBall)
                    {
                        float ballScale = 0.4f + openT * 3.6f;
                        smashBallIcon.localScale = Vector3.one * ballScale;
                        if (smashBallIcon.TryGetComponent<Image>(out var ballImg))
                        {
                            Color bc = ballImg.color;
                            bc.a = Mathf.Clamp01(1f - openT / 0.78f);
                            ballImg.color = bc;
                        }
                    }
                }
            }
        }
    }
}