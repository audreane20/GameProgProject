using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Ensures Assets/Meshes/HospitalPaperMesh.asset is generated via Unity's native
/// AssetDatabase and kept up to date for the first collectible paper sheet.
/// </summary>
[InitializeOnLoad]
public static class HospitalProgressionAssetSync
{
    static HospitalProgressionAssetSync()
    {
        EditorApplication.delayCall += EnsurePaperMeshAsset;
    }

    [MenuItem("Tools/Hospital/Rebuild Paper Mesh Asset")]
    public static void EnsurePaperMeshAsset()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
            AssetDatabase.CreateFolder("Assets", "Meshes");

        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(PaperCollectibleVisual.DefaultPaperMeshAssetPath);
        if (existing != null)
        {
            if (PaperMeshBuilder.HasValidFrontNormals(existing))
                return;

            Mesh rebuilt = PaperMeshBuilder.CreatePaperMesh();
            EditorUtility.CopySerialized(rebuilt, existing);
            Object.DestroyImmediate(rebuilt);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
        }
        else
        {
            Mesh mesh = PaperMeshBuilder.CreatePaperMesh();
            string fullDir = Path.GetDirectoryName(Path.Combine(Directory.GetCurrentDirectory(), PaperCollectibleVisual.DefaultPaperMeshAssetPath));
            if (!string.IsNullOrEmpty(fullDir) && !Directory.Exists(fullDir))
                Directory.CreateDirectory(fullDir);

            AssetDatabase.CreateAsset(mesh, PaperCollectibleVisual.DefaultPaperMeshAssetPath);
            AssetDatabase.SaveAssets();
        }

        PuzzleSystem[] puzzles = Object.FindObjectsByType<PuzzleSystem>(FindObjectsInactive.Include);
        foreach (PuzzleSystem p in puzzles)
        {
            if (p != null)
                p.ApplyCollectibleVisual();
        }
    }
}
