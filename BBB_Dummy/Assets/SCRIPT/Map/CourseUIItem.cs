using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CourseUIItem : MonoBehaviour
{
    [Header("Prefab内UI参照")]
    [SerializeField] private Button button;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image biomeIconImage;
    [SerializeField] private TMP_Text biomeCountText;
    [SerializeField] private TMP_Text mapNameText;

    private static readonly Color EnabledColor = new(0.28f, 0.62f, 0.38f);
    private static readonly Color ExcludedColor = new(0.56f, 0.57f, 0.58f);

    public CourseData Data { get; private set; }

    public void SetInteractable(bool interactable)
    {
        if (button != null)
            button.interactable = interactable;
    }

    public void Setup(CourseData data, Sprite biomeSprite, Action<CourseUIItem> onClicked)
    {
        Data = data;

        if (biomeIconImage != null)
        {
            biomeIconImage.sprite = biomeSprite;
            biomeIconImage.enabled = biomeSprite != null;
        }

        if (biomeCountText != null)
            biomeCountText.text = data.biomeCourseCount.ToString();

        if (mapNameText != null)
            mapNameText.text = data.officialMapName;

        if (button != null)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => onClicked?.Invoke(this));
        }

        SetEnabledState(true);
    }

    public void SetEnabledState(bool isEnabled)
    {
        if (backgroundImage != null)
            backgroundImage.color = isEnabled ? EnabledColor : ExcludedColor;
    }
}