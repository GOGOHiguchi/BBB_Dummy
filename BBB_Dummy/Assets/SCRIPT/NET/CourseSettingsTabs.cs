using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CourseSettingsTabs : MonoBehaviour
{
    [Header("Tabs")]
    [SerializeField] private Button battleTabButton;
    [SerializeField] private Button courseTabButton;

    [Header("Panels")]
    [SerializeField] private GameObject battleSettingsPanel;
    [SerializeField] private GameObject courseSettingsPanel;

    [Header("Course Data & Prefab")]
    [SerializeField] private CourseDatabase courseDatabase;
    [SerializeField] private CourseUIItem courseUIPrefab;

    [Header("Course-list UI")]
    [SerializeField] private Transform enabledCourseContent;
    [SerializeField] private Transform excludedCourseContent;
    [SerializeField] private Button enableAllCoursesButton;
    [SerializeField] private TMP_Text enabledCountLabel;
    [SerializeField] private TMP_Text excludedCountLabel;

    [Header("Hole count")]
    [SerializeField] private Slider holeCountSlider;
    [SerializeField] private TMP_Text holeCountLabel;

    [Header("Biome buttons: 草原, 海岸, 砂漠, 雪原, 都市")]
    [SerializeField] private Button[] biomeButtons = new Button[5];
    [SerializeField] private TMP_Text biomeLabel;

    private static readonly string[] Biomes = { "草原", "海岸", "砂漠", "雪原", "都市" };

    private readonly List<CourseUIItem> spawnedItems = new();
    private readonly HashSet<CourseUIItem> excluded = new();
    private int selectedBiomeIndex;
    private bool initialized;
    private bool isEditable; // フェイルセーフ: 権限付与までは必ず編集不可

    /// <summary>ホストが設定を変更したときに発火（LobbyManagerが購読してクライアントへ同期）</summary>
    public event Action<TournamentSettingsData> OnSettingsChangedByHost;

    private void Awake() { Initialize(); }

    public void Initialize()
    {
        if (initialized) return;
        initialized = true;

        if (battleTabButton) battleTabButton.onClick.AddListener(ShowBattle);
        if (courseTabButton) courseTabButton.onClick.AddListener(ShowCourses);
        if (enableAllCoursesButton) enableAllCoursesButton.onClick.AddListener(EnableAll);
        if (holeCountSlider) holeCountSlider.onValueChanged.AddListener(OnHoleSliderChanged);

        BindBiomeButtons();
        SetTabButtonsVisible(false);
        BuildCourseList();
        SetupHoleSlider();
        ApplyInteractableState();
        Close();
    }

    /// <summary>ホスト権限の有無に応じてUIの編集可否を切り替える</summary>
    public void SetEditable(bool editable)
    {
        Initialize();
        isEditable = editable;
        ApplyInteractableState();
    }

    private void ApplyInteractableState()
    {
        if (enableAllCoursesButton) enableAllCoursesButton.interactable = isEditable;
        if (holeCountSlider) holeCountSlider.interactable = isEditable;

        if (biomeButtons != null)
        {
            for (int i = 0; i < biomeButtons.Length; i++)
            {
                if (biomeButtons[i]) biomeButtons[i].interactable = isEditable;
            }
        }

        foreach (var item in spawnedItems)
        {
            if (item == null) continue;
            foreach (var btn in item.GetComponentsInChildren<Button>(true))
            {
                btn.interactable = isEditable;
            }
        }
    }

    private void BindBiomeButtons()
    {
        for (int i = 0; i < biomeButtons.Length && i < Biomes.Length; i++)
        {
            int index = i;
            if (biomeButtons[i]) biomeButtons[i].onClick.AddListener(() => SelectBiome(index));
        }
        UpdateBiomeLabel();
    }

    private void SelectBiome(int index)
    {
        if (!isEditable) return;
        if (index < 0 || index >= Biomes.Length) return;

        selectedBiomeIndex = index;
        UpdateBiomeLabel();
        NotifyHostSettingsChanged();
    }

    private void UpdateBiomeLabel()
    {
        if (biomeLabel)
            biomeLabel.text = "バイオーム：" + Biomes[Mathf.Clamp(selectedBiomeIndex, 0, Biomes.Length - 1)];
    }

    private void BuildCourseList()
    {
        ClearContainer(enabledCourseContent);
        ClearContainer(excludedCourseContent);
        spawnedItems.Clear();
        excluded.Clear();

        if (courseDatabase == null || courseUIPrefab == null)
        {
            Debug.LogWarning("[CourseSettingsTabs] CourseDatabase または CourseUI Prefab が未設定です。", this);
            UpdateCounts();
            return;
        }

        foreach (var course in courseDatabase.Courses)
        {
            CourseUIItem item = Instantiate(courseUIPrefab, enabledCourseContent);
            Sprite biomeSprite = courseDatabase.GetBiomeSprite(course.biome);
            item.Setup(course, biomeSprite, ToggleCourse);
            spawnedItems.Add(item);
        }

        UpdateCounts();
        ApplyInteractableState();
    }

    private void ClearContainer(Transform parent)
    {
        if (parent == null) return;
        for (int i = parent.childCount - 1; i >= 0; i--)
            Destroy(parent.GetChild(i).gameObject);
    }

    private void SetupHoleSlider()
    {
        if (!holeCountSlider) return;
        holeCountSlider.wholeNumbers = true;
        holeCountSlider.minValue = 1;
        holeCountSlider.maxValue = Mathf.Max(1, ActiveCount());
        holeCountSlider.SetValueWithoutNotify(Mathf.Clamp(holeCountSlider.value, 1, holeCountSlider.maxValue));
        UpdateHoleLabel(holeCountSlider.value);
    }

    private void OnHoleSliderChanged(float value)
    {
        if (!isEditable)
        {
            UpdateHoleLabel(holeCountSlider.value);
            return;
        }

        UpdateHoleLabel(value);
        NotifyHostSettingsChanged();
    }

    private void ToggleCourse(CourseUIItem item)
    {
        if (!isEditable) return; // 二重ガード
        if (item == null) return;

        bool isEnabled = !excluded.Contains(item);
        if (isEnabled && ActiveCount() <= 1) return; // 最低1コース保証

        if (isEnabled)
        {
            excluded.Add(item);
            if (excludedCourseContent) item.transform.SetParent(excludedCourseContent, false);
        }
        else
        {
            excluded.Remove(item);
            if (enabledCourseContent) item.transform.SetParent(enabledCourseContent, false);
        }

        item.SetEnabledState(!excluded.Contains(item));
        UpdateCounts();
        UpdateHoleLimitWithoutNotify();
        NotifyHostSettingsChanged();
    }

    private void EnableAll()
    {
        if (!isEditable) return; // 二重ガード
        if (excluded.Count == 0) return;

        excluded.Clear();
        foreach (var item in spawnedItems)
        {
            if (item == null) continue;
            if (enabledCourseContent) item.transform.SetParent(enabledCourseContent, false);
            item.SetEnabledState(true);
        }

        UpdateCounts();
        UpdateHoleLimitWithoutNotify();
        NotifyHostSettingsChanged();
    }

    /// <summary>
    /// 現在のUI状態から整合性チェック済みの設定データを生成する（ホスト送信・試合開始用）。
    /// </summary>
    public TournamentSettingsData BuildValidatedSettings(bool checkBuildSettings = true)
    {
        Initialize();

        var raw = new TournamentSettingsData
        {
            enabledSceneNames = GetEnabledSceneNames(),
            holeCount = holeCountSlider ? Mathf.RoundToInt(holeCountSlider.value) : 1,
            selectedBiomeIndex = selectedBiomeIndex
        };

        return raw.Sanitize(courseDatabase, checkBuildSettings);
    }

    /// <summary>
    /// ホストから受信した設定をクライアント側のUIへ反映する（イベント再発火なし）。
    /// </summary>
    public void ApplySyncedSettings(TournamentSettingsData incoming)
    {
        Initialize();
        if (incoming == null) return;

        var safeData = incoming.Sanitize(courseDatabase, checkBuildSettings: false);
        var enabledSet = new HashSet<string>(safeData.enabledSceneNames);

        excluded.Clear();
        foreach (var item in spawnedItems)
        {
            if (item == null || item.Data == null) continue;

            bool shouldEnable = enabledSet.Contains(item.Data.sceneName);
            if (shouldEnable)
            {
                if (enabledCourseContent) item.transform.SetParent(enabledCourseContent, false);
                item.SetEnabledState(true);
            }
            else
            {
                excluded.Add(item);
                if (excludedCourseContent) item.transform.SetParent(excludedCourseContent, false);
                item.SetEnabledState(false);
            }
        }

        selectedBiomeIndex = Mathf.Clamp(safeData.selectedBiomeIndex, 0, Biomes.Length - 1);
        UpdateBiomeLabel();
        UpdateCounts();

        if (holeCountSlider)
        {
            int active = Mathf.Max(1, ActiveCount());
            holeCountSlider.minValue = 1;
            holeCountSlider.maxValue = active;
            holeCountSlider.SetValueWithoutNotify(Mathf.Clamp(safeData.holeCount, 1, active));
            UpdateHoleLabel(holeCountSlider.value);
        }

        ApplyInteractableState();
    }

    private void NotifyHostSettingsChanged()
    {
        if (!isEditable) return;
        OnSettingsChangedByHost?.Invoke(BuildValidatedSettings(checkBuildSettings: false));
    }

    /// <summary>現在有効になっているコースのシーン名一覧を取得する（GameManager連携用）</summary>
    public List<string> GetEnabledSceneNames()
    {
        var result = new List<string>();
        foreach (var item in spawnedItems)
        {
            if (item != null && !excluded.Contains(item) && item.Data != null)
                result.Add(item.Data.sceneName);
        }
        return result;
    }

    private int ActiveCount() => spawnedItems.Count - excluded.Count;

    private void UpdateCounts()
    {
        int enabled = ActiveCount();
        int total = spawnedItems.Count;
        if (enabledCountLabel) enabledCountLabel.text = $"有効 ({enabled})";
        if (excludedCountLabel) excludedCountLabel.text = $"無効 ({total - enabled})";
    }

    private void UpdateHoleLimitWithoutNotify()
    {
        if (!holeCountSlider) return;
        int active = Mathf.Max(1, ActiveCount());
        holeCountSlider.maxValue = active;
        holeCountSlider.SetValueWithoutNotify(Mathf.Clamp(holeCountSlider.value, 1, active));
        UpdateHoleLabel(holeCountSlider.value);
    }

    private void UpdateHoleLabel(float value)
    {
        if (holeCountLabel) holeCountLabel.text = Mathf.RoundToInt(value) + "/" + Mathf.Max(1, ActiveCount());
    }

    public bool IsAnyPanelOpen =>
        (battleSettingsPanel != null && battleSettingsPanel.activeSelf) ||
        (courseSettingsPanel != null && courseSettingsPanel.activeSelf);

    public void Open()
    {
        Initialize();
        SetTabButtonsVisible(true);
        ShowBattle();
        ApplyInteractableState();

        // ロビー操作でカーソルがロックされている場合の対策
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close()
    {
        SetTabButtonsVisible(false);
        if (battleSettingsPanel) battleSettingsPanel.SetActive(false);
        if (courseSettingsPanel) courseSettingsPanel.SetActive(false);
    }

    private void ShowBattle()
    {
        if (battleSettingsPanel) battleSettingsPanel.SetActive(true);
        if (courseSettingsPanel) courseSettingsPanel.SetActive(false);
    }

    private void ShowCourses()
    {
        if (battleSettingsPanel) battleSettingsPanel.SetActive(false);
        if (courseSettingsPanel) courseSettingsPanel.SetActive(true);
    }

    public void SetTabButtonsVisible(bool visible)
    {
        if (battleTabButton) battleTabButton.gameObject.SetActive(visible);
        if (courseTabButton) courseTabButton.gameObject.SetActive(visible);
    }
}