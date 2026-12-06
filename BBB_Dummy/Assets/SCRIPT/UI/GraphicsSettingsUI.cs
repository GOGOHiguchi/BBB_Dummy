using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GraphicsSettingsUI : MonoBehaviour
{
    // ゲーム内のカメラからFOVを参照するためのイベント＆プロパティ
    public static float CurrentFov { get; private set; } = 75f;
    public static event Action<float> OnFovChanged;

    [Header("UIパーツ")]
    [SerializeField] private TMP_Dropdown displayModeDropdown;
    [SerializeField] private TMP_Dropdown resolutionDropdown;
    [SerializeField] private TMP_Dropdown qualityDropdown;
    [SerializeField] private TMP_Dropdown fpsLimitDropdown;
    [SerializeField] private Toggle vsyncToggle;
    [SerializeField] private Slider fovSlider;
    [SerializeField] private TMP_Text fovValueText;

    [Header("下部ボタン")]
    [SerializeField] private Button applyButton;
    [SerializeField] private Button resetDefaultButton;

    private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
    private readonly int[] _fpsOptions = { 60, 120, 144, 240, -1 }; // -1は無制限

    private const string KEY_DISPLAY_MODE = "GFX_DISPLAY_MODE";
    private const string KEY_RES_W        = "GFX_RES_W";
    private const string KEY_RES_H        = "GFX_RES_H";
    private const string KEY_QUALITY      = "GFX_QUALITY";
    private const string KEY_FPS_INDEX    = "GFX_FPS_INDEX";
    private const string KEY_VSYNC        = "GFX_VSYNC";
    private const string KEY_FOV          = "GFX_FOV";

    private void Awake()
    {
        SetupDropdownOptions();

        if (fovSlider) fovSlider.onValueChanged.AddListener(val => UpdateFovText(val));
        if (applyButton) applyButton.onClick.AddListener(ApplyAndSaveSettings);
        if (resetDefaultButton) resetDefaultButton.onClick.AddListener(ResetToDefault);
    }

    private void OnEnable()
    {
        LoadToUI();
    }

    /// <summary>
    /// ゲーム起動時にタイトルシーン等で一度呼ぶと、保存済み設定を自動適用します
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplySavedSettingsOnBoot()
    {
        int modeIdx = PlayerPrefs.GetInt(KEY_DISPLAY_MODE, 0);
        int width   = PlayerPrefs.GetInt(KEY_RES_W, Screen.currentResolution.width);
        int height  = PlayerPrefs.GetInt(KEY_RES_H, Screen.currentResolution.height);
        int quality = PlayerPrefs.GetInt(KEY_QUALITY, QualitySettings.GetQualityLevel());
        int fpsIdx  = PlayerPrefs.GetInt(KEY_FPS_INDEX, 1); // デフォルト120fps
        bool vsync  = PlayerPrefs.GetInt(KEY_VSYNC, 0) == 1;
        float fov   = PlayerPrefs.GetFloat(KEY_FOV, 75f);

        ApplySystemGraphics(modeIdx, width, height, quality, fpsIdx, vsync, fov);
    }

    private void SetupDropdownOptions()
    {
        // 画面モード
        if (displayModeDropdown)
        {
            displayModeDropdown.ClearOptions();
            displayModeDropdown.AddOptions(new List<string>
            {
                "ボーダーレス (推奨)",
                "フルスクリーン",
                "ウィンドウ"
            });
        }

        // 解像度（同じ幅×高さの重複を除外して降順に並べる）
        _resolutions.Clear();
        var resLabels = new List<string>();
        var seen = new HashSet<string>();
        for (int i = Screen.resolutions.Length - 1; i >= 0; i--)
        {
            var r = Screen.resolutions[i];
            if (r.width < 1280 || r.height < 720) continue; // 極小解像度を除外
            string key = $"{r.width} x {r.height}";
            if (seen.Add(key))
            {
                _resolutions.Add(new Vector2Int(r.width, r.height));
                resLabels.Add(key);
            }
        }
        if (_resolutions.Count == 0)
        {
            _resolutions.Add(new Vector2Int(1920, 1080));
            resLabels.Add("1920 x 1080");
        }
        if (resolutionDropdown)
        {
            resolutionDropdown.ClearOptions();
            resolutionDropdown.AddOptions(resLabels);
        }

        // 画質プリセット（Project Settings > Quality の名前をそのまま取得）
        if (qualityDropdown)
        {
            qualityDropdown.ClearOptions();
            qualityDropdown.AddOptions(new List<string>(QualitySettings.names));
        }

        // FPS上限
        if (fpsLimitDropdown)
        {
            fpsLimitDropdown.ClearOptions();
            fpsLimitDropdown.AddOptions(new List<string> { "60 FPS", "120 FPS", "144 FPS", "240 FPS", "無制限" });
        }
    }

    private void LoadToUI()
    {
        int modeIdx = PlayerPrefs.GetInt(KEY_DISPLAY_MODE, 0);
        int savedW  = PlayerPrefs.GetInt(KEY_RES_W, Screen.width);
        int savedH  = PlayerPrefs.GetInt(KEY_RES_H, Screen.height);
        int quality = PlayerPrefs.GetInt(KEY_QUALITY, QualitySettings.GetQualityLevel());
        int fpsIdx  = PlayerPrefs.GetInt(KEY_FPS_INDEX, 1);
        bool vsync  = PlayerPrefs.GetInt(KEY_VSYNC, 0) == 1;
        float fov   = PlayerPrefs.GetFloat(KEY_FOV, 75f);

        if (displayModeDropdown) displayModeDropdown.SetValueWithoutNotify(modeIdx);

        int resIdx = _resolutions.FindIndex(r => r.x == savedW && r.y == savedH);
        if (resIdx < 0) resIdx = 0;
        if (resolutionDropdown) resolutionDropdown.SetValueWithoutNotify(resIdx);

        if (qualityDropdown) qualityDropdown.SetValueWithoutNotify(Mathf.Clamp(quality, 0, QualitySettings.names.Length - 1));
        if (fpsLimitDropdown) fpsLimitDropdown.SetValueWithoutNotify(Mathf.Clamp(fpsIdx, 0, _fpsOptions.Length - 1));
        if (vsyncToggle) vsyncToggle.SetIsOnWithoutNotify(vsync);
        if (fovSlider) fovSlider.SetValueWithoutNotify(fov);
        UpdateFovText(fov);
    }

    public void ApplyAndSaveSettings()
    {
        int modeIdx = displayModeDropdown ? displayModeDropdown.value : 0;
        int resIdx  = resolutionDropdown ? Mathf.Clamp(resolutionDropdown.value, 0, _resolutions.Count - 1) : 0;
        Vector2Int res = _resolutions[resIdx];
        int quality = qualityDropdown ? qualityDropdown.value : QualitySettings.GetQualityLevel();
        int fpsIdx  = fpsLimitDropdown ? fpsLimitDropdown.value : 1;
        bool vsync  = vsyncToggle && vsyncToggle.isOn;
        float fov   = fovSlider ? fovSlider.value : 75f;

        PlayerPrefs.SetInt(KEY_DISPLAY_MODE, modeIdx);
        PlayerPrefs.SetInt(KEY_RES_W, res.x);
        PlayerPrefs.SetInt(KEY_RES_H, res.y);
        PlayerPrefs.SetInt(KEY_QUALITY, quality);
        PlayerPrefs.SetInt(KEY_FPS_INDEX, fpsIdx);
        PlayerPrefs.SetInt(KEY_VSYNC, vsync ? 1 : 0);
        PlayerPrefs.SetFloat(KEY_FOV, fov);
        PlayerPrefs.Save();

        ApplySystemGraphics(modeIdx, res.x, res.y, quality, fpsIdx, vsync, fov);
        AudioManager.instance?.PlaySE(SEType.ButtonClick);
    }

    public void ResetToDefault()
    {
        if (displayModeDropdown) displayModeDropdown.value = 0;
        if (resolutionDropdown) resolutionDropdown.value = 0;
        if (qualityDropdown) qualityDropdown.value = QualitySettings.names.Length - 1;
        if (fpsLimitDropdown) fpsLimitDropdown.value = 1; // 120 FPS
        if (vsyncToggle) vsyncToggle.isOn = false;
        if (fovSlider) fovSlider.value = 75f;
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
        int[] fpsTable = { 60, 120, 144, 240, -1 };
        int targetFps = fpsTable[Mathf.Clamp(fpsIdx, 0, fpsTable.Length - 1)];
        // VSyncがONの時はtargetFrameRateを-1にして競合を防ぐ
        Application.targetFrameRate = vsync ? -1 : targetFps;

        CurrentFov = fov;
        OnFovChanged?.Invoke(fov);
    }
}