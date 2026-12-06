using UnityEngine;
using UnityEngine.UI;

public class OptionTabController : MonoBehaviour
{
    [Header("左タブのボタン")]
    [SerializeField] private Button graphicTabButton;
    [SerializeField] private Button volumeTabButton;
    [SerializeField] private Button keyConTabButton;

    [Header("右側の各パネル")]
    [SerializeField] private GameObject graphicPanel;
    [SerializeField] private GameObject volumePanel;
    [SerializeField] private GameObject keyConPanel;

    [Header("選択状態のボタン色")]
    [SerializeField] private Color selectedColor = new Color(0.24f, 0.33f, 0.48f, 1f);
    [SerializeField] private Color normalColor = new Color(0.11f, 0.16f, 0.25f, 1f);

    private void Awake()
    {
        if (graphicTabButton) graphicTabButton.onClick.AddListener(() => SelectTab(0));
        if (volumeTabButton)  volumeTabButton.onClick.AddListener(() => SelectTab(1));
        if (keyConTabButton)  keyConTabButton.onClick.AddListener(() => SelectTab(2));
    }

    private void OnEnable()
    {
        // オプションを開いた時の初期タブ（0:グラフィック, 1:サウンド, 2:キーコンフィグ）
        SelectTab(0);
    }

    public void SelectTab(int index)
    {
        // キー入力待ち中にタブを切り替えた場合は入力待ちを解除
        if (KeyConfigManager.IsRebinding)
        {
            KeyConfigManager.CancelRebindRequest();
        }

        if (graphicPanel) graphicPanel.SetActive(index == 0);
        if (volumePanel)  volumePanel.SetActive(index == 1);
        if (keyConPanel)  keyConPanel.SetActive(index == 2);

        SetTabColor(graphicTabButton, index == 0);
        SetTabColor(volumeTabButton,  index == 1);
        SetTabColor(keyConTabButton,  index == 2);
    }

    private void SetTabColor(Button btn, bool isSelected)
    {
        if (btn != null && btn.targetGraphic != null)
        {
            btn.targetGraphic.color = isSelected ? selectedColor : normalColor;
        }
    }
}