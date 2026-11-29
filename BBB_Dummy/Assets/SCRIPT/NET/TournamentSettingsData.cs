using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class TournamentSettingsData
{
    public List<string> enabledSceneNames = new();
    public int holeCount = 1;
    public int selectedBiomeIndex = 0;

    /// <summary>
    /// データの整合性を検証し、不正値・重複・未登録シーンを除外した安全なコピーを返す。
    /// </summary>
    public TournamentSettingsData Sanitize(CourseDatabase database, bool checkBuildSettings = true)
    {
        var sanitized = new TournamentSettingsData
        {
            enabledSceneNames = new List<string>(),
            selectedBiomeIndex = Mathf.Clamp(selectedBiomeIndex, 0, Enum.GetValues(typeof(BiomeType)).Length - 1)
        };

        var validInDatabase = new HashSet<string>();
        var fallbackScenes = new List<string>();

        if (database != null)
        {
            foreach (var course in database.Courses)
            {
                if (course == null || string.IsNullOrWhiteSpace(course.sceneName)) continue;
                if (checkBuildSettings && !Application.CanStreamedLevelBeLoaded(course.sceneName))
                {
                    Debug.LogWarning($"[TournamentSettings] Build Settings未登録のためスキップ: {course.sceneName}");
                    continue;
                }

                if (validInDatabase.Add(course.sceneName))
                {
                    fallbackScenes.Add(course.sceneName);
                }
            }
        }

        // 重複・不正シーン名を排除しつつ反映
        var added = new HashSet<string>();
        if (enabledSceneNames != null)
        {
            foreach (var sceneName in enabledSceneNames)
            {
                if (string.IsNullOrWhiteSpace(sceneName)) continue;
                if (database != null && !validInDatabase.Contains(sceneName)) continue;
                if (checkBuildSettings && !Application.CanStreamedLevelBeLoaded(sceneName)) continue;

                if (added.Add(sceneName))
                {
                    sanitized.enabledSceneNames.Add(sceneName);
                }
            }
        }

        // 有効コースが0件になった場合はDatabaseの全有効コースへフォールバック
        if (sanitized.enabledSceneNames.Count == 0 && fallbackScenes.Count > 0)
        {
            Debug.LogWarning("[TournamentSettings] 有効コースが0件だったため全コース有効に補正しました。");
            sanitized.enabledSceneNames.AddRange(fallbackScenes);
        }

        int maxHoles = Mathf.Max(1, sanitized.enabledSceneNames.Count);
        sanitized.holeCount = Mathf.Clamp(holeCount, 1, maxHoles);

        return sanitized;
    }

    public string ToJson() => JsonUtility.ToJson(this);

    public static TournamentSettingsData FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new TournamentSettingsData();
        return JsonUtility.FromJson<TournamentSettingsData>(json) ?? new TournamentSettingsData();
    }
}