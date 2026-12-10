using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Runtime safeguard ensuring imported glTF/FBX furniture prefabs (such as bedside vital signs
/// monitors) and placed pickup distractors (masks, medical bags) have solid centered colliders.
/// </summary>
public static class HospitalRuntimeColliderFix
{
    private static readonly string[] SolidFurnitureRootPrefixes =
    {
        "ct_scanner",
        "commercial_fridge",
        "haiven_electric_range__oven",
        "morgue_refrigerator",
        "WaterDispenser",
        "medical_props",
        "doctorChair",
        "free_chunky_low-poly_supermarket_props"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        EnsureSceneColliders(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureSceneColliders(scene);
    }

    private static void EnsureSceneColliders(Scene scene)
    {
        if (!scene.IsValid() || scene.name != "Hospital")
            return;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null)
                continue;

            if (MatchesAnyPrefix(roots[i].name, SolidFurnitureRootPrefixes))
                AddStaticMeshColliders(roots[i].transform);

            if (roots[i].GetComponent<ObjectAIDistractor>() != null || roots[i].CompareTag("canPickUp"))
                EnsureDynamicPickupCollider(roots[i]);
        }

        // Bedside vital signs monitors come from PrefabInstances (.glb) with no imported colliders.
        Transform[] allTransforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform tf = allTransforms[i];
            if (tf == null || tf.name != "VitalsMonitor")
                continue;

            AddStaticMeshColliders(tf);
        }

        NormalizeOffCenterDistractors();
    }

    private static void NormalizeOffCenterDistractors()
    {
        Rigidbody[] rbs = Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        List<Rigidbody> targets = new List<Rigidbody>();
        for (int i = 0; i < rbs.Length; i++)
        {
            Rigidbody rb = rbs[i];
            if (rb == null)
                continue;
            if (rb.GetComponent<ObjectAIDistractor>() != null || rb.CompareTag("canPickUp"))
                targets.Add(rb);
        }

        for (int i = 0; i < targets.Count; i++)
        {
            Rigidbody oldRb = targets[i];
            if (oldRb == null)
                continue;

            GameObject src = oldRb.gameObject;
            MeshRenderer[] renderers = src.GetComponentsInChildren<MeshRenderer>(false);
            if (renderers == null || renderers.Length == 0)
                continue;

            Bounds visualBounds = renderers[0].bounds;
            for (int r = 1; r < renderers.Length; r++)
                visualBounds.Encapsulate(renderers[r].bounds);

            BoxCollider existingBox = src.GetComponent<BoxCollider>();
            float pivotOffset = Vector3.Distance(src.transform.position, visualBounds.center);
            bool alreadyCentered = existingBox != null
                && pivotOffset <= 0.14f
                && Vector3.Distance(src.transform.TransformPoint(existingBox.center), visualBounds.center) <= 0.14f;
            if (alreadyCentered)
                continue;

            // Wrap off-center pickup props (e.g. masks from an FBX collection) so HoldPosition & rotation align.
            GameObject wrapper = new GameObject(src.name + "_Pickup");
            wrapper.transform.position = visualBounds.center;
            wrapper.transform.rotation = Quaternion.identity;
            wrapper.transform.localScale = Vector3.one;
            wrapper.tag = "canPickUp";
            wrapper.layer = 0;

            BoxCollider box = wrapper.AddComponent<BoxCollider>();
            float sizeX = Mathf.Max(0.30f, visualBounds.size.x + 0.06f);
            float sizeY = Mathf.Max(0.16f, visualBounds.size.y + 0.05f);
            float sizeZ = Mathf.Max(0.30f, visualBounds.size.z + 0.06f);
            float bottomOffsetY = (visualBounds.min.y + sizeY * 0.5f) - visualBounds.center.y;
            box.center = new Vector3(0f, Mathf.Max(0f, bottomOffsetY), 0f);
            box.size = new Vector3(sizeX, sizeY, sizeZ);
            box.isTrigger = false;

            Rigidbody newRb = wrapper.AddComponent<Rigidbody>();
            newRb.mass = Mathf.Max(0.25f, oldRb.mass);
            newRb.linearDamping = oldRb.linearDamping;
            newRb.angularDamping = oldRb.angularDamping;
            newRb.useGravity = oldRb.useGravity;
            newRb.isKinematic = oldRb.isKinematic;
            newRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ObjectAIDistractor oldDist = src.GetComponent<ObjectAIDistractor>();
            ObjectAIDistractor newDist = wrapper.AddComponent<ObjectAIDistractor>();
            if (oldDist != null)
            {
                newDist.stunDuration = oldDist.stunDuration;
                newDist.minImpactSpeed = oldDist.minImpactSpeed;
                newDist.noiseRadius = oldDist.noiseRadius;
                newDist.noiseCooldown = oldDist.noiseCooldown;
                newDist.impactSound = oldDist.impactSound;
                newDist.impactVolume = oldDist.impactVolume;
            }

            src.tag = "Untagged";
            Collider[] oldCols = src.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < oldCols.Length; c++)
            {
                if (oldCols[c] != null)
                {
                    oldCols[c].enabled = false;
                    Object.DestroyImmediate(oldCols[c]);
                }
            }
            if (oldDist != null)
            {
                oldDist.enabled = false;
                Object.DestroyImmediate(oldDist);
            }
            oldRb.isKinematic = true;
            Object.DestroyImmediate(oldRb);

            src.transform.SetParent(wrapper.transform, true);
        }

        if (targets.Count > 0)
            Physics.SyncTransforms();
    }

    private static bool MatchesAnyPrefix(string name, string[] prefixes)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        for (int i = 0; i < prefixes.Length; i++)
        {
            if (name.StartsWith(prefixes[i]))
                return true;
        }
        return false;
    }

    private static void AddStaticMeshColliders(Transform root)
    {
        MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || !mr.enabled)
                continue;

            GameObject go = mr.gameObject;
            if (go.GetComponent<Collider>() != null || go.GetComponentInParent<Rigidbody>() != null)
                continue;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                continue;

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;
            mc.isTrigger = false;
        }
    }

    private static void EnsureDynamicPickupCollider(GameObject pickupRoot)
    {
        Collider existing = pickupRoot.GetComponentInChildren<Collider>();
        if (existing != null)
            return;

        MeshFilter mf = pickupRoot.GetComponentInChildren<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
            mc.isTrigger = false;
        }
    }
}
