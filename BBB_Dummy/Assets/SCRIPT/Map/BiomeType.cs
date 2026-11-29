using System;
using UnityEngine;

public enum BiomeType
{
    Grassland = 0, // 草原
    Coast     = 1, // 海岸
    Desert    = 2, // 砂漠
    Snowfield = 3, // 雪原
    City      = 4  // 都市
}

[Serializable]
public class BiomeVisualEntry
{
    public BiomeType biome;
    public string displayName;
    public Sprite icon;
}