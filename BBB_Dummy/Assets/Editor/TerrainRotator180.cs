using UnityEditor;
using UnityEngine;

public class TerrainRotator180
{
    [MenuItem("Tools/Rotate Selected Terrain 180")]
    static void Rotate180()
    {
        Terrain terrain = Selection.activeGameObject?.GetComponent<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            EditorUtility.DisplayDialog("エラー", "HierarchyでTerrainを選択してから実行してください。", "OK");
            return;
        }

        TerrainData data = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(data, "Rotate Terrain 180");

        // 1. 高さマップを180度反転
        int res = data.heightmapResolution;
        float[,] heights = data.GetHeights(0, 0, res, res);
        float[,] rotHeights = new float[res, res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
                rotHeights[y, x] = heights[res - 1 - y, res - 1 - x];
        data.SetHeights(0, 0, rotHeights);

        // 2. 地面テクスチャ（砂浜・海などの塗分け）を180度反転
        int alphaW = data.alphamapWidth;
        int alphaH = data.alphamapHeight;
        int layers = data.alphamapLayers;
        if (layers > 0)
        {
            float[,,] alphas = data.GetAlphamaps(0, 0, alphaW, alphaH);
            float[,,] rotAlphas = new float[alphaH, alphaW, layers];
            for (int y = 0; y < alphaH; y++)
                for (int x = 0; x < alphaW; x++)
                    for (int l = 0; l < layers; l++)
                        rotAlphas[y, x, l] = alphas[alphaH - 1 - y, alphaW - 1 - x, l];
            data.SetAlphamaps(0, 0, rotAlphas);
        }

        // 3. Terrainブラシで植えた草を180度反転
        int detW = data.detailWidth;
        int detH = data.detailHeight;
        for (int d = 0; d < data.detailPrototypes.Length; d++)
        {
            int[,] det = data.GetDetailLayer(0, 0, detW, detH, d);
            int[,] rotDet = new int[detH, detW];
            for (int y = 0; y < detH; y++)
                for (int x = 0; x < detW; x++)
                    rotDet[y, x] = det[detH - 1 - y, detW - 1 - x];
            data.SetDetailLayer(0, 0, d, rotDet);
        }

        // 4. Terrainブラシで植えた木を180度反転
        TreeInstance[] trees = data.treeInstances;
        for (int i = 0; i < trees.Length; i++)
        {
            Vector3 p = trees[i].position;
            trees[i].position = new Vector3(1f - p.x, p.y, 1f - p.z);
            trees[i].rotation = (trees[i].rotation + Mathf.PI) % (Mathf.PI * 2f);
        }
        data.treeInstances = trees;

        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
    }
}