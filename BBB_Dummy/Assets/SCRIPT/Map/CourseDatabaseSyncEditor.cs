#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(CourseDatabase))]
public class CourseDatabaseSyncEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(12);
        if (GUILayout.Button("Build Settingsのシーンからコース情報を同期", GUILayout.Height(32)))
        {
            SyncFromBuildSettings((CourseDatabase)target);
        }
    }

    private static void SyncFromBuildSettings(CourseDatabase database)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        string originalScenePath = EditorSceneManager.GetActiveScene().path;
        var collected = new List<CourseData>();

        foreach (var buildScene in EditorBuildSettings.scenes)
        {
            if (!buildScene.enabled) continue;

            var scene = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Single);
            var info = Object.FindFirstObjectByType<MapCourseInfo>(FindObjectsInactive.Include);
            if (info == null) continue;

            collected.Add(new CourseData
            {
                sceneName = Path.GetFileNameWithoutExtension(buildScene.path),
                officialMapName = info.OfficialMapName,
                biome = info.Biome,
                biomeCourseCount = info.BiomeCourseCount
            });
        }

        database.SetCoursesFromEditor(collected);

        if (!string.IsNullOrEmpty(originalScenePath))
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);

        Debug.Log($"[CourseDatabase] {collected.Count} 件のマップ情報を同期しました。");
    }
}
#endif