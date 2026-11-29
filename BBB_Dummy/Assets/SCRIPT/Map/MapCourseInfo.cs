using UnityEngine;

/// <summary>
/// 各マップシーンに1つ配置し、そのマップの正式情報を定義する。
/// </summary>
public class MapCourseInfo : MonoBehaviour
{
    [Header("マップ基本情報")]
    [Tooltip("コース一覧やイントロ演出などで共通使用する正式マップ名")]
    [SerializeField] private string officialMapName = "CITY RUSH";

    [SerializeField] private BiomeType biome = BiomeType.Grassland;

    [Tooltip("このバイオーム内でのコース数（またはコース番号）")]
    [Min(1)]
    [SerializeField] private int biomeCourseCount = 1;

    public string OfficialMapName => officialMapName;
    public BiomeType Biome => biome;
    public int BiomeCourseCount => biomeCourseCount;
}