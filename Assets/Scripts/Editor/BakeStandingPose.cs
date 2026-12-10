using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BakeStandingPose
{
    [MenuItem("Tools/Bake Standing Pose (Mom & Doctor)")]
    public static void BakeAll()
    {
        bool changed = false;
        changed |= BakePrefab(
            "Assets/Prefab/Mom.prefab",
            "Assets/Models/Mom.fbx",
            "Assets/Animations/MomIdle.controller",
            "MomModel"
        );
        changed |= BakePrefab(
            "Assets/Prefab/Doctor.prefab",
            "Assets/Models/Doctor.fbx",
            "Assets/Animations/DoctorIdle.controller",
            "DoctorModel"
        );

        if (changed)
            AssetDatabase.SaveAssets();
    }

    private static bool BakePrefab(string prefabPath, string fbxPath, string controllerPath, string modelChildName)
    {
        AnimationClip idleClip = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => c.name == "Idle" || c.name.EndsWith("|Idle"));

        if (idleClip == null)
        {
            Debug.LogWarning($"[BakeStandingPose] Could not find 'Idle' clip in '{fbxPath}'.");
            return false;
        }

        RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        if (root == null)
            return false;

        try
        {
            Transform modelTransform = root.transform.Find(modelChildName);
            GameObject target = modelTransform != null ? modelTransform.gameObject : root;

            // Sample the standing Idle clip at t=0 so the bones are permanently upright in Edit Mode.
            idleClip.SampleAnimation(target, 0f);

            Animator anim = target.GetComponent<Animator>();
            if (anim == null)
                anim = target.AddComponent<Animator>();

            anim.avatar = null;
            if (controller != null)
                anim.runtimeAnimatorController = controller;

            if (modelChildName == "MomModel")
                StyleMomHairAndSkirt(root, target);
            else if (modelChildName == "DoctorModel")
                AlignDoctorMask(root, target);

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Debug.Log($"[BakeStandingPose] Baked standing Idle pose into '{prefabPath}'.");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void StyleMomHairAndSkirt(GameObject root, GameObject modelRoot)
    {
        Material hairMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MomHair.mat");

        // Remove old hair/skirt placeholders so we can place cleanly aligned ones.
        string[] oldNames = { "SkirtFlare", "LongHairBack", "LongHairLeft", "LongHairRight", "HairCrown", "HairBangsLeft", "HairBangsRight", "HairBack", "HairSideLeft", "HairSideRight", "HairBun", "HairPonytail" };
        foreach (string n in oldNames)
        {
            Transform old = root.transform.Find(n);
            if (old != null)
                Object.DestroyImmediate(old.gameObject);
        }

        // Find actual head bounds from KidHead (or fallback to top of model bounds).
        Transform headT = modelRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "KidHead");
        Bounds headBounds;
        if (headT != null && headT.TryGetComponent(out Renderer headRend))
        {
            headBounds = headRend.bounds;
        }
        else
        {
            Bounds total = new Bounds(modelRoot.transform.position + Vector3.up * 1.4f, Vector3.one * 0.25f);
            foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true))
                total.Encapsulate(r.bounds);
            headBounds = new Bounds(new Vector3(total.center.x, total.max.y - 0.14f, total.center.z), new Vector3(0.24f, 0.26f, 0.24f));
        }

        Vector3 hc = root.transform.InverseTransformPoint(headBounds.center);
        float hw = Mathf.Max(0.20f, headBounds.size.x);
        float hh = Mathf.Max(0.22f, headBounds.size.y);
        float hd = Mathf.Max(0.20f, headBounds.size.z);

        // Neat hair bun + fuller ponytail at the back of her head (note: Unity Capsule height = 2 units).
        CreateHairPart(root.transform, "HairBun", PrimitiveType.Sphere, hairMat,
            hc + new Vector3(0f, hh * 0.10f, -hd * 0.54f),
            new Vector3(hw * 0.55f, hh * 0.50f, hd * 0.50f),
            Vector3.zero);

        CreateHairPart(root.transform, "HairPonytail", PrimitiveType.Capsule, hairMat,
            hc + new Vector3(0f, -hh * 0.28f, -hd * 0.60f),
            new Vector3(hw * 0.52f, hh * 0.45f, hd * 0.32f),
            new Vector3(14f, 0f, 0f));

        // Slim side strands framing the left and right sides of her face/neck.
        CreateHairPart(root.transform, "HairSideLeft", PrimitiveType.Capsule, hairMat,
            hc + new Vector3(-hw * 0.52f, -hh * 0.20f, -hd * 0.06f),
            new Vector3(hw * 0.22f, hh * 0.40f, hd * 0.24f),
            new Vector3(4f, 0f, 5f));

        CreateHairPart(root.transform, "HairSideRight", PrimitiveType.Capsule, hairMat,
            hc + new Vector3(hw * 0.52f, -hh * 0.20f, -hd * 0.06f),
            new Vector3(hw * 0.22f, hh * 0.40f, hd * 0.24f),
            new Vector3(4f, 0f, -5f));

        // Soft parted bangs on her upper forehead (kept above her eyes).
        CreateHairPart(root.transform, "HairBangsLeft", PrimitiveType.Sphere, hairMat,
            hc + new Vector3(-hw * 0.22f, hh * 0.34f, hd * 0.36f),
            new Vector3(hw * 0.42f, hh * 0.20f, hd * 0.28f),
            new Vector3(10f, -15f, 22f));

        CreateHairPart(root.transform, "HairBangsRight", PrimitiveType.Sphere, hairMat,
            hc + new Vector3(hw * 0.22f, hh * 0.34f, hd * 0.36f),
            new Vector3(hw * 0.42f, hh * 0.20f, hd * 0.28f),
            new Vector3(10f, 15f, -22f));
    }

    private static void CreateHairPart(Transform parent, string name, PrimitiveType primitive, Material mat, Vector3 localPos, Vector3 localScale, Vector3 localEuler)
    {
        GameObject go = GameObject.CreatePrimitive(primitive);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;

        Collider col = go.GetComponent<Collider>();
        if (col != null)
            Object.DestroyImmediate(col);

        if (mat != null && go.TryGetComponent(out Renderer rend))
            rend.sharedMaterial = mat;
    }

    private static void AlignDoctorMask(GameObject root, GameObject modelRoot)
    {
        Material maskMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/DoctorMask.mat");
        Material strapMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/DoctorCoat.mat");

        string[] oldParts = { "SurgicalMask", "MaskStrapLeft", "MaskStrapRight" };
        foreach (string p in oldParts)
        {
            Transform old = root.transform.Find(p);
            if (old != null)
                Object.DestroyImmediate(old.gameObject);
        }

        // Hide any separate nose mesh if the FBX has one.
        foreach (Transform t in modelRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.IndexOf("Nose", System.StringComparison.OrdinalIgnoreCase) >= 0)
                t.gameObject.SetActive(false);
        }

        Transform headT = modelRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "KidHead");
        Bounds headBounds;
        if (headT != null && headT.TryGetComponent(out Renderer headRend))
        {
            headBounds = headRend.bounds;
        }
        else
        {
            Bounds total = new Bounds(modelRoot.transform.position + Vector3.up * 1.4f, Vector3.one * 0.25f);
            foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true))
                total.Encapsulate(r.bounds);
            headBounds = new Bounds(new Vector3(total.center.x, total.max.y - 0.14f, total.center.z), new Vector3(0.24f, 0.26f, 0.24f));
        }

        Vector3 hc = root.transform.InverseTransformPoint(headBounds.center);
        float hw = Mathf.Max(0.20f, headBounds.size.x);
        float hh = Mathf.Max(0.22f, headBounds.size.y);
        float hd = Mathf.Max(0.20f, headBounds.size.z);

        // Thick enough & far enough forward so the nose on KidHead won't poke through.
        CreateHairPart(root.transform, "SurgicalMask", PrimitiveType.Cube, maskMat,
            hc + new Vector3(0f, -hh * 0.15f, hd * 0.48f),
            new Vector3(hw * 0.64f, hh * 0.32f, hd * 0.30f),
            Vector3.zero);

        // Ear straps linking both sides of the mask back to his ears.
        CreateHairPart(root.transform, "MaskStrapLeft", PrimitiveType.Cube, strapMat,
            hc + new Vector3(-hw * 0.36f, -hh * 0.12f, hd * 0.22f),
            new Vector3(hw * 0.03f, hh * 0.035f, hd * 0.52f),
            new Vector3(-6f, -12f, 0f));

        CreateHairPart(root.transform, "MaskStrapRight", PrimitiveType.Cube, strapMat,
            hc + new Vector3(hw * 0.36f, -hh * 0.12f, hd * 0.22f),
            new Vector3(hw * 0.03f, hh * 0.035f, hd * 0.52f),
            new Vector3(-6f, 12f, 0f));
    }
}
