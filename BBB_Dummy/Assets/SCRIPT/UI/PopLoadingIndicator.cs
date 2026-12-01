using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.SCRIPT.UI
{
    /// <summary>
    /// BattleBowlingBreaker (BBB) 用・回転なしのポップな読み込み中インジケーター。
    /// Unity 6 (UGUI) + Photon Fusion のマッチング・シーン遷移画面に対応。
    ///
    /// 【セットアップ例】
    /// ・PinKnockdown : icons[0] にボウリングボール、icons[1..3] にピン Image を登録
    /// ・BallBounce   : icons[0] にボウリングボール、icons[1]（任意）に横で揺れるピンを登録
    /// ・WaveHopIcons : icons にピン・ボール・ストライクX・ボム等の Image を 3〜5個登録
    /// ・StrikeGauge  : icons にゲージ用ブロック Image を 4個、strikeMarkIcon に「X」Image を登録
    /// </summary>
    public class PopLoadingIndicator : MonoBehaviour
    {
        public enum IndicatorMode
        {
            PinKnockdown,   // ボウリングボールが弾んでピンをピョンピョン跳ね飛ばす
            BallBounce,     // 弾むボウリングボール（着地潰れ＋影連動）
            WaveHopIcons,   // 複数アイコンが順番にピョンピョン跳ねる
            StrikeGauge     // パワーゲージが溜まってMAXでストライク「X」が弾ける
        }

        [Header("モーション設定")]
        [SerializeField] private IndicatorMode mode = IndicatorMode.PinKnockdown;
        [SerializeField] private float speed = 1.00f;
        [SerializeField] private float bounceMultiplier = 1.00f;
        [SerializeField] private float ballTravelDistance = 120f; // PinKnockdown時のボール総前進距離(px)
        [SerializeField] private bool useUnscaledTime = true;

        [Header("対象UIパーツ")]
        [SerializeField] private List<RectTransform> icons = new List<RectTransform>();
        [SerializeField] private RectTransform shadowImage;     // BallBounce 用の丸影（任意）
        [SerializeField] private RectTransform strikeMarkIcon;  // StrikeGauge 用の「X」アイコン（任意）

        [Header("カラー設定（StrikeGauge用）")]
        [SerializeField] private Color inactiveColor = new Color(1f, 1f, 1f, 0.2f);
        [SerializeField] private Color activeColor = Color.white;
        [SerializeField] private Color maxStrikeColor = new Color(1f, 0.85f, 0.15f, 1f);

        private Vector2[] _basePositions;
        private Vector3[] _baseScales;
        private Image[] _iconImages;
        private float _phase;

        private void Awake()
        {
            CacheInitialTransforms();
        }

        public void CacheInitialTransforms()
        {
            int count = icons.Count;
            _basePositions = new Vector2[count];
            _baseScales = new Vector3[count];
            _iconImages = new Image[count];

            for (int i = 0; i < count; i++)
            {
                if (icons[i] == null) continue;
                _basePositions[i] = icons[i].anchoredPosition;
                _baseScales[i] = icons[i].localScale;
                _iconImages[i] = icons[i].GetComponent<Image>();
            }
        }

        private void Update()
        {
            if (icons == null || icons.Count == 0) return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            _phase += dt * speed;

            switch (mode)
            {
                case IndicatorMode.PinKnockdown:
                    AnimatePinKnockdown();
                    break;
                case IndicatorMode.BallBounce:
                    AnimateBallBounce();
                    break;
                case IndicatorMode.WaveHopIcons:
                    AnimateWaveHop();
                    break;
                case IndicatorMode.StrikeGauge:
                    AnimateStrikeGauge();
                    break;
            }
        }

        private void AnimatePinKnockdown()
        {
            RectTransform ball = icons[0];
            if (ball == null) return;

            float t = Mathf.Repeat(_phase * 0.82f, 1f);
            const float hitT = 0.48f;
            float afterHit = t > hitT ? (t - hitT) / (1f - hitT) : 0f;

            // icons[0] = 左からピン位置(約55%地点)まで弾み進み、ヒット後も右奥(100%地点)まで駆け抜ける
            float moveRatio;
            if (t < hitT)
            {
                moveRatio = (t / hitT) * 0.55f;
            }
            else
            {
                float p = Mathf.Min(1f, afterHit * 1.15f);
                float easeOut = 1f - Mathf.Pow(1f - p, 1.6f);
                moveRatio = 0.55f + 0.45f * easeOut;
            }

            float hopWave = t < hitT
                ? Mathf.Abs(Mathf.Sin((t / hitT) * Mathf.PI * 2f))
                : (afterHit < 0.45f ? Mathf.Sin((afterHit / 0.45f) * Mathf.PI) * 0.45f : 0f);

            ball.anchoredPosition = _basePositions[0] + new Vector2(
                moveRatio * ballTravelDistance,
                hopWave * (16f * bounceMultiplier)
            );

            // icons[1..] = ピンがヒット後に時間差で右斜め上へ吹き飛ぶ
            for (int i = 1; i < icons.Count; i++)
            {
                RectTransform pin = icons[i];
                if (pin == null) continue;

                float delay = (i - 1) * 0.06f;
                float local = 0f;
                if (afterHit > delay)
                {
                    local = Mathf.Min(1f, (afterHit - delay) / 0.75f);
                }

                float hop = Mathf.Sin(local * Mathf.PI);
                float flyX = local * (34f * bounceMultiplier);
                pin.anchoredPosition = _basePositions[i] + new Vector2(flyX, hop * (32f * bounceMultiplier));
                pin.localRotation = Quaternion.Euler(0f, 0f, -local * 75f * bounceMultiplier);
            }
        }

        private void AnimateBallBounce()
        {
            RectTransform ball = icons[0];
            if (ball == null) return;

            float cycle = Mathf.Repeat(_phase, 1f);
            float jump = Mathf.Sin(cycle * Mathf.PI);

            float impact = 0f;
            if (cycle < 0.14f) impact = 1f - (cycle / 0.14f);
            else if (cycle > 0.86f) impact = (cycle - 0.86f) / 0.14f;

            float sx = 1f + impact * 0.28f * bounceMultiplier;
            float sy = 1f - impact * 0.24f * bounceMultiplier;

            ball.anchoredPosition = _basePositions[0] + new Vector2(0f, jump * (34f * bounceMultiplier));
            ball.localScale = new Vector3(_baseScales[0].x * sx, _baseScales[0].y * sy, 1f);

            if (shadowImage != null)
            {
                float shadowScale = Mathf.Lerp(1.05f, 0.55f, jump);
                shadowImage.localScale = new Vector3(shadowScale, shadowScale, 1f);
            }

            // 2個目にピンが登録されていれば振動で揺らす
            if (icons.Count > 1 && icons[1] != null)
            {
                float sway = Mathf.Sin(_phase * Mathf.PI * 2f) * 8f * bounceMultiplier;
                icons[1].localRotation = Quaternion.Euler(0f, 0f, sway);
            }
        }

        private void AnimateWaveHop()
        {
            for (int i = 0; i < icons.Count; i++)
            {
                RectTransform icon = icons[i];
                if (icon == null) continue;

                float localPhase = _phase * 1.15f - i * 0.16f;
                float wave = Mathf.Max(0f, Mathf.Sin(localPhase * Mathf.PI * 2f));
                float hopY = Mathf.Pow(wave, 1.4f) * (24f * bounceMultiplier);
                float stretch = 1f + wave * 0.16f;

                icon.anchoredPosition = _basePositions[i] + new Vector2(0f, hopY);
                icon.localScale = new Vector3(
                    _baseScales[i].x / Mathf.Sqrt(stretch),
                    _baseScales[i].y * stretch,
                    1f
                );
            }
        }

        private void AnimateStrikeGauge()
        {
            int steps = icons.Count;
            float stepPhase = Mathf.Repeat(_phase * 1.45f, steps + 1.6f);
            int activeCount = Mathf.Min(steps, Mathf.FloorToInt(stepPhase));
            bool isMaxFlash = activeCount == steps;

            for (int i = 0; i < steps; i++)
            {
                RectTransform cell = icons[i];
                if (cell == null) continue;

                bool lit = i < activeCount;
                bool justLit = (i == activeCount - 1) && (Mathf.Repeat(stepPhase, 1f) < 0.35f);
                float pop = (isMaxFlash || justLit) ? (1f + 0.15f * bounceMultiplier) : 1f;

                cell.localScale = _baseScales[i] * pop;

                if (_iconImages[i] != null)
                {
                    if (!lit) _iconImages[i].color = inactiveColor;
                    else _iconImages[i].color = (i >= steps - 2 || isMaxFlash) ? maxStrikeColor : activeColor;
                }
            }

            if (strikeMarkIcon != null)
            {
                float xScale = isMaxFlash ? (1f + 0.24f * bounceMultiplier) : 0.92f;
                strikeMarkIcon.localScale = Vector3.one * xScale;
            }
        }
    }
}