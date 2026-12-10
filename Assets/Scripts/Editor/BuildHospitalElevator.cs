using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds or rebuilds the central hospital elevator between the West and East staircases,
/// linking the 1st floor (1F) and 2nd floor (2F) in Hospital.unity.
/// </summary>
public static class BuildHospitalElevator
{
    private const string RootName = "HospitalElevator";
    private const string MatFolder = "Assets/Materials/Elevator/";

    // Exact world coordinates between West (-5.04) and East (+4.10) staircases in Hospital.unity.
    private static readonly Vector3 ElevatorWorldPos = new Vector3(-0.483f, 4.1727f, 4.905f);
    private const float Floor2OffsetY = 2.5045f;
    private const float CabFloor1LocalY = 0.012f;
    private const float CabFloor2LocalY = 2.512f;
    private const float ShaftHeight = 4.99f;
    private const float DoorSlideDistance = 0.48f;

    [MenuItem("Tools/Hospital/Build Central Elevator")]
    public static void BuildInActiveScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
        {
            Debug.LogError("[BuildHospitalElevator] No valid active scene.");
            return;
        }

        // Remove previous instance if rebuilding.
        GameObject existing = GameObject.Find(RootName);
        if (existing != null)
            Undo.DestroyObjectImmediate(existing);

        Material matShaftWall = LoadMat("ElevatorShaftWall");
        Material matSteel = LoadMat("ElevatorBrushedSteel");
        Material matDark = LoadMat("ElevatorDarkTrim");
        Material matCabFloor = LoadMat("ElevatorCabFloor");
        Material matCabWall = LoadMat("ElevatorCabWall");
        Material matCeilingLight = LoadMat("ElevatorCeilingLight");
        Material matDisplayGlass = LoadMat("ElevatorDisplayGlass");
        Material matButton = LoadMat("ElevatorButton");

        // Disable 2F floor tile blocking the elevator shaft and capture its Ground-material.
        Material groundMat = null;
        GameObject blockingTile = FindSceneObjectByName("Ground-material (71)");
        if (blockingTile != null)
        {
            MeshRenderer mr = blockingTile.GetComponent<MeshRenderer>();
            if (mr != null) groundMat = mr.sharedMaterial;
            Undo.RecordObject(blockingTile, "Disable 2F shaft floor tile");
            blockingTile.SetActive(false);
        }

        // Reposition ceiling_light (18) slightly south of the shaft so it illuminates the 2F elevator lobby.
        GameObject centerLight = FindSceneObjectByName("ceiling_light (18)");
        if (centerLight != null)
        {
            Undo.RecordObject(centerLight.transform, "Reposition 2F center ceiling light");
            centerLight.transform.position = new Vector3(-0.483f, 9.119f, 3.00f);
        }

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Central Elevator");
        root.transform.position = ElevatorWorldPos;
        root.transform.rotation = Quaternion.identity;

        HospitalElevator elevator = root.AddComponent<HospitalElevator>();

        // Exclude shaft interior from Monster NavMesh baking without blocking physics.
        GameObject navBlocker = new GameObject("ShaftNavExcluder");
        navBlocker.transform.SetParent(root.transform, false);
        navBlocker.transform.localPosition = new Vector3(0f, ShaftHeight * 0.5f, 0f);
        NavMeshModifierVolume navVol = navBlocker.AddComponent<NavMeshModifierVolume>();
        navVol.size = new Vector3(2.04f, ShaftHeight, 1.48f);
        navVol.center = Vector3.zero;
        navVol.area = 1; // Not Walkable

        // 2F north walkway floor patch behind the elevator shaft (world Z = 5.750 .. 6.897).
        if (groundMat != null)
        {
            GameObject patch = CreateBox("LandingPatch_2F_North", root.transform,
                new Vector3(0f, Floor2OffsetY - 0.0114f, 1.4185f),
                new Vector3(2.295f, 0.0228f, 1.147f),
                groundMat, true);
            patch.isStatic = false;
        }

        BuildShaftStructure(root.transform, matShaftWall, matSteel, matDark);

        Transform f1Left, f1Right, f2Left, f2Right;
        TMP_Text f1Disp, f2Disp;
        Renderer f1BtnRend, f2BtnRend;

        BuildFloorLanding(root.transform, 1, 0f, matSteel, matDark, matDisplayGlass, matButton, elevator,
            out f1Left, out f1Right, out f1Disp, out f1BtnRend);
        BuildFloorLanding(root.transform, 2, Floor2OffsetY, matSteel, matDark, matDisplayGlass, matButton, elevator,
            out f2Left, out f2Right, out f2Disp, out f2BtnRend);

        Transform cab, cabLeft, cabRight;
        TMP_Text cabDisp;
        Renderer cabBtn1Rend, cabBtn2Rend, cabBtnDoorRend;
        Collider cabBtn1Col, cabBtn2Col, cabBtnDoorCol;
        Light emergencyLight;

        BuildCab(root.transform, matCabFloor, matCabWall, matSteel, matDark, matCeilingLight, matDisplayGlass, matButton,
            out cab, out cabLeft, out cabRight, out cabDisp,
            out cabBtn1Rend, out cabBtn2Rend, out cabBtnDoorRend,
            out cabBtn1Col, out cabBtn2Col, out cabBtnDoorCol,
            out emergencyLight);

        WireElevatorSerializedFields(elevator, cab,
            cabLeft, cabRight, f1Left, f1Right, f2Left, f2Right,
            f1Disp, f2Disp, cabDisp,
            f1BtnRend, f2BtnRend, cabBtn1Rend, cabBtn2Rend, cabBtnDoorRend,
            cabBtn1Col, cabBtn2Col, cabBtnDoorCol,
            emergencyLight);

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        Debug.Log("[BuildHospitalElevator] Built central elevator linking 1F and 2F between the staircases.");
    }

    private static void BuildShaftStructure(Transform root, Material matWall, Material matSteel, Material matDark)
    {
        Transform shaft = new GameObject("Shaft").transform;
        shaft.SetParent(root, false);

        float midY = ShaftHeight * 0.5f - 0.02f;
        CreateBox("ShaftWall_Left", shaft, new Vector3(-1.09f, midY, 0f), new Vector3(0.10f, ShaftHeight, 1.69f), matWall, true);
        CreateBox("ShaftWall_Right", shaft, new Vector3(1.09f, midY, 0f), new Vector3(0.10f, ShaftHeight, 1.69f), matWall, true);
        CreateBox("ShaftWall_Back", shaft, new Vector3(0f, midY, 0.795f), new Vector3(2.08f, ShaftHeight, 0.10f), matWall, true);
        CreateBox("Shaft_TopCap", shaft, new Vector3(0f, 4.95f, 0f), new Vector3(2.28f, 0.04f, 1.69f), matWall, true);

        // Front side pillars (leaving door pocket space behind z = -0.805).
        CreateBox("ShaftFront_LeftPillar", shaft, new Vector3(-0.82f, midY, -0.825f), new Vector3(0.64f, ShaftHeight, 0.04f), matWall, true);
        CreateBox("ShaftFront_RightPillar", shaft, new Vector3(0.82f, midY, -0.825f), new Vector3(0.64f, ShaftHeight, 0.04f), matWall, true);
        CreateBox("ShaftFront_LeftPocketInner", shaft, new Vector3(-0.79f, midY, -0.745f), new Vector3(0.50f, ShaftHeight, 0.015f), matDark, true);
        CreateBox("ShaftFront_RightPocketInner", shaft, new Vector3(0.79f, midY, -0.745f), new Vector3(0.50f, ShaftHeight, 0.015f), matDark, true);

        // Door headers between 1F/2F and 2F/ceiling.
        CreateBox("ShaftFront_Header1F", shaft, new Vector3(0f, 2.302f, -0.795f), new Vector3(1.00f, 0.405f, 0.10f), matWall, true);
        CreateBox("ShaftFront_Header2F", shaft, new Vector3(0f, 4.787f, -0.795f), new Vector3(1.00f, 0.366f, 0.10f), matWall, true);

        // Corner trim pilasters.
        CreateBox("ShaftTrim_CornerL", shaft, new Vector3(-1.125f, midY, -0.840f), new Vector3(0.03f, ShaftHeight, 0.03f), matSteel, false);
        CreateBox("ShaftTrim_CornerR", shaft, new Vector3(1.125f, midY, -0.840f), new Vector3(0.03f, ShaftHeight, 0.03f), matSteel, false);
    }

    private static void BuildFloorLanding(
        Transform root,
        int floorNumber,
        float baseY,
        Material matSteel,
        Material matDark,
        Material matDisplayGlass,
        Material matButton,
        HospitalElevator elevator,
        out Transform leftDoor,
        out Transform rightDoor,
        out TMP_Text displayText,
        out Renderer callBtnRenderer)
    {
        Transform floorGroup = new GameObject($"Floor{floorNumber}_Landing").transform;
        floorGroup.SetParent(root, false);
        floorGroup.localPosition = new Vector3(0f, baseY, 0f);

        // Brushed steel doorway frame and floor sill (stops at z = -0.736 to clear moving cab floor at -0.73).
        CreateBox("DoorFrame_Left", floorGroup, new Vector3(-0.525f, 1.055f, -0.828f), new Vector3(0.05f, 2.11f, 0.048f), matSteel, true);
        CreateBox("DoorFrame_Right", floorGroup, new Vector3(0.525f, 1.055f, -0.828f), new Vector3(0.05f, 2.11f, 0.048f), matSteel, true);
        CreateBox("DoorFrame_Top", floorGroup, new Vector3(0f, 2.125f, -0.828f), new Vector3(1.10f, 0.05f, 0.048f), matSteel, true);
        CreateBox("DoorSill", floorGroup, new Vector3(0f, 0.006f, -0.793f), new Vector3(1.04f, 0.012f, 0.114f), matSteel, true);

        // Bi-parting landing doors.
        GameObject leftObj = CreateBox($"LandingDoor_{floorNumber}F_Left", floorGroup,
            new Vector3(-0.252f, 1.055f, -0.775f), new Vector3(0.506f, 2.09f, 0.028f), matSteel, true);
        CreateBox("SeamTrim", leftObj.transform, new Vector3(0.485f, 0f, -0.51f), new Vector3(0.03f, 0.99f, 0.08f), matDark, false);

        GameObject rightObj = CreateBox($"LandingDoor_{floorNumber}F_Right", floorGroup,
            new Vector3(0.252f, 1.055f, -0.775f), new Vector3(0.506f, 2.09f, 0.028f), matSteel, true);
        CreateBox("SeamTrim", rightObj.transform, new Vector3(-0.485f, 0f, -0.51f), new Vector3(0.03f, 0.99f, 0.08f), matDark, false);

        leftDoor = leftObj.transform;
        rightDoor = rightObj.transform;

        // Overhead floor indicator & ELEVATOR plaque.
        CreateBox("DisplayBezel", floorGroup, new Vector3(0f, 2.285f, -0.852f), new Vector3(0.76f, 0.22f, 0.022f), matDark, false);
        CreateBox("DisplayScreen", floorGroup, new Vector3(0f, 2.25f, -0.862f), new Vector3(0.28f, 0.11f, 0.008f), matDisplayGlass, false);

        CreateWorldText("PlaqueLabel", floorGroup,
            new Vector3(0f, 2.345f, -0.866f), Quaternion.identity,
            new Vector2(0.72f, 0.07f), "ELEVATOR", 0.52f, new Color(0.78f, 0.86f, 0.88f, 1f));

        displayText = CreateWorldText("FloorIndicatorText", floorGroup,
            new Vector3(0f, 2.25f, -0.869f), Quaternion.identity,
            new Vector2(0.28f, 0.11f), $"{floorNumber}F", 0.85f, new Color(0.98f, 0.74f, 0.24f, 1f));

        // Exterior call button panel on right jamb.
        GameObject callPanel = new GameObject($"CallPanel_{floorNumber}F");
        callPanel.transform.SetParent(floorGroup, false);
        callPanel.transform.localPosition = new Vector3(0.74f, 0.90f, -0.855f);

        CreateBox("CallBox", callPanel.transform, Vector3.zero, new Vector3(0.16f, 0.24f, 0.022f), matSteel, false);
        CreateBox("CallFaceplate", callPanel.transform, new Vector3(0f, 0f, -0.012f), new Vector3(0.12f, 0.20f, 0.008f), matDark, false);
        GameObject btnObj = CreateBox("CallButton", callPanel.transform, new Vector3(0f, -0.025f, -0.019f), new Vector3(0.062f, 0.062f, 0.016f), matButton, false);
        callBtnRenderer = btnObj.GetComponent<Renderer>();

        string arrowIcon = floorNumber == 1 ? "^" : "v";
        CreateWorldText("CallLabel", callPanel.transform,
            new Vector3(0f, 0.048f, -0.019f), Quaternion.identity,
            new Vector2(0.11f, 0.06f), $"CALL\n{arrowIcon}", 0.24f, new Color(0.86f, 0.92f, 0.94f, 1f));

        ElevatorControlTrigger trig = callPanel.AddComponent<ElevatorControlTrigger>();
        SerializedObject trigSo = new SerializedObject(trig);
        trigSo.FindProperty("elevator").objectReferenceValue = elevator;
        trigSo.FindProperty("floorNumber").intValue = floorNumber;
        trigSo.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildCab(
        Transform root,
        Material matCabFloor,
        Material matCabWall,
        Material matSteel,
        Material matDark,
        Material matCeilingLight,
        Material matDisplayGlass,
        Material matButton,
        out Transform cabTransform,
        out Transform cabLeftDoor,
        out Transform cabRightDoor,
        out TMP_Text cabDisplayText,
        out Renderer btn1Renderer,
        out Renderer btn2Renderer,
        out Renderer btnDoorRenderer,
        out Collider btn1Collider,
        out Collider btn2Collider,
        out Collider btnDoorCollider,
        out Light emergencyLight)
    {
        GameObject cabObj = new GameObject("ElevatorCab");
        cabObj.transform.SetParent(root, false);
        cabObj.transform.localPosition = new Vector3(0f, CabFloor1LocalY, 0f);
        cabTransform = cabObj.transform;

        // Main structural floor, walls, ceiling (side walls leave door pocket space at z = [-0.69, -0.66]).
        CreateBox("Cab_Floor", cabTransform, new Vector3(0f, -0.03f, 0f), new Vector3(2.02f, 0.06f, 1.46f), matCabFloor, true);
        CreateBox("Cab_WallLeft", cabTransform, new Vector3(-0.99f, 1.08f, 0.035f), new Vector3(0.04f, 2.16f, 1.39f), matCabWall, true);
        CreateBox("Cab_WallRight", cabTransform, new Vector3(0.99f, 1.08f, 0.035f), new Vector3(0.04f, 2.16f, 1.39f), matCabWall, true);
        CreateBox("Cab_WallBack", cabTransform, new Vector3(0f, 1.08f, 0.71f), new Vector3(1.94f, 2.16f, 0.04f), matCabWall, true);
        CreateBox("Cab_Roof", cabTransform, new Vector3(0f, 2.19f, 0f), new Vector3(2.02f, 0.06f, 1.46f), matCabWall, true);

        // Front return walls & header framing the 1.00m doorway.
        CreateBox("Cab_FrontReturnLeft", cabTransform, new Vector3(-0.755f, 1.08f, -0.71f), new Vector3(0.51f, 2.16f, 0.04f), matSteel, true);
        CreateBox("Cab_FrontReturnRight", cabTransform, new Vector3(0.755f, 1.08f, -0.71f), new Vector3(0.51f, 2.16f, 0.04f), matSteel, true);
        CreateBox("Cab_FrontHeader", cabTransform, new Vector3(0f, 2.13f, -0.71f), new Vector3(1.00f, 0.06f, 0.04f), matSteel, true);

        // Interior handrails & kickplates (right handrail shortened for control panel).
        CreateBox("Cab_HandrailBack", cabTransform, new Vector3(0f, 0.72f, 0.655f), new Vector3(1.76f, 0.035f, 0.035f), matSteel, false);
        CreateBox("Cab_HandrailLeft", cabTransform, new Vector3(-0.935f, 0.72f, 0.03f), new Vector3(0.035f, 0.035f, 1.18f), matSteel, false);
        CreateBox("Cab_HandrailRight", cabTransform, new Vector3(0.935f, 0.72f, 0.18f), new Vector3(0.035f, 0.035f, 0.88f), matSteel, false);
        CreateBox("Cab_BaseboardBack", cabTransform, new Vector3(0f, 0.09f, 0.688f), new Vector3(1.93f, 0.18f, 0.01f), matSteel, false);
        CreateBox("Cab_BaseboardLeft", cabTransform, new Vector3(-0.968f, 0.09f, 0.035f), new Vector3(0.01f, 0.18f, 1.38f), matSteel, false);
        CreateBox("Cab_BaseboardRight", cabTransform, new Vector3(0.968f, 0.09f, 0.035f), new Vector3(0.01f, 0.18f, 1.38f), matSteel, false);

        // Emissive ceiling fixture + emergency PointLight.
        CreateBox("Cab_CeilingLightFrame", cabTransform, new Vector3(0f, 2.156f, 0f), new Vector3(1.16f, 0.016f, 0.70f), matDark, false);
        CreateBox("Cab_CeilingLightPanel", cabTransform, new Vector3(0f, 2.152f, 0f), new Vector3(1.08f, 0.014f, 0.62f), matCeilingLight, false);

        GameObject lightObj = new GameObject("Cab_EmergencyLight");
        lightObj.transform.SetParent(cabTransform, false);
        lightObj.transform.localPosition = new Vector3(0f, 2.02f, 0f);
        emergencyLight = lightObj.AddComponent<Light>();
        emergencyLight.type = LightType.Point;
        emergencyLight.range = 4.2f;
        emergencyLight.intensity = 0.45f;
        emergencyLight.color = new Color(0.90f, 0.96f, 0.94f);

        // Synchronized inner cab doors.
        GameObject leftDoorObj = CreateBox("Cab_DoorLeft", cabTransform,
            new Vector3(-0.252f, 1.05f, -0.68f), new Vector3(0.506f, 2.09f, 0.020f), matSteel, true);
        CreateBox("SeamTrim", leftDoorObj.transform, new Vector3(0.485f, 0f, 0.51f), new Vector3(0.03f, 0.99f, 0.08f), matDark, false);

        GameObject rightDoorObj = CreateBox("Cab_DoorRight", cabTransform,
            new Vector3(0.252f, 1.05f, -0.68f), new Vector3(0.506f, 2.09f, 0.020f), matSteel, true);
        CreateBox("SeamTrim", rightDoorObj.transform, new Vector3(-0.485f, 0f, 0.51f), new Vector3(0.03f, 0.99f, 0.08f), matDark, false);

        cabLeftDoor = leftDoorObj.transform;
        cabRightDoor = rightDoorObj.transform;

        // Interior control panel mounted on right cab wall near doorway (facing -X inside cab).
        Transform panel = new GameObject("Cab_ControlPanel").transform;
        panel.SetParent(cabTransform, false);
        panel.localPosition = new Vector3(0.959f, 0.92f, -0.46f);
        panel.localRotation = Quaternion.Euler(0f, 90f, 0f);

        CreateBox("PanelBacking", panel, Vector3.zero, new Vector3(0.22f, 0.46f, 0.022f), matDark, false);
        CreateBox("PanelDisplayScreen", panel, new Vector3(0f, 0.145f, -0.011f), new Vector3(0.16f, 0.09f, 0.008f), matDisplayGlass, false);

        cabDisplayText = CreateWorldText("Cab_FloorDisplayText", panel,
            new Vector3(0f, 0.145f, -0.018f), Quaternion.identity,
            new Vector2(0.16f, 0.09f), "1F", 0.65f, new Color(0.98f, 0.74f, 0.24f, 1f));

        // Button 2
        GameObject b2 = CreateBox("CabButton_2F", panel, new Vector3(0f, 0.035f, -0.014f), new Vector3(0.068f, 0.062f, 0.018f), matButton, true);
        b2.GetComponent<Collider>().isTrigger = true;
        btn2Renderer = b2.GetComponent<Renderer>();
        btn2Collider = b2.GetComponent<Collider>();
        CreateWorldText("Label2", panel, new Vector3(0f, 0.035f, -0.025f), Quaternion.identity,
            new Vector2(0.06f, 0.055f), "2", 0.36f, Color.white);

        // Button 1
        GameObject b1 = CreateBox("CabButton_1F", panel, new Vector3(0f, -0.055f, -0.014f), new Vector3(0.068f, 0.062f, 0.018f), matButton, true);
        b1.GetComponent<Collider>().isTrigger = true;
        btn1Renderer = b1.GetComponent<Renderer>();
        btn1Collider = b1.GetComponent<Collider>();
        CreateWorldText("Label1", panel, new Vector3(0f, -0.055f, -0.025f), Quaternion.identity,
            new Vector2(0.06f, 0.055f), "1", 0.36f, Color.white);

        // Door Open/Close button
        GameObject bDoor = CreateBox("CabButton_Doors", panel, new Vector3(0f, -0.145f, -0.014f), new Vector3(0.068f, 0.050f, 0.018f), matButton, true);
        bDoor.GetComponent<Collider>().isTrigger = true;
        btnDoorRenderer = bDoor.GetComponent<Renderer>();
        btnDoorCollider = bDoor.GetComponent<Collider>();
        CreateWorldText("LabelDoor", panel, new Vector3(0f, -0.145f, -0.025f), Quaternion.identity,
            new Vector2(0.065f, 0.045f), "< >", 0.28f, Color.white);
    }

    private static void WireElevatorSerializedFields(
        HospitalElevator elevator,
        Transform cab,
        Transform cabLeft,
        Transform cabRight,
        Transform f1Left,
        Transform f1Right,
        Transform f2Left,
        Transform f2Right,
        TMP_Text f1Disp,
        TMP_Text f2Disp,
        TMP_Text cabDisp,
        Renderer f1BtnRend,
        Renderer f2BtnRend,
        Renderer cabBtn1Rend,
        Renderer cabBtn2Rend,
        Renderer cabBtnDoorRend,
        Collider cabBtn1Col,
        Collider cabBtn2Col,
        Collider cabBtnDoorCol,
        Light emergencyLight)
    {
        SerializedObject so = new SerializedObject(elevator);
        so.FindProperty("cabTransform").objectReferenceValue = cab;
        so.FindProperty("floor1CabLocalY").floatValue = CabFloor1LocalY;
        so.FindProperty("floor2CabLocalY").floatValue = CabFloor2LocalY;
        so.FindProperty("startingFloor").intValue = 1;
        so.FindProperty("doorSlideDistance").floatValue = DoorSlideDistance;
        so.FindProperty("cabLeftDoor").objectReferenceValue = cabLeft;
        so.FindProperty("cabRightDoor").objectReferenceValue = cabRight;
        so.FindProperty("floor1LeftDoor").objectReferenceValue = f1Left;
        so.FindProperty("floor1RightDoor").objectReferenceValue = f1Right;
        so.FindProperty("floor2LeftDoor").objectReferenceValue = f2Left;
        so.FindProperty("floor2RightDoor").objectReferenceValue = f2Right;
        so.FindProperty("floor1Display").objectReferenceValue = f1Disp;
        so.FindProperty("floor2Display").objectReferenceValue = f2Disp;
        so.FindProperty("cabDisplay").objectReferenceValue = cabDisp;
        so.FindProperty("call1FButtonRenderer").objectReferenceValue = f1BtnRend;
        so.FindProperty("call2FButtonRenderer").objectReferenceValue = f2BtnRend;
        so.FindProperty("cabBtn1Renderer").objectReferenceValue = cabBtn1Rend;
        so.FindProperty("cabBtn2Renderer").objectReferenceValue = cabBtn2Rend;
        so.FindProperty("cabBtnDoorRenderer").objectReferenceValue = cabBtnDoorRend;
        so.FindProperty("interiorButton1Collider").objectReferenceValue = cabBtn1Col;
        so.FindProperty("interiorButton2Collider").objectReferenceValue = cabBtn2Col;
        so.FindProperty("interiorButtonDoorCollider").objectReferenceValue = cabBtnDoorCol;
        so.FindProperty("emergencyLight").objectReferenceValue = emergencyLight;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool withCollider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (mat != null)
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!withCollider)
            Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    private static TMP_Text CreateWorldText(
        string name,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Vector2 sizeDelta,
        string text,
        float fontSize,
        Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;

        RectTransform rt = go.AddComponent<RectTransform>();
        rt.sizeDelta = sizeDelta;

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static GameObject FindSceneObjectByName(string objectName)
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName)
                return t.gameObject;
        }
        return null;
    }

    private static Material LoadMat(string name)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + name + ".mat");
        if (mat == null)
            Debug.LogWarning($"[BuildHospitalElevator] Missing material at {MatFolder}{name}.mat");
        return mat;
    }
}
