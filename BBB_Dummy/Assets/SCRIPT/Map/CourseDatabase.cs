using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class CourseData
{
    public string sceneName;
    public string officialMapName;
    public BiomeType biome;
    public int biomeCourseCount;
}

[CreateAssetMenu(fileName = "CourseDatabase", menuName = "Game/Course Database")]
public class CourseDatabase : ScriptableObject
{
    [Header("バイオームごとの見た目設定")]
    [SerializeField] private List<BiomeVisualEntry> biomeVisuals = new()
    {
        new BiomeVisualEntry { biome = BiomeType.Grassland, displayName = "草原" },
        new BiomeVisualEntry { biome = BiomeType.Coast,     displayName = "海岸" },
        new BiomeVisualEntry { biome = BiomeType.Desert,    displayName = "砂漠" },
        new BiomeVisualEntry { biome = BiomeType.Snowfield, displayName = "雪原" },
        new BiomeVisualEntry { biome = BiomeType.City,      displayName = "都市" }
    };

    [Header("登録コース一覧（Editor同期で自動更新）")]
    [SerializeField] private List<CourseData> courses = new();

    public IReadOnlyList<CourseData> Courses => courses;

    public Sprite GetBiomeSprite(BiomeType biome)
    {
        var entry = biomeVisuals.Find(v => v.biome == biome);
        return entry != null ? entry.icon : null;
    }

    public string GetBiomeDisplayName(BiomeType biome)
    {
        var entry = biomeVisuals.Find(v => v.biome == biome);
        return entry != null && !string.IsNullOrEmpty(entry.displayName)
            ? entry.displayName
            : biome.ToString();
    }

#if UNITY_EDITOR
    public void SetCoursesFromEditor(List<CourseData> newCourses)
    {
        courses = newCourses;
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssets();
    }
#endif
}