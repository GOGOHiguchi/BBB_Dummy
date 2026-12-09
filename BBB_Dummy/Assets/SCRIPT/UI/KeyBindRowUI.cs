using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class KeyBindRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text actionNameText;

    [Header("キーボード / マウス列")]
    [SerializeField] private Button bindButton;
    [SerializeField] private TMP_Text bindKeyText;

    [Header("コントローラー列")]
    [SerializeField] private Button padBindButton;
    [SerializeField] private TMP_Text padBindText;

    private GameAction _action;
    public GameAction Action => _action;

    public void Setup(
        GameAction action,
        Action<GameAction> onClickKeyboardRebind,
        Action<GameAction> onClickPadRebind)
    {
        _action = action;
        if (actionNameText) actionNameText.text = KeyConfigManager.GetActionLabel(action);

        if (bindButton)
        {
            bindButton.onClick.RemoveAllListeners();
            bindButton.onClick.AddListener(() => onClickKeyboardRebind?.Invoke(_action));
        }

        if (padBindButton)
        {
            bool isStickMove = KeyConfigManager.IsStickMoveAction(action);
            padBindButton.interactable = !isStickMove;
            padBindButton.onClick.RemoveAllListeners();
            if (!isStickMove)
            {
                padBindButton.onClick.AddListener(() => onClickPadRebind?.Invoke(_action));
            }
        }

        Refresh();
    }

    public void Refresh()
    {
        if (bindKeyText)
            bindKeyText.text = KeyConfigManager.GetBinding(_action).ToDisplayString();

        if (padBindText)
        {
            padBindText.text = KeyConfigManager.IsStickMoveAction(_action)
                ? "左スティック"
                : KeyConfigManager.GetPadBinding(_action).ToDisplayString();
        }
    }

    public void SetWaitingState(bool waitingKeyboard, bool waitingPad)
    {
        if (bindKeyText)
        {
            bindKeyText.text = waitingKeyboard
                ? "キー入力待ち..."
                : KeyConfigManager.GetBinding(_action).ToDisplayString();
        }

        if (padBindText)
        {
            if (KeyConfigManager.IsStickMoveAction(_action))
                padBindText.text = "左スティック";
            else
                padBindText.text = waitingPad
                    ? "ボタン入力待ち..."
                    : KeyConfigManager.GetPadBinding(_action).ToDisplayString();
        }
    }
}