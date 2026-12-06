using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class KeyBindRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text actionNameText;
    [SerializeField] private Button bindButton;
    [SerializeField] private TMP_Text bindKeyText;

    private GameAction _action;

    public void Setup(GameAction action, Action<GameAction> onClickRebind)
    {
        _action = action;
        if (actionNameText) actionNameText.text = KeyConfigManager.GetActionLabel(action);

        if (bindButton)
        {
            bindButton.onClick.RemoveAllListeners();
            bindButton.onClick.AddListener(() => onClickRebind?.Invoke(_action));
        }
        Refresh();
    }

    public void Refresh()
    {
        if (bindKeyText)
            bindKeyText.text = KeyConfigManager.GetBinding(_action).ToDisplayString();
    }
}