#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.IO;
using System.Text;

public class AutoMapGenerator : EditorWindow
{
    private const string PREF_KEY = "AutoMapGenerator_SavedSettings_v1";

    private enum CourseMode
    {
        HybridRace = 0,
        SingleRace = 1,
        TwinRace = 2,
        CityGrid = 3
    }

    [System.Serializable]
    private class SavedSettings
    {
        public int settingsVersion = 4;

        public string targetMapObjectName = "map3";
        public string saveFolderPath = "Assets/MyGame/Scene";
        public string scenePrefix = "3_Map_";
        public int startNumber = 4;
        public int generateCount = 10;
        public bool addToBuildSettings = true;

        public int courseMode = (int)CourseMode.HybridRace;
        public int splitSectionCount = 1;
        public float splitLengthRatio = 0.45f;
        public float courseCurviness = 0.65f;

        public int gridSize = 16;
        public bool autoFitCellSizeToRoad = true;
        public float cellSize = 10f;
        public int minBlockSpacing = 3;
        public int maxBlockSpacing = 4;
        public float roadCoverage = 0.85f;
        public float roadLoopRate = 0.55f;

        public float buildingDensity = 0.85f;
        public float propDensity = 0.55f;
        public float roadsideMargin = 0.8f;
        public float buildingGap = 0.6f;

        public bool autoAlignRoadAxis = true;
        public bool autoAlignCornerAxis = true;
        public int straightRotOffset = 0;
        public int cornerRotOffset = 0;
        public int tJunctionRotOffset = 0;
        public int crossRotOffset = 0;
        public int buildingRotOffset = 0;

        public Color autoIntersectionColor = new Color(0.24f, 0.25f, 0.28f, 1f);
        public string customIntersectionMatGuid = "";

        public int baseSeed = 1000;

        public string roadPrefabGuid = "";
        public string roadCornerPrefabGuid = "";
        public string roadTJunctionPrefabGuid = "";
        public string roadCrossPrefabGuid = "";
        public string groundPrefabGuid = "";
        public string startMarkerPrefabGuid = "";
        public string goalMarkerPrefabGuid = "";
        public List<string> buildingPrefabGuids = new List<string>();
        public List<string> propPrefabGuids = new List<string>();
    }

    private struct PrefabFootprint
    {
        public Vector3 size;
        public Vector3 centerOffset;
        public float minY;
        public float maxY;
        public float asphaltTopY;
        public bool cornerYawDetected;
        public int detectedCornerBaseYaw;
    }

    private struct SplitSectionStats
    {
        public int leftLength;
        public int rightLength;
    }

    private struct CourseGenerationResult
    {
        public bool[,] isRoad;
        public Vector2Int startCell;
        public Vector2Int goalCell;
        public int singleLength;
        public List<SplitSectionStats> splitSections;
    }

    private string targetMapObjectName = "map3";
    private string saveFolderPath = "Assets/MyGame/Scene";
    private string scenePrefix = "3_Map_";
    private int startNumber = 4;
    private int generateCount = 10;
    private bool addToBuildSettings = true;

    private CourseMode courseMode = CourseMode.HybridRace;
    private int splitSectionCount = 1;
    private float splitLengthRatio = 0.45f;
    private float courseCurviness = 0.65f;

    private int gridSize = 16;
    private bool autoFitCellSizeToRoad = true;
    private float cellSize = 10f;
    private int minBlockSpacing = 3;
    private int maxBlockSpacing = 4;
    private float roadCoverage = 0.85f;
    private float roadLoopRate = 0.55f;

    private float buildingDensity = 0.85f;
    private float propDensity = 0.55f;
    private float roadsideMargin = 0.8f;
    private float buildingGap = 0.6f;

    private bool autoAlignRoadAxis = true;
    private bool autoAlignCornerAxis = true;
    private int straightRotOffset = 0;
    private int cornerRotOffset = 0;
    private int tJunctionRotOffset = 0;
    private int crossRotOffset = 0;
    private int buildingRotOffset = 0;

    private Color autoIntersectionColor = new Color(0.24f, 0.25f, 0.28f, 1f);
    private Material customIntersectionMaterial;

    private int baseSeed = 1000;

    private GameObject roadPrefab;
    private GameObject roadCornerPrefab;
    private GameObject roadTJunctionPrefab;
    private GameObject roadCrossPrefab;
    private GameObject groundPrefab;
    private GameObject startMarkerPrefab;
    private GameObject goalMarkerPrefab;
    private List<GameObject> buildingPrefabs = new List<GameObject>();
    private List<GameObject> propPrefabs = new List<GameObject>();

    private Vector2 scrollPos;
    private readonly string[] rotLabels = { "0°", "90°", "180°", "270°" };
    private readonly int[] rotValues = { 0, 90, 180, 270 };
    private readonly string[] courseModeLabels =
    {
        "一本道＋2本道 混在レース（おすすめ）",
        "一本道のみのレース",
        "全面2本道のレース",
        "街グリッド（従来モード）"
    };

    [MenuItem("Tools/Auto Map Generator")]
    public static void ShowWindow()
    {
        GetWindow<AutoMapGenerator>("Auto Map Generator");
    }

    private void OnEnable()
    {
        LoadSettings();
    }

    private void OnDisable()
    {
        SaveSettings();
    }

    private void SaveSettings()
    {
        SavedSettings data = new SavedSettings
        {
            settingsVersion = 4,
            targetMapObjectName = targetMapObjectName,
            saveFolderPath = saveFolderPath,
            scenePrefix = scenePrefix,
            startNumber = startNumber,
            generateCount = generateCount,
            addToBuildSettings = addToBuildSettings,
            courseMode = (int)courseMode,
            splitSectionCount = splitSectionCount,
            splitLengthRatio = splitLengthRatio,
            courseCurviness = courseCurviness,
            gridSize = gridSize,
            autoFitCellSizeToRoad = autoFitCellSizeToRoad,
            cellSize = cellSize,
            minBlockSpacing = minBlockSpacing,
            maxBlockSpacing = maxBlockSpacing,
            roadCoverage = roadCoverage,
            roadLoopRate = roadLoopRate,
            buildingDensity = buildingDensity,
            propDensity = propDensity,
            roadsideMargin = roadsideMargin,
            buildingGap = buildingGap,
            autoAlignRoadAxis = autoAlignRoadAxis,
            autoAlignCornerAxis = autoAlignCornerAxis,
            straightRotOffset = straightRotOffset,
            cornerRotOffset = cornerRotOffset,
            tJunctionRotOffset = tJunctionRotOffset,
            crossRotOffset = crossRotOffset,
            buildingRotOffset = buildingRotOffset,
            autoIntersectionColor = autoIntersectionColor,
            customIntersectionMatGuid = AssetToGuid(customIntersectionMaterial),
            baseSeed = baseSeed,
            roadPrefabGuid = AssetToGuid(roadPrefab),
            roadCornerPrefabGuid = AssetToGuid(roadCornerPrefab),
            roadTJunctionPrefabGuid = AssetToGuid(roadTJunctionPrefab),
            roadCrossPrefabGuid = AssetToGuid(roadCrossPrefab),
            groundPrefabGuid = AssetToGuid(groundPrefab),
            startMarkerPrefabGuid = AssetToGuid(startMarkerPrefab),
            goalMarkerPrefabGuid = AssetToGuid(goalMarkerPrefab)
        };

        foreach (var obj in buildingPrefabs) data.buildingPrefabGuids.Add(AssetToGuid(obj));
        foreach (var obj in propPrefabs) data.propPrefabGuids.Add(AssetToGuid(obj));

        EditorPrefs.SetString(PREF_KEY, JsonUtility.ToJson(data));
    }

    private void LoadSettings()
    {
        if (!EditorPrefs.HasKey(PREF_KEY)) return;
        string json = EditorPrefs.GetString(PREF_KEY, "");
        if (string.IsNullOrEmpty(json)) return;

        SavedSettings data = JsonUtility.FromJson<SavedSettings>(json);
        if (data == null) return;

        targetMapObjectName = data.targetMapObjectName;
        saveFolderPath = data.saveFolderPath;
        scenePrefix = data.scenePrefix;
        startNumber = data.startNumber;
        generateCount = data.generateCount;
        addToBuildSettings = data.addToBuildSettings;
        gridSize = Mathf.Clamp(data.gridSize, 8, 40);
        autoFitCellSizeToRoad = data.settingsVersion < 2 ? true : data.autoFitCellSizeToRoad;
        cellSize = data.cellSize > 0.5f ? data.cellSize : 10f;
        minBlockSpacing = Mathf.Clamp(data.minBlockSpacing, 3, 6);
        maxBlockSpacing = Mathf.Clamp(data.maxBlockSpacing, minBlockSpacing, 8);
        roadCoverage = Mathf.Clamp01(data.roadCoverage);
        roadLoopRate = Mathf.Clamp01(data.roadLoopRate);
        buildingDensity = Mathf.Clamp01(data.buildingDensity);
        propDensity = Mathf.Clamp01(data.propDensity);
        roadsideMargin = Mathf.Max(0f, data.roadsideMargin);
        buildingGap = Mathf.Max(0f, data.buildingGap);
        autoAlignRoadAxis = data.autoAlignRoadAxis;
        straightRotOffset = data.straightRotOffset;
        cornerRotOffset = data.cornerRotOffset;
        tJunctionRotOffset = data.tJunctionRotOffset;
        crossRotOffset = data.crossRotOffset;
        buildingRotOffset = data.buildingRotOffset;

        if (data.settingsVersion >= 2)
        {
            autoIntersectionColor = data.autoIntersectionColor;
            customIntersectionMaterial = GuidToAsset<Material>(data.customIntersectionMatGuid);
        }

        if (data.settingsVersion >= 3)
        {
            courseMode = (CourseMode)Mathf.Clamp(data.courseMode, 0, 3);
            courseCurviness = Mathf.Clamp01(data.courseCurviness);
            autoAlignCornerAxis = data.autoAlignCornerAxis;
            startMarkerPrefab = GuidToAsset<GameObject>(data.startMarkerPrefabGuid);
            goalMarkerPrefab = GuidToAsset<GameObject>(data.goalMarkerPrefabGuid);
        }

        if (data.settingsVersion >= 4)
        {
            splitSectionCount = Mathf.Clamp(data.splitSectionCount, 1, 3);
            splitLengthRatio = Mathf.Clamp(data.splitLengthRatio, 0.2f, 0.7f);
        }
        else
        {
            courseMode = CourseMode.HybridRace;
            splitSectionCount = 1;
            splitLengthRatio = 0.45f;
        }

        baseSeed = data.baseSeed;

        roadPrefab = GuidToAsset<GameObject>(data.roadPrefabGuid);
        roadCornerPrefab = GuidToAsset<GameObject>(data.roadCornerPrefabGuid);
        roadTJunctionPrefab = GuidToAsset<GameObject>(data.roadTJunctionPrefabGuid);
        roadCrossPrefab = GuidToAsset<GameObject>(data.roadCrossPrefabGuid);
        groundPrefab = GuidToAsset<GameObject>(data.groundPrefabGuid);

        buildingPrefabs.Clear();
        if (data.buildingPrefabGuids != null)
        {
            foreach (var guid in data.buildingPrefabGuids) buildingPrefabs.Add(GuidToAsset<GameObject>(guid));
        }

        propPrefabs.Clear();
        if (data.propPrefabGuids != null)
        {
            foreach (var guid in data.propPrefabGuids) propPrefabs.Add(GuidToAsset<GameObject>(guid));
        }
    }

    private string AssetToGuid(UnityEngine.Object obj)
    {
        if (obj == null) return "";
        string path = AssetDatabase.GetAssetPath(obj);
        return string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path);
    }

    private T GuidToAsset<T>(string guid) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(guid)) return null;
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
    }

    private void OnGUI()
    {
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        EditorGUI.BeginChangeCheck();

        GUILayout.Label("1. 道路パーツ（設定は自動保存されます）", EditorStyles.boldLabel);
        targetMapObjectName = EditorGUILayout.TextField("抽出元のオブジェクト名", targetMapObjectName);
        if (GUILayout.Button("map3 からパーツを自動抽出する（※リスト上書き）", GUILayout.Height(22)))
        {
            ExtractFromScene();
            SaveSettings();
        }

        GUILayout.Space(4);
        roadPrefab = (GameObject)EditorGUILayout.ObjectField("直線道路 Prefab (必須)", roadPrefab, typeof(GameObject), false);

        if (roadPrefab != null && GUILayout.Button("直線道路と同じフォルダからカーブ・T字・十字Prefabを自動検索", GUILayout.Height(22)))
        {
            AutoFindRoadVariants();
            SaveSettings();
        }

        roadCornerPrefab = (GameObject)EditorGUILayout.ObjectField("カーブ(L字)道路 Prefab (RoadCurve)", roadCornerPrefab, typeof(GameObject), false);
        roadTJunctionPrefab = (GameObject)EditorGUILayout.ObjectField("T字路 Prefab (2本道分岐/合流用・任意)", roadTJunctionPrefab, typeof(GameObject), false);
        roadCrossPrefab = (GameObject)EditorGUILayout.ObjectField("十字路 Prefab (任意)", roadCrossPrefab, typeof(GameObject), false);
        groundPrefab = (GameObject)EditorGUILayout.ObjectField("空き地の床 Prefab (任意)", groundPrefab, typeof(GameObject), false);
        startMarkerPrefab = (GameObject)EditorGUILayout.ObjectField("スタート地点 Prefab (任意)", startMarkerPrefab, typeof(GameObject), false);
        goalMarkerPrefab = (GameObject)EditorGUILayout.ObjectField("ゴール地点 Prefab (任意)", goalMarkerPrefab, typeof(GameObject), false);

        if (roadCornerPrefab == null || roadTJunctionPrefab == null || roadCrossPrefab == null)
        {
            EditorGUILayout.HelpBox("未設定のカーブ/T字/十字箇所は、道路幅に合わせたシームレスなアスファルト交差点を自動生成して繋ぎます。", MessageType.Info);
            autoIntersectionColor = EditorGUILayout.ColorField("自動交差点アスファルト色", autoIntersectionColor);
            customIntersectionMaterial = (Material)EditorGUILayout.ObjectField("交差点用マテリアル (任意)", customIntersectionMaterial, typeof(Material), false);
        }

        GUILayout.Space(8);
        GUILayout.Label("2. 建物・小道具パーツ", EditorStyles.boldLabel);
        DrawPrefabList("建物のPrefabリスト", buildingPrefabs);
        DrawPrefabList("小道具のPrefabリスト", propPrefabs);

        GUILayout.Space(10);
        GUILayout.Label("3. レースコース・レイアウト設定", EditorStyles.boldLabel);
        courseMode = (CourseMode)EditorGUILayout.Popup("コースの種類", (int)courseMode, courseModeLabels);
        gridSize = EditorGUILayout.IntSlider("マップの広さ (マス数)", gridSize, 8, 40);

        if (courseMode == CourseMode.HybridRace)
        {
            splitSectionCount = EditorGUILayout.IntSlider("2本道に分岐する箇所の数", splitSectionCount, 1, 3);
            splitLengthRatio = EditorGUILayout.Slider("2本道区間の長さ割合", splitLengthRatio, 0.2f, 0.7f);
            int maxPossibleSplits = Mathf.Max(1, ((gridSize - 3) - 2) / 4);
            if (splitSectionCount > maxPossibleSplits)
            {
                EditorGUILayout.HelpBox($"現在のマップ広さ({gridSize}マス)では最大{maxPossibleSplits}箇所まで自動調整されます。2箇所以上入れたい場合はマップ広さを14マス以上にしてください。", MessageType.None);
            }
        }

        if (courseMode != CourseMode.CityGrid)
        {
            courseCurviness = EditorGUILayout.Slider("カーブの多さ・うねり具合", courseCurviness, 0.1f, 1f);
        }
        else
        {
            minBlockSpacing = EditorGUILayout.IntSlider("平行する道の最小間隔 (マス)", minBlockSpacing, 3, 6);
            maxBlockSpacing = EditorGUILayout.IntSlider("平行する道の最大間隔 (マス)", Mathf.Max(minBlockSpacing, maxBlockSpacing), minBlockSpacing, 8);
            roadCoverage = EditorGUILayout.Slider("街全体の道路の広がり", roadCoverage, 0.3f, 1f);
            roadLoopRate = EditorGUILayout.Slider("十字路・周回ルートの多さ", roadLoopRate, 0f, 1f);
        }

        GUILayout.Space(4);
        autoFitCellSizeToRoad = EditorGUILayout.Toggle("道路・カーブの実寸に自動フィット (隙間ゼロ)", autoFitCellSizeToRoad);
        using (new EditorGUI.DisabledScope(autoFitCellSizeToRoad))
        {
            cellSize = EditorGUILayout.FloatField("1マスのサイズ (手動設定)", cellSize);
        }

        GUILayout.Space(5);
        buildingDensity = EditorGUILayout.Slider("コース沿いの建物密度", buildingDensity, 0f, 1f);
        propDensity = EditorGUILayout.Slider("コース沿いの小道具密度", propDensity, 0f, 1f);
        roadsideMargin = EditorGUILayout.Slider("道路端から建物までの余白 (m)", roadsideMargin, 0f, 6f);
        buildingGap = EditorGUILayout.Slider("建物同士の最小間隔 (m)", buildingGap, 0f, 4f);

        GUILayout.Space(5);
        GUILayout.Label("向きの微調整（パーツの向きがズレている場合のみ変更）", EditorStyles.miniBoldLabel);
        autoAlignRoadAxis = EditorGUILayout.Toggle("直線道路の向きを自動補正", autoAlignRoadAxis);
        straightRotOffset = EditorGUILayout.IntPopup("直線道路 回転補正", straightRotOffset, rotLabels, rotValues);
        if (roadCornerPrefab != null)
        {
            autoAlignCornerAxis = EditorGUILayout.Toggle("カーブ道路の向きを自動補正", autoAlignCornerAxis);
            cornerRotOffset = EditorGUILayout.IntPopup("カーブ(L字) 回転補正", cornerRotOffset, rotLabels, rotValues);
        }
        if (roadTJunctionPrefab != null) tJunctionRotOffset = EditorGUILayout.IntPopup("T字路 回転補正", tJunctionRotOffset, rotLabels, rotValues);
        if (roadCrossPrefab != null) crossRotOffset = EditorGUILayout.IntPopup("十字路 回転補正", crossRotOffset, rotLabels, rotValues);
        buildingRotOffset = EditorGUILayout.IntPopup("建物の正面 回転補正", buildingRotOffset, rotLabels, rotValues);

        GUILayout.Space(5);
        EditorGUILayout.BeginHorizontal();
        baseSeed = EditorGUILayout.IntField("シード値", baseSeed);
        if (GUILayout.Button("ランダム", GUILayout.Width(70)))
        {
            baseSeed = Random.Range(1, 99999);
            SaveSettings();
        }
        EditorGUILayout.EndHorizontal();

        GUILayout.Space(8);
        if (GUILayout.Button("現在のシーンに1つだけテスト生成する", GUILayout.Height(32)))
        {
            SaveSettings();
            TestGenerateInCurrentScene();
        }

        GUILayout.Space(15);
        GUILayout.Label("4. シーン一括生成設定", EditorStyles.boldLabel);
        saveFolderPath = EditorGUILayout.TextField("保存先フォルダ", saveFolderPath);
        scenePrefix = EditorGUILayout.TextField("シーン名の頭文字", scenePrefix);
        startNumber = EditorGUILayout.IntField("開始番号", startNumber);
        generateCount = EditorGUILayout.IntSlider("作成するシーン数", generateCount, 1, 30);
        addToBuildSettings = EditorGUILayout.Toggle("Build Settingsに自動追加", addToBuildSettings);

        GUILayout.Space(5);
        string previewText = $"{scenePrefix}{startNumber} ～ {scenePrefix}{startNumber + generateCount - 1} を一括生成する";
        if (GUILayout.Button(previewText, GUILayout.Height(40)))
        {
            SaveSettings();
            GenerateBatchScenes();
        }

        if (EditorGUI.EndChangeCheck())
        {
            SaveSettings();
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawPrefabList(string label, List<GameObject> list)
    {
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label($"{label} ({list.Count}個)", EditorStyles.miniBoldLabel);
        if (GUILayout.Button("+", GUILayout.Width(25))) { list.Add(null); SaveSettings(); }
        if (GUILayout.Button("全クリア", GUILayout.Width(60))) { list.Clear(); SaveSettings(); }
        EditorGUILayout.EndHorizontal();

        for (int i = 0; i < list.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();
            list[i] = (GameObject)EditorGUILayout.ObjectField(list[i], typeof(GameObject), false);
            if (GUILayout.Button("×", GUILayout.Width(22)))
            {
                list.RemoveAt(i);
                SaveSettings();
                i--;
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();
    }

    private void AutoFindRoadVariants()
    {
        if (roadPrefab == null) return;
        string roadPath = AssetDatabase.GetAssetPath(roadPrefab);
        if (string.IsNullOrEmpty(roadPath)) return;

        string folder = Path.GetDirectoryName(roadPath).Replace("\\", "/");
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });

        int found = 0;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject candidate = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (candidate == null || candidate == roadPrefab) continue;

            string n = candidate.name.ToLower();
            if (!n.Contains("road") && !n.Contains("street")) continue;

            if (roadCrossPrefab == null && (n.Contains("cross") || n.Contains("4way") || n.Contains("inter") || n.Contains("x_")))
            {
                roadCrossPrefab = candidate;
                found++;
            }
            else if (roadTJunctionPrefab == null && (n.Contains("t_") || n.Contains("t-") || n.Contains("3way") || n.Contains("tjunc") || n.Contains("tee")))
            {
                roadTJunctionPrefab = candidate;
                found++;
            }
            else if (roadCornerPrefab == null && (n.Contains("corner") || n.Contains("turn") || n.Contains("curve") || n.Contains("bend")))
            {
                roadCornerPrefab = candidate;
                found++;
            }
        }

        if (found > 0)
            EditorUtility.DisplayDialog("検索完了", $"{found}種類のカーブ・交差点Prefabを自動設定しました。", "OK");
        else
            EditorUtility.DisplayDialog("検索結果", "同フォルダ内にカーブ・交差点Prefabは見つかりませんでした。\n未設定の箇所はシームレスな交差点が自動生成されます。", "OK");
    }

    private void ExtractFromScene()
    {
        GameObject templateMap = GameObject.Find(targetMapObjectName);
        if (templateMap == null)
        {
            EditorUtility.DisplayDialog("エラー", $"シーン内に「{targetMapObjectName}」が見つかりません。", "OK");
            return;
        }

        roadPrefab = null;
        roadCornerPrefab = null;
        roadTJunctionPrefab = null;
        roadCrossPrefab = null;
        groundPrefab = null;
        buildingPrefabs.Clear();
        propPrefabs.Clear();

        ExtractRecursive(templateMap.transform);

        if (roadPrefab != null)
        {
            AutoFindRoadVariantsSilent();
        }

        Debug.Log($"抽出完了: 直線={(roadPrefab != null ? roadPrefab.name : "なし")}, カーブ={(roadCornerPrefab != null ? roadCornerPrefab.name : "なし")}, 建物={buildingPrefabs.Count}種, 小道具={propPrefabs.Count}種");
    }

    private void AutoFindRoadVariantsSilent()
    {
        if (roadPrefab == null) return;
        string roadPath = AssetDatabase.GetAssetPath(roadPrefab);
        if (string.IsNullOrEmpty(roadPath)) return;

        string folder = Path.GetDirectoryName(roadPath).Replace("\\", "/");
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject candidate = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (candidate == null || candidate == roadPrefab) continue;

            string n = candidate.name.ToLower();
            if (!n.Contains("road") && !n.Contains("street")) continue;

            if (roadCrossPrefab == null && (n.Contains("cross") || n.Contains("4way") || n.Contains("inter"))) roadCrossPrefab = candidate;
            else if (roadTJunctionPrefab == null && (n.Contains("t_") || n.Contains("3way") || n.Contains("tjunc"))) roadTJunctionPrefab = candidate;
            else if (roadCornerPrefab == null && (n.Contains("corner") || n.Contains("turn") || n.Contains("curve") || n.Contains("bend"))) roadCornerPrefab = candidate;
        }
    }

    private void ExtractRecursive(Transform parent)
    {
        foreach (Transform child in parent)
        {
            if (PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject))
            {
                GameObject asset = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject);
                if (asset != null)
                {
                    string n = asset.name.ToLower();
                    if (n.Contains("road") || n.Contains("street"))
                    {
                        if ((n.Contains("cross") || n.Contains("4way") || n.Contains("inter")) && roadCrossPrefab == null)
                            roadCrossPrefab = asset;
                        else if ((n.Contains("t_") || n.Contains("3way") || n.Contains("tjunc")) && roadTJunctionPrefab == null)
                            roadTJunctionPrefab = asset;
                        else if ((n.Contains("corner") || n.Contains("turn") || n.Contains("curve") || n.Contains("bend")) && roadCornerPrefab == null)
                            roadCornerPrefab = asset;
                        else if (roadPrefab == null)
                            roadPrefab = asset;
                    }
                    else if ((n.Contains("floor") || n.Contains("ground")) && groundPrefab == null)
                    {
                        groundPrefab = asset;
                    }
                    else if (n.Contains("hangar") || n.Contains("building") || n.Contains("house") || n.Contains("warehouse") || n.Contains("container"))
                    {
                        if (!buildingPrefabs.Contains(asset)) buildingPrefabs.Add(asset);
                    }
                    else
                    {
                        if (!propPrefabs.Contains(asset)) propPrefabs.Add(asset);
                    }
                }
            }
            else
            {
                ExtractRecursive(child);
            }
        }
    }

    private void TestGenerateInCurrentScene()
    {
        if (roadPrefab == null)
        {
            EditorUtility.DisplayDialog("エラー", "「直線道路 Prefab」を設定してください。", "OK");
            return;
        }

        GameObject existingTest = GameObject.Find("Test_Generated_Map");
        if (existingTest != null) DestroyImmediate(existingTest);

        GameObject templateMap = GameObject.Find(targetMapObjectName);
        int layer = templateMap != null ? templateMap.layer : 0;

        GameObject map = GenerateStageMap("Test_Generated_Map", baseSeed, layer);
        Undo.RegisterCreatedObjectUndo(map, "Test Generate Map");
        Selection.activeGameObject = map;
    }

    private void GenerateBatchScenes()
    {
        if (roadPrefab == null)
        {
            EditorUtility.DisplayDialog("エラー", "「直線道路 Prefab」を設定してください。", "OK");
            return;
        }

        var currentScene = EditorSceneManager.GetActiveScene();
        string originalScenePath = currentScene.path;

        if (string.IsNullOrEmpty(originalScenePath))
        {
            EditorUtility.DisplayDialog("エラー", "現在のシーンが保存されていません。元になるシーンを開いてから実行してください。", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!Directory.Exists(saveFolderPath)) Directory.CreateDirectory(saveFolderPath);

        GameObject templateMap = GameObject.Find(targetMapObjectName);
        int targetLayer = templateMap != null ? templateMap.layer : 0;

        List<string> createdScenePaths = new List<string>();

        try
        {
            for (int i = 0; i < generateCount; i++)
            {
                int mapNum = startNumber + i;
                string newSceneName = $"{scenePrefix}{mapNum}";
                string newScenePath = $"{saveFolderPath}/{newSceneName}.unity";

                EditorUtility.DisplayProgressBar("マップシーン一括生成中...", $"{newSceneName} を作成中 ({i + 1}/{generateCount})", (float)i / generateCount);

                EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);

                GameObject oldMap = GameObject.Find(targetMapObjectName);
                if (oldMap != null) DestroyImmediate(oldMap);

                GameObject testMap = GameObject.Find("Test_Generated_Map");
                if (testMap != null) DestroyImmediate(testMap);

                int currentSeed = baseSeed + mapNum * 137;
                GenerateStageMap(newSceneName, currentSeed, targetLayer);

                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), newScenePath);
                createdScenePaths.Add(newScenePath);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        }

        if (addToBuildSettings) AddScenesToBuildSettings(createdScenePaths);

        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("完了", $"{generateCount}個のマップシーンを作成しました！", "OK");
    }

    private GameObject GenerateStageMap(string mapName, int seed, int layer)
    {
        Random.InitState(seed);

        Dictionary<GameObject, PrefabFootprint> footprints = new Dictionary<GameObject, PrefabFootprint>();
        CacheFootprint(footprints, roadPrefab, false);
        CacheFootprint(footprints, roadCornerPrefab, true);
        CacheFootprint(footprints, roadTJunctionPrefab, false);
        CacheFootprint(footprints, roadCrossPrefab, false);
        CacheFootprint(footprints, groundPrefab, false);
        CacheFootprint(footprints, startMarkerPrefab, false);
        CacheFootprint(footprints, goalMarkerPrefab, false);
        foreach (var b in buildingPrefabs) CacheFootprint(footprints, b, false);
        foreach (var p in propPrefabs) CacheFootprint(footprints, p, false);

        PrefabFootprint roadFp = footprints[roadPrefab];
        bool roadMeshRunsAlongX = roadFp.size.x > roadFp.size.z * 1.05f;
        int straightBaseRot = ((autoAlignRoadAxis && roadMeshRunsAlongX) ? 90 : 0) + straightRotOffset;

        bool swapXZ = Mathf.Abs(straightBaseRot) % 180 == 90;
        float roadLength = Mathf.Max(1f, swapXZ ? roadFp.size.x : roadFp.size.z);
        float roadVisualWidth = Mathf.Max(1f, swapXZ ? roadFp.size.z : roadFp.size.x);

        float cornerSpan = 0f;
        float curveExitDist = 0f;
        int detectedCornerBaseYaw = 0;
        if (roadCornerPrefab != null && footprints.TryGetValue(roadCornerPrefab, out PrefabFootprint cornerFp))
        {
            cornerSpan = (cornerFp.size.x + cornerFp.size.z) * 0.5f;
            curveExitDist = Mathf.Max(roadVisualWidth * 0.5f, cornerSpan - roadVisualWidth * 0.5f);
            if (autoAlignCornerAxis && cornerFp.cornerYawDetected)
            {
                detectedCornerBaseYaw = cornerFp.detectedCornerBaseYaw;
            }
        }

        float effectiveCellSize;
        if (autoFitCellSizeToRoad)
        {
            effectiveCellSize = roadLength;
            if (roadCornerPrefab != null && curveExitDist * 2f > effectiveCellSize)
            {
                effectiveCellSize = curveExitDist * 2f;
            }
            cellSize = effectiveCellSize;
        }
        else
        {
            effectiveCellSize = Mathf.Max(1f, cellSize);
        }

        float roadHalfWidth = Mathf.Clamp(roadVisualWidth * 0.5f, 1f, effectiveCellSize * 0.5f);
        Material intersectionMat = GetOrCreateIntersectionMaterial();

        GameObject root = new GameObject(mapName);
        root.layer = layer;
        GameObject roadsRoot = new GameObject("Roads");
        roadsRoot.transform.SetParent(root.transform);
        GameObject buildingsRoot = new GameObject("Buildings");
        buildingsRoot.transform.SetParent(root.transform);
        GameObject propsRoot = new GameObject("Props");
        propsRoot.transform.SetParent(root.transform);

        CourseGenerationResult course = BuildCourseGrid();
        bool[,] isRoad = course.isRoad;

        LogCourseStats(mapName, course);

        float offset = (gridSize - 1) * effectiveCellSize * 0.5f;
        List<Rect> occupiedRects = new List<Rect>();

        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                Vector3 cellCenter = new Vector3(x * effectiveCellSize - offset, 0f, z * effectiveCellSize - offset);

                if (isRoad[x, z])
                {
                    bool n = z + 1 < gridSize && isRoad[x, z + 1];
                    bool e = x + 1 < gridSize && isRoad[x + 1, z];
                    bool s = z - 1 >= 0 && isRoad[x, z - 1];
                    bool w = x - 1 >= 0 && isRoad[x - 1, z];

                    PlaceRoadTile(
                        cellCenter, n, e, s, w,
                        straightBaseRot, roadMeshRunsAlongX, roadLength,
                        effectiveCellSize, roadVisualWidth, cornerSpan, curveExitDist, detectedCornerBaseYaw,
                        roadFp, intersectionMat, footprints, roadsRoot.transform, layer
                    );

                    bool isPureVertical = (n || s) && !(e || w);
                    bool isPureHorizontal = (e || w) && !(n || s);
                    float rw = isPureVertical ? roadVisualWidth : effectiveCellSize;
                    float rh = isPureHorizontal ? roadVisualWidth : effectiveCellSize;
                    occupiedRects.Add(MakeCenteredRect(cellCenter.x, cellCenter.z, rw, rh));
                }
                else if (groundPrefab != null)
                {
                    SpawnCentered(groundPrefab, cellCenter, 0f, footprints, roadsRoot.transform, layer);
                }
            }
        }

        if (courseMode != CourseMode.CityGrid)
        {
            Vector3 startPos = new Vector3(course.startCell.x * effectiveCellSize - offset, roadFp.asphaltTopY, course.startCell.y * effectiveCellSize - offset);
            Vector3 goalPos = new Vector3(course.goalCell.x * effectiveCellSize - offset, roadFp.asphaltTopY, course.goalCell.y * effectiveCellSize - offset);

            PlaceCourseMarker("StartPoint", startMarkerPrefab, startPos, 0f, footprints, root.transform, layer);
            PlaceCourseMarker("GoalPoint", goalMarkerPrefab, goalPos, 0f, footprints, root.transform, layer);

            occupiedRects.Add(MakeCenteredRect(startPos.x, startPos.z - effectiveCellSize, roadVisualWidth + 2f, effectiveCellSize));
            occupiedRects.Add(MakeCenteredRect(goalPos.x, goalPos.z + effectiveCellSize, roadVisualWidth + 2f, effectiveCellSize));
        }

        List<Vector2Int> roadsideCells = new List<Vector2Int>();
        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                if (!isRoad[x, z] && GetAdjacentRoadDirections(isRoad, x, z).Count > 0)
                {
                    roadsideCells.Add(new Vector2Int(x, z));
                }
            }
        }
        Shuffle(roadsideCells);

        List<GameObject> validBuildings = buildingPrefabs.FindAll(b => b != null);
        List<GameObject> validProps = propPrefabs.FindAll(p => p != null);

        foreach (var cell in roadsideCells)
        {
            List<Vector2Int> adjRoadDirs = GetAdjacentRoadDirections(isRoad, cell.x, cell.y);
            Vector2Int toRoad = adjRoadDirs[Random.Range(0, adjRoadDirs.Count)];
            Vector2Int fromRoad = -toRoad;

            Vector3 roadCellCenter = new Vector3((cell.x + toRoad.x) * effectiveCellSize - offset, 0f, (cell.y + toRoad.y) * effectiveCellSize - offset);
            int facingRoadY = DirToYaw(toRoad);

            bool placed = false;

            if (validBuildings.Count > 0 && Random.value < buildingDensity)
            {
                List<GameObject> candidates = new List<GameObject>(validBuildings);
                Shuffle(candidates);

                foreach (var bPrefab in candidates)
                {
                    float rotY = (facingRoadY + buildingRotOffset) % 360;
                    if (TryPlaceAlongRoadside(bPrefab, roadCellCenter, fromRoad, roadHalfWidth, roadsideMargin, buildingGap, rotY, footprints, occupiedRects, buildingsRoot.transform, layer))
                    {
                        placed = true;
                        break;
                    }
                }
            }

            if (!placed && validProps.Count > 0 && Random.value < propDensity)
            {
                List<GameObject> candidates = new List<GameObject>(validProps);
                Shuffle(candidates);

                foreach (var pPrefab in candidates)
                {
                    float rotY = (facingRoadY + buildingRotOffset) % 360;
                    if (TryPlaceAlongRoadside(pPrefab, roadCellCenter, fromRoad, roadHalfWidth, roadsideMargin * 0.5f, 0.4f, rotY, footprints, occupiedRects, propsRoot.transform, layer))
                    {
                        break;
                    }
                }
            }
        }

        return root;
    }

    private void LogCourseStats(string mapName, CourseGenerationResult course)
    {
        if (courseMode == CourseMode.CityGrid) return;

        if (course.splitSections == null || course.splitSections.Count == 0)
        {
            Debug.Log($"[{mapName}] 一本道レース生成: 全長={course.singleLength}マス");
            return;
        }

        StringBuilder sb = new StringBuilder();
        sb.Append($"[{mapName}] 一本道＋2本道コース生成: 一本道合計={course.singleLength}マス");
        for (int i = 0; i < course.splitSections.Count; i++)
        {
            var s = course.splitSections[i];
            sb.Append($" | 2本道区間{i + 1}: 左{s.leftLength}マス / 右{s.rightLength}マス (差{Mathf.Abs(s.leftLength - s.rightLength)})");
        }
        Debug.Log(sb.ToString());
    }

    private void PlaceCourseMarker(string name, GameObject prefab, Vector3 pos, float yaw, Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        if (prefab != null)
        {
            GameObject marker = SpawnCentered(prefab, new Vector3(pos.x, 0f, pos.z), yaw, footprints, parent, layer);
            marker.name = name;
        }
        else
        {
            GameObject marker = new GameObject(name);
            marker.transform.SetParent(parent);
            marker.transform.localPosition = pos;
            marker.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            marker.layer = layer;
        }
    }

    private CourseGenerationResult BuildCourseGrid()
    {
        switch (courseMode)
        {
            case CourseMode.CityGrid:
                return new CourseGenerationResult
                {
                    isRoad = BuildCityBlockRoadGrid(),
                    startCell = new Vector2Int(gridSize / 2, 1),
                    goalCell = new Vector2Int(gridSize / 2, gridSize - 2),
                    splitSections = new List<SplitSectionStats>()
                };
            case CourseMode.SingleRace:
                return BuildSingleRaceCourse();
            case CourseMode.TwinRace:
                return BuildFullTwinRaceCourse();
            default:
                return BuildHybridRaceCourse();
        }
    }

    private CourseGenerationResult BuildHybridRaceCourse()
    {
        bool[,] isRoad = new bool[gridSize, gridSize];
        List<SplitSectionStats> splitStats = new List<SplitSectionStats>();

        int minX = 1;
        int maxX = gridSize - 2;
        int startZ = 1;
        int goalZ = gridSize - 2;
        int totalZSpan = goalZ - startZ;

        int maxPossibleK = Mathf.Max(1, (totalZSpan - 2) / 4);
        int K = Mathf.Clamp(splitSectionCount, 1, maxPossibleK);

        int[] singleSpans = new int[K + 1];
        int[] twinSpans = new int[K];

        if (totalZSpan <= 5)
        {
            singleSpans[0] = 1;
            twinSpans[0] = Mathf.Max(2, totalZSpan - 2);
            singleSpans[1] = Mathf.Max(1, totalZSpan - singleSpans[0] - twinSpans[0]);
        }
        else
        {
            for (int i = 0; i <= K; i++) singleSpans[i] = 2;
            for (int i = 0; i < K; i++) twinSpans[i] = 2;

            int remaining = totalZSpan - (4 * K + 2);
            int desiredTwinTotal = Mathf.RoundToInt(totalZSpan * splitLengthRatio);
            int twinExtra = Mathf.Clamp(desiredTwinTotal - 2 * K, 0, remaining);
            int singleExtra = remaining - twinExtra;

            for (int i = 0; i < twinExtra; i++) twinSpans[Random.Range(0, K)]++;
            for (int i = 0; i < singleExtra; i++) singleSpans[Random.Range(0, K + 1)]++;
        }

        int[] splitZs = new int[K];
        int[] mergeZs = new int[K];
        int zCursor = startZ;
        for (int i = 0; i < K; i++)
        {
            splitZs[i] = zCursor + singleSpans[i];
            mergeZs[i] = splitZs[i] + twinSpans[i];
            zCursor = mergeZs[i];
        }

        // 各分岐区間の中心Xを決定（左右ともに最低2列以上の余白を確保）
        int validSplitMinX = Mathf.Min(minX + 2, gridSize / 2);
        int validSplitMaxX = Mathf.Max(maxX - 2, gridSize / 2);
        int midX = gridSize / 2;
        int maxShift = Mathf.Max(0, Mathf.Min(midX - validSplitMinX, validSplitMaxX - midX) / 2);

        int[] splitXs = new int[K];
        for (int i = 0; i < K; i++)
        {
            if (i > 0 && singleSpans[i] < 4)
            {
                // 中間の一本道が短い場合は同列で真っすぐ繋いで2×2塊を防ぐ
                splitXs[i] = splitXs[i - 1];
            }
            else
            {
                splitXs[i] = Mathf.Clamp(midX + Random.Range(-maxShift, maxShift + 1), validSplitMinX, validSplitMaxX);
            }
        }

        // スタートXを決定（最初の一本道にカーブを入れられる場合は少しオフセットさせる）
        int startX = splitXs[0];
        if (singleSpans[0] >= 3)
        {
            List<int> startCandidates = new List<int>();
            for (int x = minX + 1; x <= maxX - 1; x++)
            {
                if (Mathf.Abs(x - splitXs[0]) >= 2) startCandidates.Add(x);
            }
            if (startCandidates.Count > 0 && Random.value < Mathf.Lerp(0.4f, 0.95f, courseCurviness))
            {
                startX = startCandidates[Random.Range(0, startCandidates.Count)];
            }
        }

        int singleTotalLength = 1;
        isRoad[startX, startZ] = true;

        int curX = startX;
        int curZ = startZ;

        for (int i = 0; i < K; i++)
        {
            bool lockStart = (i > 0);
            singleTotalLength += CarveSingleSegment(
                isRoad, curX, curZ, splitXs[i], splitZs[i],
                minX, maxX, lockStart, true, true, out int arrivedX
            );

            // 2本道区間（左右ほぼ同距離）を生成
            var stats = CarveTwinSection(isRoad, splitXs[i], splitZs[i], mergeZs[i], minX, maxX);
            splitStats.Add(stats);

            isRoad[splitXs[i], mergeZs[i]] = true;
            curX = splitXs[i];
            curZ = mergeZs[i];
        }

        // 最後の合流地点からゴールまでの一本道区間
        singleTotalLength += CarveSingleSegment(
            isRoad, curX, curZ, curX, goalZ,
            minX, maxX, true, false, false, out int goalX
        );

        return new CourseGenerationResult
        {
            isRoad = isRoad,
            startCell = new Vector2Int(startX, startZ),
            goalCell = new Vector2Int(goalX, goalZ),
            singleLength = singleTotalLength,
            splitSections = splitStats
        };
    }

    private int CarveSingleSegment(
        bool[,] isRoad,
        int x0, int z0, int targetX, int z1,
        int minX, int maxX,
        bool lockStartRow, bool lockEndRow, bool fixEndX,
        out int finalX)
    {
        int curX = x0;
        int curZ = z0;
        int added = 0;

        int minTurnZ = lockStartRow ? (z0 + 2) : (z0 + 1);
        int maxTurnZ = lockEndRow ? (z1 - 2) : (z1 - 1);

        if (minTurnZ > maxTurnZ)
        {
            int endX = fixEndX ? x0 : curX;
            added += CarveLine(isRoad, curX, curZ, endX, z1);
            finalX = endX;
            return added;
        }

        List<int> turnZs = new List<int>();
        int zCursor = minTurnZ;
        int maxStepZ = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(4.5f, 2.2f, courseCurviness)), 2, 5);

        while (zCursor <= maxTurnZ)
        {
            turnZs.Add(zCursor);
            zCursor += Random.Range(2, maxStepZ + 1);
        }

        if (turnZs.Count == 0 && fixEndX && curX != targetX)
        {
            turnZs.Add(Random.Range(minTurnZ, maxTurnZ + 1));
        }

        int preferredSide = Random.value < 0.5f ? -1 : 1;

        for (int i = 0; i < turnZs.Count; i++)
        {
            int tz = turnZs[i];
            bool isLastTurn = (i == turnZs.Count - 1);

            if (tz > curZ)
            {
                added += CarveLine(isRoad, curX, curZ, curX, tz);
                curZ = tz;
            }

            if (isLastTurn && fixEndX)
            {
                if (curX != targetX)
                {
                    added += CarveLine(isRoad, curX, curZ, targetX, curZ);
                    curX = targetX;
                }
            }
            else
            {
                List<int> xCandidates = new List<int>();
                for (int x = minX; x <= maxX; x++)
                {
                    if (Mathf.Abs(x - curX) >= 2)
                    {
                        if ((preferredSide < 0 && x < curX) || (preferredSide > 0 && x > curX))
                        {
                            xCandidates.Add(x);
                        }
                    }
                }

                if (xCandidates.Count == 0)
                {
                    preferredSide *= -1;
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (Mathf.Abs(x - curX) >= 2)
                        {
                            if ((preferredSide < 0 && x < curX) || (preferredSide > 0 && x > curX))
                            {
                                xCandidates.Add(x);
                            }
                        }
                    }
                }

                if (xCandidates.Count > 0 && Random.value < Mathf.Lerp(0.35f, 0.95f, courseCurviness))
                {
                    int nextX = PickWeightedX(xCandidates, curX, courseCurviness);
                    added += CarveLine(isRoad, curX, curZ, nextX, curZ);
                    curX = nextX;
                    preferredSide *= -1;
                }
            }
        }

        added += CarveLine(isRoad, curX, curZ, curX, z1);
        finalX = curX;
        return added;
    }

    private SplitSectionStats CarveTwinSection(bool[,] isRoad, int splitX, int splitZ, int mergeZ, int minX, int maxX)
    {
        int leftMinX = minX;
        int leftMaxX = splitX - 1;
        int rightMinX = splitX + 1;
        int rightMaxX = maxX;

        List<Vector2Int> routeA = GenerateHalfBranchPath(splitX, splitZ, mergeZ, leftMinX, leftMaxX, courseCurviness);

        List<Vector2Int> bestRouteB = null;
        int bestScore = int.MaxValue;

        for (int attempt = 0; attempt < 160; attempt++)
        {
            float variedCurviness = Mathf.Clamp(courseCurviness + Random.Range(-0.3f, 0.3f), 0.1f, 1f);
            List<Vector2Int> candB = GenerateHalfBranchPath(splitX, splitZ, mergeZ, rightMinX, rightMaxX, variedCurviness);

            int diff = Mathf.Abs(candB.Count - routeA.Count);
            bool isExactMirror = IsMirroredPath(routeA, candB, splitX);
            int score = diff * 10 + (isExactMirror ? 3 : 0);

            if (score < bestScore)
            {
                bestScore = score;
                bestRouteB = candB;
                if (bestScore == 0 && attempt >= 15) break;
            }
        }

        foreach (var cell in routeA) isRoad[cell.x, cell.y] = true;
        foreach (var cell in bestRouteB) isRoad[cell.x, cell.y] = true;

        return new SplitSectionStats
        {
            leftLength = routeA.Count,
            rightLength = bestRouteB.Count
        };
    }

    private bool IsMirroredPath(List<Vector2Int> leftPath, List<Vector2Int> rightPath, int axisX)
    {
        if (leftPath.Count != rightPath.Count) return false;
        for (int i = 0; i < leftPath.Count; i++)
        {
            if (leftPath[i].y != rightPath[i].y) return false;
            if (axisX - leftPath[i].x != rightPath[i].x - axisX) return false;
        }
        return true;
    }

    private CourseGenerationResult BuildSingleRaceCourse()
    {
        bool[,] isRoad = new bool[gridSize, gridSize];
        int minX = 1;
        int maxX = gridSize - 2;
        int startZ = 1;
        int goalZ = gridSize - 2;

        int startX = Mathf.Clamp(gridSize / 2 + Random.Range(-1, 2), minX + 1, maxX - 1);
        isRoad[startX, startZ] = true;

        int len = 1 + CarveSingleSegment(
            isRoad, startX, startZ, startX, goalZ,
            minX, maxX, false, false, false, out int goalX
        );

        return new CourseGenerationResult
        {
            isRoad = isRoad,
            startCell = new Vector2Int(startX, startZ),
            goalCell = new Vector2Int(goalX, goalZ),
            singleLength = len,
            splitSections = new List<SplitSectionStats>()
        };
    }

    private CourseGenerationResult BuildFullTwinRaceCourse()
    {
        bool[,] isRoad = new bool[gridSize, gridSize];
        int midX = gridSize / 2;
        int startZ = 1;
        int goalZ = gridSize - 2;
        int splitZ = Mathf.Min(2, goalZ - 3);
        int mergeZ = Mathf.Max(splitZ + 2, goalZ - 1);

        int singleLen = 1;
        isRoad[midX, startZ] = true;
        singleLen += CarveLine(isRoad, midX, startZ, midX, splitZ);
        isRoad[midX, mergeZ] = true;
        singleLen += CarveLine(isRoad, midX, mergeZ, midX, goalZ);

        var stats = CarveTwinSection(isRoad, midX, splitZ, mergeZ, 1, gridSize - 2);

        return new CourseGenerationResult
        {
            isRoad = isRoad,
            startCell = new Vector2Int(midX, startZ),
            goalCell = new Vector2Int(midX, goalZ),
            singleLength = singleLen,
            splitSections = new List<SplitSectionStats> { stats }
        };
    }

    private List<Vector2Int> GenerateHalfBranchPath(int splitX, int splitZ, int mergeZ, int minX, int maxX, float curviness)
    {
        List<Vector2Int> cells = new List<Vector2Int>();
        int curX = Random.Range(minX, maxX + 1);
        int curZ = splitZ;

        AppendLineExcludingStart(cells, splitX, splitZ, curX, splitZ);

        List<int> zLevels = new List<int>();
        int zCursor = splitZ + 2;
        int maxStepZ = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(4.5f, 2.2f, curviness)), 2, 5);
        while (zCursor <= mergeZ - 2)
        {
            zLevels.Add(zCursor);
            zCursor += Random.Range(2, maxStepZ + 1);
        }

        foreach (int targetZ in zLevels)
        {
            AppendLineExcludingStart(cells, curX, curZ, curX, targetZ);
            curZ = targetZ;

            List<int> xCandidates = new List<int>();
            for (int x = minX; x <= maxX; x++)
            {
                if (Mathf.Abs(x - curX) >= 2) xCandidates.Add(x);
            }
            if (xCandidates.Count == 0)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (x != curX) xCandidates.Add(x);
                }
            }

            if (xCandidates.Count > 0 && Random.value < Mathf.Lerp(0.35f, 0.95f, curviness))
            {
                int nextX = PickWeightedX(xCandidates, curX, curviness);
                AppendLineExcludingStart(cells, curX, curZ, nextX, curZ);
                curX = nextX;
            }
        }

        AppendLineExcludingStart(cells, curX, curZ, curX, mergeZ);
        int stepToMid = splitX > curX ? 1 : -1;
        for (int x = curX + stepToMid; x != splitX; x += stepToMid)
        {
            cells.Add(new Vector2Int(x, mergeZ));
        }

        return cells;
    }

    private int PickWeightedX(List<int> candidates, int curX, float curviness)
    {
        if (candidates.Count == 1) return candidates[0];
        candidates.Sort((a, b) => Mathf.Abs(a - curX).CompareTo(Mathf.Abs(b - curX)));
        if (Random.value < curviness)
        {
            int startIdx = candidates.Count / 2;
            return candidates[Random.Range(startIdx, candidates.Count)];
        }
        return candidates[Random.Range(0, candidates.Count)];
    }

    private int CarveLine(bool[,] isRoad, int x0, int z0, int x1, int z1)
    {
        int added = 0;
        int dx = x1 == x0 ? 0 : (x1 > x0 ? 1 : -1);
        int dz = z1 == z0 ? 0 : (z1 > z0 ? 1 : -1);
        int x = x0;
        int z = z0;

        while (x != x1 || z != z1)
        {
            x += dx;
            z += dz;
            if (!isRoad[x, z])
            {
                isRoad[x, z] = true;
                added++;
            }
        }
        return added;
    }

    private void AppendLineExcludingStart(List<Vector2Int> list, int x0, int z0, int x1, int z1)
    {
        int dx = x1 == x0 ? 0 : (x1 > x0 ? 1 : -1);
        int dz = z1 == z0 ? 0 : (z1 > z0 ? 1 : -1);
        int x = x0;
        int z = z0;
        while (x != x1 || z != z1)
        {
            x += dx;
            z += dz;
            list.Add(new Vector2Int(x, z));
        }
    }

    private void PlaceRoadTile(
        Vector3 pos, bool n, bool e, bool s, bool w,
        int straightBaseRot, bool roadMeshRunsAlongX, float roadLength,
        float tileSize, float roadWidth, float cornerSpan, float curveExitDist, int detectedCornerBaseYaw,
        PrefabFootprint roadFp, Material intersectionMat,
        Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        int count = (n ? 1 : 0) + (e ? 1 : 0) + (s ? 1 : 0) + (w ? 1 : 0);

        if (count == 4)
        {
            if (roadCrossPrefab != null)
                SpawnCentered(roadCrossPrefab, pos, crossRotOffset, footprints, parent, layer);
            else
                CreateSeamlessIntersection(pos, n, e, s, w, tileSize, roadWidth, roadFp, intersectionMat, parent, layer);
            return;
        }

        if (count == 3)
        {
            if (roadTJunctionPrefab != null)
            {
                float yaw = 0f;
                if (!s) yaw = 0f;
                else if (!w) yaw = 90f;
                else if (!n) yaw = 180f;
                else if (!e) yaw = 270f;
                SpawnCentered(roadTJunctionPrefab, pos, yaw + tJunctionRotOffset, footprints, parent, layer);
            }
            else
            {
                CreateSeamlessIntersection(pos, n, e, s, w, tileSize, roadWidth, roadFp, intersectionMat, parent, layer);
            }
            return;
        }

        bool isStraightNS = (n || s) && !(e || w);
        bool isStraightEW = (e || w) && !(n || s);
        if (count == 2 && !isStraightNS && !isStraightEW)
        {
            if (roadCornerPrefab != null)
            {
                float targetYaw = 0f;
                Vector3 dir1 = Vector3.zero;
                Vector3 dir2 = Vector3.zero;

                if (n && e) { targetYaw = 0f; dir1 = Vector3.forward; dir2 = Vector3.right; }
                else if (e && s) { targetYaw = 90f; dir1 = Vector3.right; dir2 = Vector3.back; }
                else if (s && w) { targetYaw = 180f; dir1 = Vector3.back; dir2 = Vector3.left; }
                else if (w && n) { targetYaw = 270f; dir1 = Vector3.left; dir2 = Vector3.forward; }

                float centerShift = Mathf.Max(0f, (cornerSpan - roadWidth) * 0.5f);
                Vector3 curveCenter = pos + (dir1 + dir2) * centerShift;
                float finalYaw = targetYaw - detectedCornerBaseYaw + cornerRotOffset;

                SpawnCentered(roadCornerPrefab, curveCenter, finalYaw, footprints, parent, layer);

                float gap = tileSize * 0.5f - curveExitDist;
                if (gap > 0.03f)
                {
                    PlaceStraightConnector(pos, dir1, curveExitDist, gap, straightBaseRot, roadMeshRunsAlongX, roadLength, footprints, parent, layer);
                    PlaceStraightConnector(pos, dir2, curveExitDist, gap, straightBaseRot, roadMeshRunsAlongX, roadLength, footprints, parent, layer);
                }
            }
            else
            {
                CreateSeamlessIntersection(pos, n, e, s, w, tileSize, roadWidth, roadFp, intersectionMat, parent, layer);
            }
            return;
        }

        float straightYaw = isStraightEW ? (straightBaseRot + 90f) : straightBaseRot;
        Vector3 axisDir = isStraightEW ? Vector3.right : Vector3.forward;
        PlaceStraightTileSpan(pos, axisDir, tileSize, straightYaw, roadMeshRunsAlongX, roadLength, footprints, parent, layer);
    }

    private void PlaceStraightConnector(
        Vector3 cellCenter, Vector3 dir, float startDist, float length,
        int straightBaseRot, bool roadMeshRunsAlongX, float roadLength,
        Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        bool alongX = Mathf.Abs(dir.x) > 0.5f;
        float yaw = alongX ? (straightBaseRot + 90f) : straightBaseRot;
        Vector3 segCenter = cellCenter + dir * (startDist + length * 0.5f);
        SpawnScaledStraight(roadPrefab, segCenter, yaw, roadMeshRunsAlongX, length / roadLength, footprints, parent, layer);
    }

    private void PlaceStraightTileSpan(
        Vector3 cellCenter, Vector3 axisDir, float spanLength, float yaw,
        bool roadMeshRunsAlongX, float roadLength,
        Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        int segments = Mathf.Max(1, Mathf.RoundToInt(spanLength / roadLength));
        float segLength = spanLength / segments;
        float lengthRatio = segLength / roadLength;

        for (int i = 0; i < segments; i++)
        {
            float offsetAlongAxis = -spanLength * 0.5f + segLength * (i + 0.5f);
            Vector3 segCenter = cellCenter + axisDir * offsetAlongAxis;
            SpawnScaledStraight(roadPrefab, segCenter, yaw, roadMeshRunsAlongX, lengthRatio, footprints, parent, layer);
        }
    }

    private void CreateSeamlessIntersection(
        Vector3 pos, bool n, bool e, bool s, bool w,
        float tileSize, float roadWidth, PrefabFootprint roadFp,
        Material mat, Transform parent, int layer)
    {
        GameObject junction = new GameObject("AutoIntersection");
        junction.transform.SetParent(parent);
        junction.transform.localPosition = pos;
        junction.transform.localRotation = Quaternion.identity;

        float width = Mathf.Min(roadWidth, tileSize);
        float topY = roadFp.asphaltTopY;
        float thickness = Mathf.Clamp(topY - roadFp.minY, 0.04f, 0.6f);
        float centerY = topY - thickness * 0.5f;

        CreateAsphaltPiece(junction.transform, "Center", new Vector3(0f, centerY, 0f), new Vector3(width, thickness, width), mat, layer);

        float armLen = (tileSize - width) * 0.5f;
        if (armLen > 0.01f)
        {
            float armOffset = width * 0.5f + armLen * 0.5f;
            float overlap = 0.02f;
            if (n) CreateAsphaltPiece(junction.transform, "Arm_N", new Vector3(0f, centerY, armOffset), new Vector3(width, thickness, armLen + overlap), mat, layer);
            if (s) CreateAsphaltPiece(junction.transform, "Arm_S", new Vector3(0f, centerY, -armOffset), new Vector3(width, thickness, armLen + overlap), mat, layer);
            if (e) CreateAsphaltPiece(junction.transform, "Arm_E", new Vector3(armOffset, centerY, 0f), new Vector3(armLen + overlap, thickness, width), mat, layer);
            if (w) CreateAsphaltPiece(junction.transform, "Arm_W", new Vector3(-armOffset, centerY, 0f), new Vector3(armLen + overlap, thickness, width), mat, layer);
        }

        SetStaticAndLayerRecursive(junction, layer);
    }

    private void CreateAsphaltPiece(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, int layer)
    {
        GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
        piece.name = name;
        piece.transform.SetParent(parent);
        piece.transform.localPosition = localPos;
        piece.transform.localRotation = Quaternion.identity;
        piece.transform.localScale = scale;
        piece.layer = layer;

        Renderer rend = piece.GetComponent<Renderer>();
        if (rend != null && mat != null)
        {
            rend.sharedMaterial = mat;
        }
    }

    private Material GetOrCreateIntersectionMaterial()
    {
        if (customIntersectionMaterial != null) return customIntersectionMaterial;

        const string matFolder = "Assets/MyGame/AutoMapMaterials";
        const string matPath = matFolder + "/AutoRoadAsphalt.mat";

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            EnsureAssetFolder(matFolder);

            Shader shader = null;
            if (roadPrefab != null)
            {
                Renderer r = roadPrefab.GetComponentInChildren<Renderer>();
                if (r != null && r.sharedMaterial != null) shader = r.sharedMaterial.shader;
            }
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", autoIntersectionColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", autoIntersectionColor);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private void EnsureAssetFolder(string targetFolder)
    {
        string[] parts = targetFolder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }

    private bool[,] BuildCityBlockRoadGrid()
    {
        bool[,] isRoad = new bool[gridSize, gridSize];

        List<int> xs = BuildRoadAxisLines(gridSize, minBlockSpacing, maxBlockSpacing);
        List<int> zs = BuildRoadAxisLines(gridSize, minBlockSpacing, maxBlockSpacing);

        if (xs.Count == 1 && zs.Count == 1)
        {
            for (int x = 1; x < gridSize - 1; x++) isRoad[x, zs[0]] = true;
            for (int z = 1; z < gridSize - 1; z++) isRoad[xs[0], z] = true;
            return isRoad;
        }

        int nx = xs.Count;
        int nz = zs.Count;
        bool[,] visited = new bool[nx, nz];
        List<Vector2Int> activeNodes = new List<Vector2Int>();
        HashSet<(int, int, int, int)> edges = new HashSet<(int, int, int, int)>();

        Vector2Int start = new Vector2Int(nx / 2, nz / 2);
        visited[start.x, start.y] = true;
        activeNodes.Add(start);

        int totalNodes = nx * nz;
        int targetNodes = Mathf.Max(2, Mathf.RoundToInt(totalNodes * roadCoverage));

        Vector2Int[] dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        int guard = 0;
        while (activeNodes.Count < targetNodes && guard < 500)
        {
            guard++;
            Vector2Int cur = activeNodes[Random.Range(0, activeNodes.Count)];
            List<Vector2Int> neighbors = new List<Vector2Int>();

            foreach (var d in dirs)
            {
                int nextX = cur.x + d.x;
                int nextZ = cur.y + d.y;
                if (nextX >= 0 && nextX < nx && nextZ >= 0 && nextZ < nz && !visited[nextX, nextZ])
                {
                    neighbors.Add(new Vector2Int(nextX, nextZ));
                }
            }

            if (neighbors.Count > 0)
            {
                Vector2Int pick = neighbors[Random.Range(0, neighbors.Count)];
                visited[pick.x, pick.y] = true;
                activeNodes.Add(pick);
                edges.Add(NormalizeEdge(cur.x, cur.y, pick.x, pick.y));
            }
        }

        foreach (var node in activeNodes)
        {
            Vector2Int[] forwardDirs = { Vector2Int.right, Vector2Int.up };
            foreach (var d in forwardDirs)
            {
                int nextX = node.x + d.x;
                int nextZ = node.y + d.y;
                if (nextX < nx && nextZ < nz && visited[nextX, nextZ])
                {
                    var edge = NormalizeEdge(node.x, node.y, nextX, nextZ);
                    if (!edges.Contains(edge) && Random.value < roadLoopRate)
                    {
                        edges.Add(edge);
                    }
                }
            }
        }

        foreach (var e in edges)
        {
            int x1 = xs[e.Item1];
            int z1 = zs[e.Item2];
            int x2 = xs[e.Item3];
            int z2 = zs[e.Item4];

            if (x1 == x2)
            {
                int minZ = Mathf.Min(z1, z2);
                int maxZ = Mathf.Max(z1, z2);
                for (int z = minZ; z <= maxZ; z++) isRoad[x1, z] = true;
            }
            else if (z1 == z2)
            {
                int minX = Mathf.Min(x1, x2);
                int maxX = Mathf.Max(x1, x2);
                for (int x = minX; x <= maxX; x++) isRoad[x, z1] = true;
            }
        }

        return isRoad;
    }

    private List<int> BuildRoadAxisLines(int size, int minSpacing, int maxSpacing)
    {
        List<int> lines = new List<int>();
        int pos = Random.Range(1, Mathf.Min(3, size - 1));
        while (pos <= size - 2)
        {
            lines.Add(pos);
            pos += Random.Range(minSpacing, maxSpacing + 1);
        }
        if (lines.Count == 0) lines.Add(size / 2);
        return lines;
    }

    private (int, int, int, int) NormalizeEdge(int x1, int z1, int x2, int z2)
    {
        if (x1 < x2 || (x1 == x2 && z1 < z2)) return (x1, z1, x2, z2);
        return (x2, z2, x1, z1);
    }

    private bool TryPlaceAlongRoadside(
        GameObject prefab,
        Vector3 roadCellCenter,
        Vector2Int outwardDir,
        float roadHalfWidth,
        float marginFromRoad,
        float gapToOthers,
        float rotY,
        Dictionary<GameObject, PrefabFootprint> footprints,
        List<Rect> occupiedRects,
        Transform parent,
        int layer)
    {
        PrefabFootprint fp = footprints[prefab];
        bool rotated90 = Mathf.Abs(Mathf.RoundToInt(rotY)) % 180 == 90;
        float sizeX = rotated90 ? fp.size.z : fp.size.x;
        float sizeZ = rotated90 ? fp.size.x : fp.size.z;

        float halfDepth = (outwardDir.x != 0) ? (sizeX * 0.5f) : (sizeZ * 0.5f);

        Vector3 targetCenter = roadCellCenter + new Vector3(outwardDir.x, 0f, outwardDir.y) * (roadHalfWidth + marginFromRoad + halfDepth);
        Rect testRect = MakeCenteredRect(targetCenter.x, targetCenter.z, sizeX + gapToOthers, sizeZ + gapToOthers);

        foreach (var occ in occupiedRects)
        {
            if (testRect.Overlaps(occ)) return false;
        }

        SpawnCentered(prefab, targetCenter, rotY, footprints, parent, layer);
        occupiedRects.Add(MakeCenteredRect(targetCenter.x, targetCenter.z, sizeX, sizeZ));
        return true;
    }

    private GameObject SpawnCentered(GameObject prefab, Vector3 targetCenter, float rotY, Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        Quaternion rot = Quaternion.Euler(0f, rotY, 0f);
        Vector3 pivotPos = targetCenter;

        if (footprints.TryGetValue(prefab, out PrefabFootprint fp))
        {
            Vector3 rotatedCenterOffset = rot * new Vector3(fp.centerOffset.x, 0f, fp.centerOffset.z);
            pivotPos -= rotatedCenterOffset;
        }

        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        obj.transform.SetParent(parent);
        obj.transform.localPosition = pivotPos;
        obj.transform.localRotation = rot;
        SetStaticAndLayerRecursive(obj, layer);
        return obj;
    }

    private GameObject SpawnScaledStraight(
        GameObject prefab, Vector3 targetCenter, float rotY,
        bool scaleAlongLocalX, float lengthRatio,
        Dictionary<GameObject, PrefabFootprint> footprints, Transform parent, int layer)
    {
        Quaternion rot = Quaternion.Euler(0f, rotY, 0f);
        float scaleX = scaleAlongLocalX ? lengthRatio : 1f;
        float scaleZ = scaleAlongLocalX ? 1f : lengthRatio;

        Vector3 pivotPos = targetCenter;
        if (footprints.TryGetValue(prefab, out PrefabFootprint fp))
        {
            Vector3 scaledCenterOffset = new Vector3(fp.centerOffset.x * scaleX, 0f, fp.centerOffset.z * scaleZ);
            pivotPos -= rot * scaledCenterOffset;
        }

        GameObject obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        obj.transform.SetParent(parent);
        obj.transform.localPosition = pivotPos;
        obj.transform.localRotation = rot;

        Vector3 baseScale = obj.transform.localScale;
        obj.transform.localScale = new Vector3(baseScale.x * scaleX, baseScale.y, baseScale.z * scaleZ);

        SetStaticAndLayerRecursive(obj, layer);
        return obj;
    }

    private void CacheFootprint(Dictionary<GameObject, PrefabFootprint> cache, GameObject prefab, bool detectCornerOrientation)
    {
        if (prefab == null || cache.ContainsKey(prefab)) return;
        cache[prefab] = MeasurePrefab(prefab, detectCornerOrientation);
    }

    private PrefabFootprint MeasurePrefab(GameObject prefab, bool detectCornerOrientation)
    {
        GameObject temp = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
        PrefabFootprint result = new PrefabFootprint
        {
            size = new Vector3(4f, 4f, 4f),
            centerOffset = Vector3.zero,
            minY = 0f,
            maxY = 0.1f,
            asphaltTopY = 0.05f,
            cornerYawDetected = false,
            detectedCornerBaseYaw = 0
        };

        try
        {
            Bounds b = default;
            bool hasBounds = false;

            Renderer[] renderers = temp.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                hasBounds = true;
            }
            else
            {
                Collider[] cols = temp.GetComponentsInChildren<Collider>();
                if (cols.Length > 0)
                {
                    b = cols[0].bounds;
                    for (int i = 1; i < cols.Length; i++) b.Encapsulate(cols[i].bounds);
                    hasBounds = true;
                }
            }

            if (hasBounds)
            {
                result.size = b.size;
                result.centerOffset = b.center;
                result.minY = b.min.y;
                result.maxY = b.max.y;
                result.asphaltTopY = EstimateCenterSurfaceY(temp, b);

                if (detectCornerOrientation)
                {
                    result.cornerYawDetected = TryDetectCornerDefaultYaw(temp, b, out int baseYaw);
                    result.detectedCornerBaseYaw = baseYaw;
                }
            }
        }
        finally
        {
            DestroyImmediate(temp);
        }

        return result;
    }

    private bool TryDetectCornerDefaultYaw(GameObject instance, Bounds b, out int baseYaw)
    {
        baseYaw = 0;
        float eps = Mathf.Max(b.size.x, b.size.z) * 0.015f;
        if (eps <= 0.0001f) return false;

        float nMinX = float.MaxValue, nMaxX = float.MinValue;
        float sMinX = float.MaxValue, sMaxX = float.MinValue;
        float eMinZ = float.MaxValue, eMaxZ = float.MinValue;
        float wMinZ = float.MaxValue, wMaxZ = float.MinValue;
        bool hasVerts = false;

        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>();
        foreach (var mf in filters)
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;

            Vector3[] verts = mesh.vertices;
            Transform t = mf.transform;
            for (int i = 0; i < verts.Length; i++)
            {
                hasVerts = true;
                Vector3 wp = t.TransformPoint(verts[i]);

                if (wp.z >= b.max.z - eps) { if (wp.x < nMinX) nMinX = wp.x; if (wp.x > nMaxX) nMaxX = wp.x; }
                if (wp.z <= b.min.z + eps) { if (wp.x < sMinX) sMinX = wp.x; if (wp.x > sMaxX) sMaxX = wp.x; }
                if (wp.x >= b.max.x - eps) { if (wp.z < eMinZ) eMinZ = wp.z; if (wp.z > eMaxZ) eMaxZ = wp.z; }
                if (wp.x <= b.min.x + eps) { if (wp.z < wMinZ) wMinZ = wp.z; if (wp.z > wMaxZ) wMaxZ = wp.z; }
            }
        }

        if (!hasVerts) return false;

        float spanN = nMaxX > nMinX ? (nMaxX - nMinX) : 0f;
        float spanS = sMaxX > sMinX ? (sMaxX - sMinX) : 0f;
        float spanE = eMaxZ > eMinZ ? (eMaxZ - eMinZ) : 0f;
        float spanW = wMaxZ > wMinZ ? (wMaxZ - wMinZ) : 0f;

        float scoreNE = spanN + spanE;
        float scoreES = spanE + spanS;
        float scoreSW = spanS + spanW;
        float scoreWN = spanW + spanN;

        float best = scoreNE;
        baseYaw = 0;
        if (scoreES > best) { best = scoreES; baseYaw = 90; }
        if (scoreSW > best) { best = scoreSW; baseYaw = 180; }
        if (scoreWN > best) { baseYaw = 270; }

        return best > 0.01f;
    }

    private float EstimateCenterSurfaceY(GameObject instance, Bounds totalBounds)
    {
        float halfX = totalBounds.extents.x * 0.35f;
        float halfZ = totalBounds.extents.z * 0.35f;
        float maxCenterY = float.MinValue;
        bool found = false;

        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>();
        foreach (var mf in filters)
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;

            Vector3[] verts = mesh.vertices;
            Transform t = mf.transform;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 wp = t.TransformPoint(verts[i]);
                if (Mathf.Abs(wp.x - totalBounds.center.x) <= halfX && Mathf.Abs(wp.z - totalBounds.center.z) <= halfZ)
                {
                    if (wp.y > maxCenterY)
                    {
                        maxCenterY = wp.y;
                        found = true;
                    }
                }
            }
        }

        return found ? maxCenterY : totalBounds.max.y;
    }

    private List<Vector2Int> GetAdjacentRoadDirections(bool[,] isRoad, int x, int z)
    {
        List<Vector2Int> list = new List<Vector2Int>();
        if (z + 1 < gridSize && isRoad[x, z + 1]) list.Add(Vector2Int.up);
        if (x + 1 < gridSize && isRoad[x + 1, z]) list.Add(Vector2Int.right);
        if (z - 1 >= 0 && isRoad[x, z - 1]) list.Add(Vector2Int.down);
        if (x - 1 >= 0 && isRoad[x - 1, z]) list.Add(Vector2Int.left);
        return list;
    }

    private int DirToYaw(Vector2Int dir)
    {
        if (dir == Vector2Int.up) return 0;
        if (dir == Vector2Int.right) return 90;
        if (dir == Vector2Int.down) return 180;
        return 270;
    }

    private Rect MakeCenteredRect(float cx, float cz, float w, float h)
    {
        return new Rect(cx - w * 0.5f, cz - h * 0.5f, w, h);
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }

    private void SetStaticAndLayerRecursive(GameObject obj, int layer)
    {
        obj.layer = layer;
        GameObjectUtility.SetStaticEditorFlags(obj, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
        foreach (Transform child in obj.transform)
        {
            SetStaticAndLayerRecursive(child.gameObject, layer);
        }
    }

    private void AddScenesToBuildSettings(List<string> newScenePaths)
    {
        List<EditorBuildSettingsScene> editorBuildSettingsScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        HashSet<string> existingPaths = new HashSet<string>();
        foreach (var s in editorBuildSettingsScenes) existingPaths.Add(s.path);

        foreach (var path in newScenePaths)
        {
            if (!existingPaths.Contains(path))
            {
                editorBuildSettingsScenes.Add(new EditorBuildSettingsScene(path, true));
            }
        }
        EditorBuildSettings.scenes = editorBuildSettingsScenes.ToArray();
    }
}
#endif