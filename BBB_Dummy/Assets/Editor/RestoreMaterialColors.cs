using UnityEditor;
using UnityEngine;

public class RestoreMaterialColors
{
    [MenuItem("Tools/Restore URP BaseColor")]
    static void RestoreColors()
    {
        Object[] selected = Selection.GetFiltered(typeof(Material), SelectionMode.DeepAssets);
        if (selected.Length == 0)
        {
            EditorUtility.DisplayDialog("対象なし", "Projectウィンドウでマテリアル、またはアセットのフォルダを選択してから実行してください。", "OK");
            return;
        }

        int count = 0;
        foreach (Object obj in selected)
        {
            Material mat = obj as Material;
            if (mat == null || !mat.HasProperty("_BaseColor")) continue;

            SerializedObject so = new SerializedObject(mat);
            SerializedProperty colors = so.FindProperty("m_SavedProperties.m_Colors");
            if (colors == null) continue;

            for (int i = 0; i < colors.arraySize; i++)
            {
                SerializedProperty elem = colors.GetArrayElementAtIndex(i);
                string propName = elem.FindPropertyRelative("first").stringValue;
                if (propName == "_Color")
                {
                    Color savedColor = elem.FindPropertyRelative("second").colorValue;
                    Undo.RecordObject(mat, "Restore BaseColor");
                    mat.SetColor("_BaseColor", savedColor);
                    EditorUtility.SetDirty(mat);
                    count++;
                    break;
                }
            }
        }

        AssetDatabase.SaveAssets();
        EditorUtility.DisplayDialog("完了", $"{count} 個のマテリアルの元の色を復元しました。", "OK");
    }
}