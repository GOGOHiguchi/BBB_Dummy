using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class KeyConfigUI : MonoBehaviour
{
    [Serializable]
    public class KeyCategoryGroup
    {
        public string categoryName;
        public Transform container;
        public List<GameAction> actions = new List<GameAction>();
    }

    [Header("キー一覧生成（グループ別）")]
    [SerializeField] private RectTransform scrollContentRoot;
    [SerializeField] private KeyBindRowUI rowPrefab;
    [SerializeField] private List<KeyCategoryGroup> categoryGroups = new List<KeyCategoryGroup>();
    [SerializeField] private Transform fallbackKeyListRoot;
    [SerializeField] private bool destroyPlaceholderRows = true;

    [Header("マウスカメラ設定")]
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private TMP_Text sensitivityValueText;
    [SerializeField] private Toggle invertYToggle;

    [Header("コントローラー設定（任意・UI配置したものを接続）")]
    [SerializeField] private TMP_Dropdown controllerLabelDropdown; // 0:自動, 1:Xbox, 2:PS, 3:Nintendo
    [SerializeField] private Slider padSensitivitySlider;
    [SerializeField] private TMP_Text padSensitivityValueText;
    [SerializeField] private Toggle padInvertYToggle;
    [SerializeField] private Slider deadzoneSlider;
    [SerializeField] private TMP_Text deadzoneValueText;

    [Header("ボタン・入力待ちオーバーレイ")]
    [SerializeField] private Button resetDefaultButton;
    [SerializeField] private GameObject rebindOverlay;
    [SerializeField] private TMP_Text rebindMessageText;
    [SerializeField] private Transform bottomButtonContainer;

    private readonly List<KeyBindRowUI> _rows = new List<KeyBindRowUI>();
    private GameAction? _waitingAction;
    private bool _waitingForPad;
    private bool _skipCurrentFrame;

    private void Reset()
    {
        SetupDefaultCategories();
    }

    [ContextMenu("デフォルトのカテゴリ分けをセット")]
    private void SetupDefaultCategories()
    {
        categoryGroups = new List<KeyCategoryGroup>
        {
            new KeyCategoryGroup
            {
                categoryName = "CameraOption (カメラ)",
                actions = new List<GameAction> { GameAction.CameraZoomModifier }
            },
            new KeyCategoryGroup
            {
                categoryName = "MoveOption (移動・基本)",
                actions = new List<GameAction>
                {
                    GameAction.MoveForward, GameAction.MoveBackward,
                    GameAction.MoveLeft, GameAction.MoveRight, GameAction.Jump
                }
            },
            new KeyCategoryGroup
            {
                categoryName = "Battle_BallOption (戦闘・ボール)",
                actions = new List<GameAction>
                {
                    GameAction.ChargeAndFire, GameAction.AimLine,
                    GameAction.Interact, GameAction.CancelThrow
                }
            },
            new KeyCategoryGroup
            {
                categoryName = "ItemOption (アイテム・スロット)",
                actions = new List<GameAction>
                {
                    GameAction.Slot1, GameAction.Slot2, GameAction.Slot3,
                    GameAction.PreviousSlot, GameAction.NextSlot
                }
            },
            new KeyCategoryGroup
            {
                categoryName = "SystemOption (チャット・ミニマップ)",
                actions = new List<GameAction>
                {
                    GameAction.ChatToggle, GameAction.EmoteWheel,
                    GameAction.MiniMapToggle, GameAction.MiniMapZoomIn, GameAction.MiniMapZoomOut
                }
            }
        };
    }

    private void Awake()
    {
        BuildKeyRows();
        SetupOptionControls();
        if (rebindOverlay) rebindOverlay.SetActive(false);
    }

    private void SetupOptionControls()
    {
        if (sensitivitySlider)
        {
            sensitivitySlider.minValue = 0.2f;
            sensitivitySlider.maxValue = 3.0f;
            sensitivitySlider.onValueChanged.AddListener(val =>
            {
                KeyConfigManager.SetMouseSensitivity(val, saveImmediately: false);
                if (sensitivityValueText) sensitivityValueText.text = val.ToString("F2");
            });
        }

        if (invertYToggle)
        {
            invertYToggle.onValueChanged.AddListener(isOn =>
            {
                KeyConfigManager.SetInvertCameraY(isOn);
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
            });
        }

        if (controllerLabelDropdown)
        {
            controllerLabelDropdown.ClearOptions();
            controllerLabelDropdown.AddOptions(new List<string>
            {
                "自動判別",
                "Xbox (A/B/X/Y)",
                "PlayStation (×/○/□/△)",
                "Nintendo (B/A/Y/X)"
            });
            controllerLabelDropdown.onValueChanged.AddListener(idx =>
            {
                KeyConfigManager.SetControllerLabelType((ControllerLabelType)idx);
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
            });
        }

        if (padSensitivitySlider)
        {
            padSensitivitySlider.minValue = 0.2f;
            padSensitivitySlider.maxValue = 4.0f;
            padSensitivitySlider.onValueChanged.AddListener(val =>
            {
                KeyConfigManager.SetPadSensitivity(val, saveImmediately: false);
                if (padSensitivityValueText) padSensitivityValueText.text = val.ToString("F2");
            });
        }

        if (padInvertYToggle)
        {
            padInvertYToggle.onValueChanged.AddListener(isOn =>
            {
                KeyConfigManager.SetPadInvertCameraY(isOn);
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
            });
        }

        if (deadzoneSlider)
        {
            deadzoneSlider.minValue = 0.05f;
            deadzoneSlider.maxValue = 0.50f;
            deadzoneSlider.onValueChanged.AddListener(val =>
            {
                KeyConfigManager.SetStickDeadzone(val, saveImmediately: false);
                if (deadzoneValueText) deadzoneValueText.text = Mathf.RoundToInt(val * 100f) + "%";
            });
        }

        if (resetDefaultButton)
        {
            resetDefaultButton.onClick.AddListener(() =>
            {
                CancelRebind();
                KeyConfigManager.ResetToDefaults();
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
            });
        }
    }

    private void BuildKeyRows()
    {
        if (!rowPrefab)
        {
            Debug.LogError("[KeyConfigUI] rowPrefab が未設定です。", this);
            return;
        }

        var spawned = new HashSet<GameAction>();

        foreach (var group in categoryGroups)
        {
            if (group.container == null) continue;

            if (destroyPlaceholderRows)
            {
                for (int i = group.container.childCount - 1; i >= 0; i--)
                {
                    Transform child = group.container.GetChild(i);
                    if (child.GetComponent<KeyBindRowUI>() != null)
                    {
                        child.SetParent(null);
                        Destroy(child.gameObject);
                    }
                }
            }

            foreach (var action in group.actions)
            {
                if (!spawned.Add(action)) continue;
                var row = Instantiate(rowPrefab, group.container);
                row.name = $"Row_{action}";
                row.Setup(
                    action,
                    a => StartRebind(a, forPad: false),
                    a => StartRebind(a, forPad: true)
                );
                _rows.Add(row);
            }
        }

        foreach (GameAction action in Enum.GetValues(typeof(GameAction)))
        {
            if (spawned.Contains(action) || fallbackKeyListRoot == null) continue;
            var row = Instantiate(rowPrefab, fallbackKeyListRoot);
            row.name = $"Row_{action}";
            row.Setup(
                action,
                a => StartRebind(a, forPad: false),
                a => StartRebind(a, forPad: true)
            );
            _rows.Add(row);
        }

        if (bottomButtonContainer != null)
            bottomButtonContainer.SetAsLastSibling();
    }

    private void OnEnable()
    {
        KeyConfigManager.OnCancelRebindRequested += HandleCancelRebindRequested;
        KeyConfigManager.OnBindingsChanged += RefreshAllUI;
        InputSystem.onDeviceChange += OnDeviceChanged;
        RefreshAllUI();
        StartCoroutine(RebuildLayoutsCoroutine());
    }

    private void OnDisable()
    {
        CancelRebind();
        KeyConfigManager.SaveIfDirty();
        KeyConfigManager.OnCancelRebindRequested -= HandleCancelRebindRequested;
        KeyConfigManager.OnBindingsChanged -= RefreshAllUI;
        InputSystem.onDeviceChange -= OnDeviceChanged;
    }

    private void OnApplicationQuit() => KeyConfigManager.SaveIfDirty();

    private void OnDeviceChanged(InputDevice device, InputDeviceChange change)
    {
        if (device is Gamepad) RefreshAllUI();
    }

    private IEnumerator RebuildLayoutsCoroutine()
    {
        if (bottomButtonContainer != null)
            bottomButtonContainer.SetAsLastSibling();

        Canvas.ForceUpdateCanvases();
        foreach (var group in categoryGroups)
        {
            if (group.container is RectTransform rt)
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
        yield return null;
        if (scrollContentRoot)
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollContentRoot);
    }

    private void StartRebind(GameAction action, bool forPad)
    {
        CancelRebind();
        EventSystem.current?.SetSelectedGameObject(null);

        _waitingAction = action;
        _waitingForPad = forPad;
        _skipCurrentFrame = true;
        KeyConfigManager.IsRebinding = true;

        AudioManager.instance?.PlaySE(SEType.ButtonClick);

        foreach (var row in _rows)
        {
            bool isTarget = row.Action == action;
            row.SetWaitingState(isTarget && !forPad, isTarget && forPad);
        }

        if (rebindMessageText)
        {
            string deviceLabel = forPad ? "コントローラーのボタン" : "キー / マウスボタン";
            rebindMessageText.text = $"「{KeyConfigManager.GetActionLabel(action)}」に割り当てる{deviceLabel}を押してください\n(ESCキーでキャンセル)";
        }
        if (rebindOverlay) rebindOverlay.SetActive(true);
    }

    private void HandleCancelRebindRequested() => CancelRebind(recordEndFrame: true);

    private void CancelRebind(bool recordEndFrame = false)
    {
        _waitingAction = null;
        _waitingForPad = false;

        if (recordEndFrame)
            KeyConfigManager.MarkRebindEnded();
        else
            KeyConfigManager.IsRebinding = false;

        if (rebindOverlay) rebindOverlay.SetActive(false);
        foreach (var row in _rows)
            row.SetWaitingState(false, false);
    }

    private void Update()
    {
        if (!_waitingAction.HasValue) return;

        if (_skipCurrentFrame)
        {
            _skipCurrentFrame = false;
            return;
        }

        // ESCキーでキャンセル
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CancelRebind(recordEndFrame: true);
            return;
        }

        GameAction target = _waitingAction.Value;

        if (_waitingForPad)
        {
            if (KeyConfigManager.TryGetPressedPadButtonThisFrame(out KeyConfigManager.PadBinding capturedPad))
            {
                if (KeyConfigManager.SetPadBinding(target, capturedPad))
                {
                    AudioManager.instance?.PlaySE(SEType.ButtonClick);
                    CancelRebind(recordEndFrame: true);
                }
            }
        }
        else
        {
            if (KeyConfigManager.TryGetPressedBindingThisFrame(out KeyConfigManager.Binding captured, allowScroll: true))
            {
                if (captured.isScroll && !KeyConfigManager.AllowsScroll(target))
                {
                    if (rebindMessageText)
                        rebindMessageText.text = $"「{KeyConfigManager.GetActionLabel(target)}」にはホイールを割り当てられません\n別のキーを押してください (ESCキーでキャンセル)";
                    return;
                }

                if (KeyConfigManager.SetBinding(target, captured))
                {
                    AudioManager.instance?.PlaySE(SEType.ButtonClick);
                    CancelRebind(recordEndFrame: true);
                }
            }
        }
    }

    private void RefreshAllUI()
    {
        foreach (var row in _rows) row.Refresh();

        if (sensitivitySlider) sensitivitySlider.SetValueWithoutNotify(KeyConfigManager.MouseSensitivity);
        if (sensitivityValueText) sensitivityValueText.text = KeyConfigManager.MouseSensitivity.ToString("F2");
        if (invertYToggle) invertYToggle.SetIsOnWithoutNotify(KeyConfigManager.InvertCameraY);

        if (controllerLabelDropdown) controllerLabelDropdown.SetValueWithoutNotify((int)KeyConfigManager.LabelType);
        if (padSensitivitySlider) padSensitivitySlider.SetValueWithoutNotify(KeyConfigManager.PadSensitivity);
        if (padSensitivityValueText) padSensitivityValueText.text = KeyConfigManager.PadSensitivity.ToString("F2");
        if (padInvertYToggle) padInvertYToggle.SetIsOnWithoutNotify(KeyConfigManager.PadInvertCameraY);
        if (deadzoneSlider) deadzoneSlider.SetValueWithoutNotify(KeyConfigManager.StickDeadzone);
        if (deadzoneValueText) deadzoneValueText.text = Mathf.RoundToInt(KeyConfigManager.StickDeadzone * 100f) + "%";
    }
}