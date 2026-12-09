using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GraphicsSettingsUI : MonoBehaviour
{
    private struct ResolutionPreset
    {
        public readonly int Width;
        public readonly int Height;
        public readonly string Label;

        public ResolutionPreset(int width, int height, string label)
        {
            Width = width;
            Height = height;
            Label = label;
        }
    }

    public static float CurrentFov { get; private set; } = DEFAULT_FOV;
    public static event Action<float> OnFovChanged;

    [Header("左右矢印セレクター (OptionSelectorUI)")]
    [SerializeField] private OptionSelectorUI displayModeSelector;
    [SerializeField] private OptionSelectorUI fpsLimitSelector;

    [Header("解像度 (TMP_Dropdown)")]
    [SerializeField] private TMP_Dropdown resolutionDropdown;

    [Header("画質（4ボタン優先・未使用ならSelectorを使用）")]
    [SerializeField] private Button[] qualityButtons; // 左から 低(0)・中(1)・高(2)・最高(3) の順
    [SerializeField] private Color qualitySelectedColor = new Color(0.15f, 0.35f, 0.85f, 1f);
    [SerializeField] private Color qualityNormalColor = Color.white;
    [SerializeField] private Color qualitySelectedTextColor = Color.white;
    [SerializeField] private OptionSelectorUI qualitySelector;

    [Header("VSync・FOV")]
    [SerializeField] private Toggle vsyncToggle;
    [SerializeField] private Image vsyncBackgroundImage; // 未設定時は vsyncToggle の Target Graphic を使用
    [SerializeField] private TMP_Text vsyncStateText;    // 未設定時は vsyncToggle 配下のテキストを自動取得
    [SerializeField] private Color vsyncOnColor  = new Color32(0x00, 0xB4, 0x64, 255); // #00B464
    [SerializeField] private Color vsyncOffColor = new Color32(0x32, 0x32, 0x50, 255); // #323250
    [SerializeField] private string vsyncOnLabel  = "ON";
    [SerializeField] private string vsyncOffLabel = "OFF";
    [SerializeField] private Slider fovSlider;
    [SerializeField] private TMP_Text fovValueText;

    [Header("下部ボタン")]
    [SerializeField] private Button applyButton;
    [SerializeField] private Button resetDefaultButton;

    // 0: 1280 × 720 (HD), 1: 1600 × 900, 2: 1920 × 1080 (Full HD), 3: 2560 × 1440 (WQHD)
    private static readonly ResolutionPreset[] ResolutionPresets =
    {
        new ResolutionPreset(1280,  720, "1280 × 720 (HD)"),
        new ResolutionPreset(1600,  900, "1600 × 900"),
        new ResolutionPreset(1920, 1080, "1920 × 1080 (Full HD)"),
        new ResolutionPreset(2560, 1440, "2560 × 1440 (WQHD)")
    };

    // 0: 30, 1: 60, 2: 120, 3: 144, 4: 無制限(-1)
    private static readonly int[] FpsOptions = { 30, 60, 120, 144, -1 };
    private static readonly string[] FpsLabels = { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "無制限" };

    private const int DEFAULT_DISPLAY_MODE  = 0; // ボーダーレス
    private const int DEFAULT_RES_INDEX     = 2; // 1920 × 1080 (Full HD)
    private const int DEFAULT_QUALITY_INDEX = 2; // 高 (0:低, 1:中, 2:高, 3:最高)
    private const int DEFAULT_FPS_INDEX     = 1; // 60 FPS
    private const float DEFAULT_FOV         = 75f;

    private const string KEY_DISPLAY_MODE = "GFX_DISPLAY_MODE";
    private const string KEY_RES_W        = "GFX_RES_W";
    private const string KEY_RES_H        = "GFX_RES_H";
    private const string KEY_QUALITY      = "GFX_QUALITY";
    private const string KEY_FPS_INDEX    = "GFX_FPS_INDEX";
    private const string KEY_VSYNC        = "GFX_VSYNC";
    private const string KEY_FOV          = "GFX_FOV";

    private int _selectedQualityIndex;
    private Color[] _qualityNormalTextColors;

    private void Awake()
    {
        CacheQualityButtonTextColors();
        SetupOptions();

        if (qualityButtons != null)
        {
            for (int i = 0; i < qualityButtons.Length; i++)
            {
                int idx = i;
                if (qualityButtons[i] != null)
                {
                    qualityButtons[i].onClick.AddListener(() =>
                    {
                        SelectQuality(idx);
                        AudioManager.instance?.PlaySE(SEType.ButtonClick);
                    });
                }
            }
        }

        if (vsyncToggle) vsyncToggle.onValueChanged.AddListener(UpdateVsyncVisual);
        if (fovSlider) fovSlider.onValueChanged.AddListener(UpdateFovText);
        if (applyButton) applyButton.onClick.AddListener(ApplyAndSaveSettings);
        if (resetDefaultButton) resetDefaultButton.onClick.AddListener(ResetToDefault);
    }

    private void OnEnable()
    {
        LoadToUI();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplySavedSettingsOnBoot()
    {
        var defaultRes = ResolutionPresets[DEFAULT_RES_INDEX];

        int modeIdx = PlayerPrefs.GetInt(KEY_DISPLAY_MODE, DEFAULT_DISPLAY_MODE);
        int width   = PlayerPrefs.GetInt(KEY_RES_W, defaultRes.Width);
        int height  = PlayerPrefs.GetInt(KEY_RES_H, defaultRes.Height);
        int quality = PlayerPrefs.GetInt(KEY_QUALITY, DEFAULT_QUALITY_INDEX);
        int fpsIdx  = PlayerPrefs.GetInt(KEY_FPS_INDEX, DEFAULT_FPS_INDEX);
        bool vsync  = PlayerPrefs.GetInt(KEY_VSYNC, 0) == 1;
        float fov   = PlayerPrefs.GetFloat(KEY_FOV, DEFAULT_FOV);

        ApplySystemGraphics(modeIdx, width, height, quality, fpsIdx, vsync, fov);
    }

    private void CacheQualityButtonTextColors()
    {
        if (_qualityNormalTextColors != null || qualityButtons == null) return;

        _qualityNormalTextColors = new Color[qualityButtons.Length];
        for (int i = 0; i < qualityButtons.Length; i++)
        {
            if (qualityButtons[i] == null) continue;

            var tmp = qualityButtons[i].GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
            {
                _qualityNormalTextColors[i] = tmp.color;
                continue;
            }

            var legacy = qualityButtons[i].GetComponentInChildren<Text>(true);
            if (legacy != null)
                _qualityNormalTextColors[i] = legacy.color;
        }
    }

    private void SetupOptions()
    {
        if (displayModeSelector)
        {
            displayModeSelector.Setup(new List<string>
            {
                "ボーダーレス",
                "フルスクリーン",
                "ウィンドウ"
            }, DEFAULT_DISPLAY_MODE);
        }

        if (resolutionDropdown)
        {
            var resLabels = new List<string>(ResolutionPresets.Length);
            for (int i = 0; i < ResolutionPresets.Length; i++)
                resLabels.Add(ResolutionPresets[i].Label);

            resolutionDropdown.ClearOptions();
            resolutionDropdown.AddOptions(resLabels);
        }

        if (qualitySelector)
        {
            qualitySelector.Setup(new List<string>(QualitySettings.names), DEFAULT_QUALITY_INDEX);
        }

        if (fpsLimitSelector)
        {
            fpsLimitSelector.Setup(new List<string>(FpsLabels), DEFAULT_FPS_INDEX);
        }
    }

    private void LoadToUI()
    {
        var defaultRes = ResolutionPresets[DEFAULT_RES_INDEX];

        int modeIdx = PlayerPrefs.GetInt(KEY_DISPLAY_MODE, DEFAULT_DISPLAY_MODE);
        int savedW  = PlayerPrefs.GetInt(KEY_RES_W, defaultRes.Width);
        int savedH  = PlayerPrefs.GetInt(KEY_RES_H, defaultRes.Height);
        int quality = PlayerPrefs.GetInt(KEY_QUALITY, DEFAULT_QUALITY_INDEX);
        int fpsIdx  = PlayerPrefs.GetInt(KEY_FPS_INDEX, DEFAULT_FPS_INDEX);
        bool vsync  = PlayerPrefs.GetInt(KEY_VSYNC, 0) == 1;
        float fov   = PlayerPrefs.GetFloat(KEY_FOV, DEFAULT_FOV);

        if (displayModeSelector) displayModeSelector.SetIndex(modeIdx, notify: false);

        int resIdx = FindResolutionIndex(savedW, savedH);
        if (resolutionDropdown)
        {
            resolutionDropdown.SetValueWithoutNotify(resIdx);
            resolutionDropdown.RefreshShownValue();
        }

        SelectQuality(quality);

        if (fpsLimitSelector)
            fpsLimitSelector.SetIndex(Mathf.Clamp(fpsIdx, 0, FpsOptions.Length - 1), notify: false);
        if (vsyncToggle) vsyncToggle.SetIsOnWithoutNotify(vsync);
        UpdateVsyncVisual(vsync);

        if (fovSlider) fovSlider.SetValueWithoutNotify(fov);
        UpdateFovText(fov);
    }

    private int FindResolutionIndex(int width, int height)
    {
        for (int i = 0; i < ResolutionPresets.Length; i++)
        {
            if (ResolutionPresets[i].Width == width && ResolutionPresets[i].Height == height)
                return i;
        }
        return DEFAULT_RES_INDEX;
    }

    private void SelectQuality(int index)
    {
        CacheQualityButtonTextColors();
        _selectedQualityIndex = Mathf.Clamp(index, 0, QualitySettings.names.Length - 1);

        if (qualityButtons != null && qualityButtons.Length > 0)
        {
            for (int i = 0; i < qualityButtons.Length; i++)
            {
                if (qualityButtons[i] == null) continue;
                bool isSelected = (i == _selectedQualityIndex);

                var img = qualityButtons[i].targetGraphic as Image;
                if (img) img.color = isSelected ? qualitySelectedColor : qualityNormalColor;

                Color normalTextColor = (_qualityNormalTextColors != null && i < _qualityNormalTextColors.Length)
                    ? _qualityNormalTextColors[i]
                    : Color.white;
                Color targetTextColor = isSelected ? qualitySelectedTextColor : normalTextColor;

                var tmp = qualityButtons[i].GetComponentInChildren<TMP_Text>(true);
                if (tmp != null)
                {
                    tmp.color = targetTextColor;
                }
                else
                {
                    var legacy = qualityButtons[i].GetComponentInChildren<Text>(true);
                    if (legacy != null)
                        legacy.color = targetTextColor;
                }
            }
        }

        if (qualitySelector)
            qualitySelector.SetIndex(_selectedQualityIndex, notify: false);
    }

    private void UpdateVsyncVisual(bool isOn)
    {
        Image target = vsyncBackgroundImage != null
            ? vsyncBackgroundImage
            : (vsyncToggle != null ? vsyncToggle.targetGraphic as Image : null);

        if (target != null)
            target.color = isOn ? vsyncOnColor : vsyncOffColor;

        string label = isOn ? vsyncOnLabel : vsyncOffLabel;

        TMP_Text tmpText = vsyncStateText != null
            ? vsyncStateText
            : (vsyncToggle != null ? vsyncToggle.GetComponentInChildren<TMP_Text>(true) : null);

        if (tmpText != null)
        {
            tmpText.text = label;
        }
        else if (vsyncToggle != null)
        {
            Text legacyText = vsyncToggle.GetComponentInChildren<Text>(true);
            if (legacyText != null)
                legacyText.text = label;
        }
    }

    public void ApplyAndSaveSettings()
    {
        int modeIdx = displayModeSelector ? displayModeSelector.CurrentIndex : DEFAULT_DISPLAY_MODE;
        int resIdx  = resolutionDropdown
            ? Mathf.Clamp(resolutionDropdown.value, 0, ResolutionPresets.Length - 1)
            : DEFAULT_RES_INDEX;
        ResolutionPreset res = ResolutionPresets[resIdx];

        int quality = (qualityButtons != null && qualityButtons.Length > 0)
            ? _selectedQualityIndex
            : (qualitySelector ? qualitySelector.CurrentIndex : QualitySettings.GetQualityLevel());
        int fpsIdx  = fpsLimitSelector ? fpsLimitSelector.CurrentIndex : DEFAULT_FPS_INDEX;
        bool vsync  = vsyncToggle && vsyncToggle.isOn;
        float fov   = fovSlider ? fovSlider.value : DEFAULT_FOV;

        PlayerPrefs.SetInt(KEY_DISPLAY_MODE, modeIdx);
        PlayerPrefs.SetInt(KEY_RES_W, res.Width);
        PlayerPrefs.SetInt(KEY_RES_H, res.Height);
        PlayerPrefs.SetInt(KEY_QUALITY, quality);
        PlayerPrefs.SetInt(KEY_FPS_INDEX, fpsIdx);
        PlayerPrefs.SetInt(KEY_VSYNC, vsync ? 1 : 0);
        PlayerPrefs.SetFloat(KEY_FOV, fov);
        PlayerPrefs.Save();

        ApplySystemGraphics(modeIdx, res.Width, res.Height, quality, fpsIdx, vsync, fov);
        AudioManager.instance?.PlaySE(SEType.ButtonClick);
    }

    public void ResetToDefault()
    {
        if (displayModeSelector) displayModeSelector.SetIndex(DEFAULT_DISPLAY_MODE, notify: false);
        if (resolutionDropdown)
        {
            resolutionDropdown.SetValueWithoutNotify(DEFAULT_RES_INDEX);
            resolutionDropdown.RefreshShownValue();
        }
        SelectQuality(DEFAULT_QUALITY_INDEX);
        if (fpsLimitSelector) fpsLimitSelector.SetIndex(DEFAULT_FPS_INDEX, notify: false);
        if (vsyncToggle) vsyncToggle.SetIsOnWithoutNotify(false);
        UpdateVsyncVisual(false);
        if (fovSlider) fovSlider.SetValueWithoutNotify(DEFAULT_FOV);
        UpdateFovText(DEFAULT_FOV);

        ApplyAndSaveSettings();
    }

    private void UpdateFovText(float value)
    {
        if (fovValueText) fovValueText.text = Mathf.RoundToInt(value).ToString();
    }

    private static void ApplySystemGraphics(int modeIdx, int width, int height, int quality, int fpsIdx, bool vsync, float fov)
    {
        FullScreenMode mode = modeIdx switch
        {
            0 => FullScreenMode.FullScreenWindow,
            1 => FullScreenMode.ExclusiveFullScreen,
            _ => FullScreenMode.Windowed
        };
        Screen.SetResolution(width, height, mode);
        QualitySettings.SetQualityLevel(Mathf.Clamp(quality, 0, QualitySettings.names.Length - 1), true);

        QualitySettings.vSyncCount = vsync ? 1 : 0;
        int targetFps = FpsOptions[Mathf.Clamp(fpsIdx, 0, FpsOptions.Length - 1)];
        Application.targetFrameRate = vsync ? -1 : targetFps;

        CurrentFov = fov;
        OnFovChanged?.Invoke(fov);
    }
}