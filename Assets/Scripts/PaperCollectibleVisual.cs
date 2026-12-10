using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Ensures the first clue uses the custom 3D curved paper mesh, paper material,
/// and properly sized collider rather than the primitive Post-it cube.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class PaperCollectibleVisual : MonoBehaviour
{
    public const string DefaultPaperMeshAssetPath = "Assets/Meshes/HospitalPaperMesh.asset";
    public const string DefaultPaperMaterialPath = "Assets/Materials/HospitalPaper.mat";

    [SerializeField] private Mesh paperMesh;
    [SerializeField] private Material paperMaterial;
    [SerializeField] private Vector3 sheetScale = Vector3.one;

    private void Awake()
    {
        ApplyVisual();
    }

    private void OnEnable()
    {
        ApplyVisual();
    }

    public void ApplyVisual()
    {
        Mesh resolvedMesh = paperMesh;
        Material resolvedMat = paperMaterial;

#if UNITY_EDITOR
        if (resolvedMesh == null)
        {
            resolvedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(DefaultPaperMeshAssetPath);
            if (resolvedMesh != null)
                paperMesh = resolvedMesh;
        }
        if (resolvedMat == null)
        {
            resolvedMat = AssetDatabase.LoadAssetAtPath<Material>(DefaultPaperMaterialPath);
            if (resolvedMat != null)
                paperMaterial = resolvedMat;
        }
#endif

        if (resolvedMesh == null)
            resolvedMesh = PaperMeshBuilder.GetOrCreateRuntimeMesh();

        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != resolvedMesh)
            mf.sharedMesh = resolvedMesh;

        MeshRenderer mr = GetComponent<MeshRenderer>();
        if (mr != null && resolvedMat != null && mr.sharedMaterial != resolvedMat)
            mr.sharedMaterial = resolvedMat;

        if (transform.localScale != sheetScale)
            transform.localScale = sheetScale;

        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            box.center = new Vector3(0f, 0f, 0.006f);
            box.size = new Vector3(PaperMeshBuilder.SheetWidth, PaperMeshBuilder.SheetHeight, 0.045f);
        }
    }
}
