using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>
    /// ローディング画面用の背景を斜め右下方向へ滑らかに無限ループスクロールさせるコンポーネント。
    /// Unity 6 (UGUI RawImage) + Photon Fusion のシーン遷移画面に対応。
    ///
    /// 【セットアップ】
    /// 1. 書き出したシームレスPNGの Texture Inspector で "Wrap Mode" を "Repeat" に設定。
    /// 2. Canvas 内に UI > RawImage を配置し、RectTransform を全画面 Stretch に設定。
    /// 3. このスクリプトを RawImage にアタッチ。
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public class ScrollingLoadingBackground : MonoBehaviour
    {
        [Header("スクロール設定 (正の値で右・下方向へ移動)")]
        [Tooltip("1秒あたりのUV移動量。Xが右方向、Yが下方向の速度です。")]
        [SerializeField] private Vector2 scrollSpeed = new Vector2(0.175f, 0.175f);

        [Tooltip("ロード中や Time.timeScale = 0 でも動き続けるようにします（Photon Fusion遷移中推奨）。")]
        [SerializeField] private bool useUnscaledTime = true;

        [Header("レスポンシブ・アスペクト比維持")]
        [Tooltip("画面解像度が変わってもアイコンが横に伸びないようタイル数を自動計算します。")]
        [SerializeField] private bool maintainAspectRatio = true;

        [Tooltip("画面上での1タイルあたりの表示サイズ（Canvas単位のピクセル目安）。")]
        [Min(32f)]
        [SerializeField] private float tilePixelSize = 240f;

        private RawImage _rawImage;
        private RectTransform _rectTransform;
        private Vector2 _currentUvOffset;

        private void Awake()
        {
            _rawImage = GetComponent<RawImage>();
            _rectTransform = GetComponent<RectTransform>();
        }

        private void OnEnable()
        {
            UpdateTiling();
        }

        private void Update()
        {
            if (_rawImage == null) return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

            // UnityのRawImage UV座標系では:
            // ・Xを減らすと見た目が「右」へ移動
            // ・Yを増やすと見た目が「下」へ移動
            // Mathf.Repeat で常に 0〜1 に収め、長時間起動でも浮動小数点精度の劣化を防ぎます。
            _currentUvOffset.x = Mathf.Repeat(_currentUvOffset.x - scrollSpeed.x * dt, 1f);
            _currentUvOffset.y = Mathf.Repeat(_currentUvOffset.y + scrollSpeed.y * dt, 1f);

            Rect uv = _rawImage.uvRect;
            uv.x = _currentUvOffset.x;
            uv.y = _currentUvOffset.y;

            if (maintainAspectRatio)
            {
                Vector2 rectSize = _rectTransform.rect.size;
                if (rectSize.x > 0f && rectSize.y > 0f)
                {
                    uv.width = rectSize.x / tilePixelSize;
                    uv.height = rectSize.y / tilePixelSize;
                }
            }

            _rawImage.uvRect = uv;
        }

        /// <summary>
        /// 初期表示時や解像度変更時にタイリング比率を更新します。
        /// </summary>
        public void UpdateTiling()
        {
            if (!maintainAspectRatio || _rawImage == null || _rectTransform == null) return;

            Vector2 rectSize = _rectTransform.rect.size;
            if (rectSize.x <= 0f || rectSize.y <= 0f) return;

            Rect uv = _rawImage.uvRect;
            uv.width = rectSize.x / tilePixelSize;
            uv.height = rectSize.y / tilePixelSize;
            _rawImage.uvRect = uv;
        }
    }
}