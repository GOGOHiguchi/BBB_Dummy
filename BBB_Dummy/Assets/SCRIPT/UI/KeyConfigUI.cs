using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class KeyConfigUI : MonoBehaviour
{
    [Header("キー一覧生成")]
    [SerializeField] private Transform keyListRoot;
    [SerializeField] private KeyBindRowUI rowPrefab;

    [Header("カメラ操作設定")]
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private TMP_Text sensitivityValueText;
    [SerializeField] private Toggle invertYToggle;

    [Header("ボタン・入力待ちオーバーレイ")]
    [SerializeField] private Button resetDefaultButton;
    [SerializeField] private GameObject rebindOverlay;
    [SerializeField] private TMP_Text rebindMessageText;

    private readonly List<KeyBindRowUI> _rows = new List<KeyBindRowUI>();
    private GameAction? _waitingAction;
    private bool _skipCurrentFrame;

    private void Awake()
    {
        // 全GameAction分の行を自動生成
        foreach (GameAction action in Enum.GetValues(typeof(GameAction)))
        {
            var row = Instantiate(rowPrefab, keyListRoot);
            row.Setup(action, StartRebind);
            _rows.Add(row);
        }

        if (sensitivitySlider)
        {
            sensitivitySlider.minValue = 0.2f;
            sensitivitySlider.maxValue = 3.0f;
            sensitivitySlider.onValueChanged.AddListener(val =>
            {
                KeyConfigManager.SetMouseSensitivity(val);
                if (sensitivityValueText) sensitivityValueText.text = val.ToString("F2");
            });
        }

        if (invertYToggle)
            invertYToggle.onValueChanged.AddListener(KeyConfigManager.SetInvertCameraY);

        if (resetDefaultButton)
        {
            resetDefaultButton.onClick.AddListener(() =>
            {
                KeyConfigManager.ResetToDefaults();
                RefreshAllUI();
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
            });
        }

        if (rebindOverlay) rebindOverlay.SetActive(false);
    }

    private void OnEnable()
    {
        KeyConfigManager.OnCancelRebindRequested += CancelRebind;
        KeyConfigManager.OnBindingsChanged += RefreshAllUI;
        RefreshAllUI();
    }

    private void OnDisable()
    {
        CancelRebind();
        KeyConfigManager.OnCancelRebindRequested -= CancelRebind;
        KeyConfigManager.OnBindingsChanged -= RefreshAllUI;
    }

    private void StartRebind(GameAction action)
    {
        _waitingAction = action;
        _skipCurrentFrame = true; // ボタンを押したクリック自体を誤検知しないための対策
        KeyConfigManager.IsRebinding = true;

        if (rebindMessageText)
            rebindMessageText.text = $"「{KeyConfigManager.GetActionLabel(action)}」に割り当てるキーを押してください\n(ESCキーでキャンセル)";
        if (rebindOverlay) rebindOverlay.SetActive(true);
    }

    private void CancelRebind()
    {
        _waitingAction = null;
        KeyConfigManager.IsRebinding = false;
        if (rebindOverlay) rebindOverlay.SetActive(false);
    }

    private void Update()
    {
        if (!_waitingAction.HasValue) return;

        if (_skipCurrentFrame)
        {
            _skipCurrentFrame = false;
            return;
        }

        // 1. キーボード検知
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                CancelRebind();
                return;
            }

            foreach (var keyCtrl in kb.allKeys)
            {
                if (keyCtrl != null && keyCtrl.wasPressedThisFrame)
                {
                    // EnterやWindowsキーなど誤爆しやすいキーを除外したい場合はここで弾く
                    if (keyCtrl.keyCode == Key.LeftMeta || keyCtrl.keyCode == Key.RightMeta) continue;

                    KeyConfigManager.SetBinding(_waitingAction.Value, KeyConfigManager.Binding.FromKey(keyCtrl.keyCode));
                    AudioManager.instance?.PlaySE(SEType.ButtonClick);
                    CancelRebind();
                    return;
                }
            }
        }

        // 2. マウスボタン検知
        var mouse = Mouse.current;
        if (mouse != null)
        {
            int clickedBtn = -1;
            if (mouse.leftButton.wasPressedThisFrame)    clickedBtn = 0;
            else if (mouse.rightButton.wasPressedThisFrame)   clickedBtn = 1;
            else if (mouse.middleButton.wasPressedThisFrame)  clickedBtn = 2;
            else if (mouse.backButton.wasPressedThisFrame)    clickedBtn = 3;
            else if (mouse.forwardButton.wasPressedThisFrame) clickedBtn = 4;

            if (clickedBtn >= 0)
            {
                KeyConfigManager.SetBinding(_waitingAction.Value, KeyConfigManager.Binding.FromMouse(clickedBtn));
                AudioManager.instance?.PlaySE(SEType.ButtonClick);
                CancelRebind();
            }
        }
    }

    private void RefreshAllUI()
    {
        foreach (var row in _rows) row.Refresh();

        if (sensitivitySlider) sensitivitySlider.SetValueWithoutNotify(KeyConfigManager.MouseSensitivity);
        if (sensitivityValueText) sensitivityValueText.text = KeyConfigManager.MouseSensitivity.ToString("F2");
        if (invertYToggle) invertYToggle.SetIsOnWithoutNotify(KeyConfigManager.InvertCameraY);
    }
}