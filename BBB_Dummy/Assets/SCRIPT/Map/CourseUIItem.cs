using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CourseUIItem : MonoBehaviour
{
    [Serializable]
    public struct BiomeColorSet
    {
        public string biomeName;
        public Color backgroundColor;
        public Color iconColor;
    }

    [Header("Prefab内UI参照")]
    [SerializeField] private Button button;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image biomeIconImage;
    [SerializeField] private TMP_Text biomeCountText;
    [SerializeField] private TMP_Text mapNameText;

    [Header("バイオーム別カラー設定 (0:草原, 1:海岸, 2:砂漠, 3:雪原, 4:都市)")]
    [SerializeField] private BiomeColorSet[] biomeColors = new BiomeColorSet[]
    {
        new BiomeColorSet
        {
            biomeName = "草原",
            backgroundColor = new Color(0.36f, 0.72f, 0.42f, 1f),
            iconColor = new Color(0.18f, 0.48f, 0.24f, 1f)
        },
        new BiomeColorSet
        {
            biomeName = "海岸",
            backgroundColor = new Color(0.32f, 0.68f, 0.88f, 1f),
            iconColor = new Color(0.14f, 0.42f, 0.66f, 1f)
        },
        new BiomeColorSet
        {
            biomeName = "砂漠",
            backgroundColor = new Color(0.88f, 0.72f, 0.36f, 1f),
            iconColor = new Color(0.64f, 0.46f, 0.16f, 1f)
        },
        new BiomeColorSet
        {
            biomeName = "雪原",
            backgroundColor = new Color(0.76f, 0.88f, 0.96f, 1f),
            iconColor = new Color(0.38f, 0.62f, 0.80f, 1f)
        },
        new BiomeColorSet
        {
            biomeName = "都市",
            backgroundColor = new Color(0.56f, 0.60f, 0.66f, 1f),
            iconColor = new Color(0.28f, 0.32f, 0.38f, 1f)
        }
    };

    private static readonly string[] BiomeNames = { "草原", "海岸", "砂漠", "雪原", "都市" };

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

        ApplyBiomeColors();
    }

    /// <summary>
    /// 有効/無効リスト移動時に呼ばれるが、色はバイオーム基準で固定するため変更しない。
    /// </summary>
    public void SetEnabledState(bool isEnabled)
    {
        // 有効・無効による色変更は行わない
    }

    private void ApplyBiomeColors()
    {
        if (Data == null || biomeColors == null || biomeColors.Length == 0) return;

        int index = ResolveBiomeIndex(Data.biome);
        if (index < 0 || index >= biomeColors.Length) return;

        BiomeColorSet colorSet = biomeColors[index];

        if (backgroundImage != null)
            backgroundImage.color = colorSet.backgroundColor;

        if (biomeIconImage != null)
            biomeIconImage.color = colorSet.iconColor;
    }

    private static int ResolveBiomeIndex(object biomeObj)
    {
        if (biomeObj == null) return 0;

        if (biomeObj is Enum enumVal)
        {
            string name = enumVal.ToString();
            for (int i = 0; i < BiomeNames.Length; i++)
            {
                if (BiomeNames[i] == name) return i;
            }
            return Mathf.Clamp(Convert.ToInt32(enumVal), 0, BiomeNames.Length - 1);
        }

        if (biomeObj is int intVal)
        {
            return Mathf.Clamp(intVal, 0, BiomeNames.Length - 1);
        }

        if (biomeObj is string strVal)
        {
            string trimmed = strVal.Trim();
            for (int i = 0; i < BiomeNames.Length; i++)
            {
                if (BiomeNames[i] == trimmed) return i;
            }
            if (int.TryParse(trimmed, out int parsed))
            {
                return Mathf.Clamp(parsed, 0, BiomeNames.Length - 1);
            }
        }

        return 0;
    }
}