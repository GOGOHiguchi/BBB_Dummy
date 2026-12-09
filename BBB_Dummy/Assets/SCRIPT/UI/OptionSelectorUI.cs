using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 中央テキスト＋左右ボタン（◀ 項目 ▶）用の汎用セレクター
/// 画面モード・解像度・画質・FPS上限などで共通して使い回せます
/// </summary>
public class OptionSelectorUI : MonoBehaviour
{
    [Header("UI参照")]
    [SerializeField] private Button prevButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private TextMeshProUGUI valueLabel;

    [Header("選択肢（Inspectorまたはコードから設定）")]
    [SerializeField] private List<string> options = new List<string>();
    [SerializeField] private bool loopSelection = true; // 端まで行ったら反対側へループするか

    public int CurrentIndex { get; private set; }
    public event Action<int> OnValueChanged;

    private void Awake()
    {
        if (prevButton != null) prevButton.onClick.AddListener(SelectPrevious);
        if (nextButton != null) nextButton.onClick.AddListener(SelectNext);
    }

    private void OnDestroy()
    {
        if (prevButton != null) prevButton.onClick.RemoveListener(SelectPrevious);
        if (nextButton != null) nextButton.onClick.RemoveListener(SelectNext);
    }

    /// <summary>
    /// 選択肢と初期インデックスをセットする
    /// </summary>
    public void Setup(List<string> optionLabels, int initialIndex = 0)
    {
        options = optionLabels;
        SetIndex(initialIndex, notify: false);
    }

    public void SetIndex(int index, bool notify = true)
    {
        if (options == null || options.Count == 0) return;

        CurrentIndex = Mathf.Clamp(index, 0, options.Count - 1);
        UpdateView();

        if (notify)
        {
            OnValueChanged?.Invoke(CurrentIndex);
        }
    }

    private void SelectPrevious()
    {
        if (options == null || options.Count == 0) return;

        int next = CurrentIndex - 1;
        if (next < 0)
        {
            next = loopSelection ? options.Count - 1 : 0;
        }

        if (next != CurrentIndex)
        {
            PlayClickSE();
            SetIndex(next, notify: true);
        }
    }

    private void SelectNext()
    {
        if (options == null || options.Count == 0) return;

        int next = CurrentIndex + 1;
        if (next >= options.Count)
        {
            next = loopSelection ? 0 : options.Count - 1;
        }

        if (next != CurrentIndex)
        {
            PlayClickSE();
            SetIndex(next, notify: true);
        }
    }

    private void UpdateView()
    {
        if (valueLabel != null && options != null && options.Count > 0)
        {
            valueLabel.text = options[CurrentIndex];
        }

        if (!loopSelection)
        {
            if (prevButton != null) prevButton.interactable = CurrentIndex > 0;
            if (nextButton != null) nextButton.interactable = CurrentIndex < options.Count - 1;
        }
    }

    private void PlayClickSE()
    {
        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySE(SEType.ButtonClick);
        }
    }
}