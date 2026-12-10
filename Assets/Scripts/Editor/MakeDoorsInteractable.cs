using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MakeDoorsInteractable
{
    [MenuItem("Tools/Make All Doors Interactable")]
    public static void ApplyToOpenScene()
    {
        int count = 0;
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (go.name.IndexOf("Door-material", System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            bool changed = false;
            if (go.GetComponent<Collider>() == null)
            {
                Undo.AddComponent<BoxCollider>(go);
                changed = true;
            }

            if (go.GetComponent<InteractableDoor>() == null)
            {
                Undo.AddComponent<InteractableDoor>(go);
                changed = true;
            }

            if (changed)
                count++;
        }

        if (count > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log($"[MakeDoorsInteractable] Updated {count} Door-material object(s) in '{SceneManager.GetActiveScene().name}'.");
    }

    [MenuItem("Tools/Make All Floors Walkable")]
    public static void MakeFloorsWalkable()
    {
        int count = 0;
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool isFloor = go.name.IndexOf("Ground", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || go.name.IndexOf("Floor", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isFloor)
                continue;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                continue;

            if (go.GetComponent<Collider>() == null)
            {
                MeshCollider mc = Undo.AddComponent<MeshCollider>(go);
                mc.sharedMesh = mf.sharedMesh;
                count++;
            }
        }

        if (count > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log($"[MakeFloorsWalkable] Added MeshCollider to {count} floor object(s) in '{SceneManager.GetActiveScene().name}'.");
    }

    [MenuItem("Tools/Make All Walls & Furniture Solid")]
    public static void MakeAllMeshesSolid()
    {
        int count = 0;
        foreach (MeshFilter mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null)
                continue;

            MeshCollider mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
            mc.sharedMesh = mf.sharedMesh;
            count++;
        }

        if (count > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log($"[MakeAllMeshesSolid] Added MeshCollider to {count} object(s) in '{SceneManager.GetActiveScene().name}'.");
    }

    [MenuItem("Tools/Bake Hospital Monster NavMesh")]
    public static void BakeMonsterNavMesh()
    {
        NavMeshSurface surface = Object.FindFirstObjectByType<NavMeshSurface>();
        if (surface == null)
        {
            Debug.LogWarning("[BakeMonsterNavMesh] No NavMeshSurface found in active scene.");
            return;
        }

        InteractableDoor[] doors = Object.FindObjectsByType<InteractableDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Collider[] doorCols = new Collider[doors.Length];
        bool[] wasEnabled = new bool[doors.Length];
        for (int i = 0; i < doors.Length; i++)
        {
            doorCols[i] = doors[i].GetComponent<Collider>();
            if (doorCols[i] != null)
            {
                wasEnabled[i] = doorCols[i].enabled;
                doorCols[i].enabled = false;
            }
        }

        try
        {
            surface.BuildNavMesh();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[BakeMonsterNavMesh] Baked NavMesh for '{SceneManager.GetActiveScene().name}' (bypassed {doors.Length} door colliders).");
        }
        finally
        {
            for (int i = 0; i < doors.Length; i++)
            {
                if (doorCols[i] != null)
                    doorCols[i].enabled = wasEnabled[i];
            }
        }
    }
}
