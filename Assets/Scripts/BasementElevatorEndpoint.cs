using TMPro;
using UnityEngine;

// Created by HospitalBasementTravel when the basement is loaded.
// Controls the stationary copy of the elevator while the player is downstairs.
public class BasementElevatorEndpoint : MonoBehaviour
{
    private HospitalBasementTravel travel;
    private Transform cab;
    private Transform panel;
    private Transform[] doors;
    private Vector3[] closedPositions;
    private float doorProgress;
    private float doorTimer;
    private bool opening;
    private bool initialized;

    private const float SlideDistance = 0.48f;
    private const float DoorSpeed = 1.85f;
    private const float OpenSeconds = 9f;

    public Vector3 ArrivalPosition => cab.TransformPoint(new Vector3(0f, 0.05f, 0f));
    public Quaternion ArrivalRotation => Quaternion.LookRotation(-transform.forward, Vector3.up);

    public bool Initialize(HospitalBasementTravel controller)
    {
        travel = controller;
        cab = transform.Find("ElevatorCab");
        panel = transform.Find("Floor1_Landing/CallPanel_1F");
        doors = new Transform[]
        {
            transform.Find("Floor1_Landing/LandingDoor_1F_Left"),
            transform.Find("Floor1_Landing/LandingDoor_1F_Right"),
            transform.Find("ElevatorCab/Cab_DoorLeft"),
            transform.Find("ElevatorCab/Cab_DoorRight")
        };

        if (cab == null || panel == null)
            return false;

        closedPositions = new Vector3[doors.Length];
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) return false;
            closedPositions[i] = doors[i].localPosition;
        }

        // This copy does not use the old two-floor call triggers.
        foreach (ElevatorControlTrigger trigger in GetComponentsInChildren<ElevatorControlTrigger>(true))
            trigger.enabled = false;

        SetText("Floor1_Landing/FloorIndicatorText", "B");
        SetText("ElevatorCab/Cab_ControlPanel/Cab_FloorDisplayText", "B");
        HospitalElevator.ConfigureBasementPanel(cab);
        SetText("Floor1_Landing/CallPanel_1F/CallLabel", "CALL\n^");

        // Keep the small gap between the cab and corridor from causing a fall.
        GameObject threshold = new GameObject("BasementElevatorThreshold");
        threshold.transform.SetParent(transform, false);
        threshold.transform.localPosition = new Vector3(0f, -0.035f, -0.80f);
        BoxCollider bridge = threshold.AddComponent<BoxCollider>();
        bridge.size = new Vector3(0.98f, 0.07f, 0.30f);

        initialized = true;
        SetDoorsImmediately(false);
        return true;
    }

    public void SetDoorsImmediately(bool open)
    {
        if (!initialized)
            return;

        opening = open;
        doorProgress = open ? 1f : 0f;
        doorTimer = OpenSeconds;
        ApplyDoors();
    }

    private void SetText(string path, string text)
    {
        Transform target = transform.Find(path);
        if (target != null && target.TryGetComponent(out TMP_Text label))
            label.text = text;
    }

    private void ApplyDoors()
    {
        float offset = SlideDistance * Mathf.SmoothStep(0f, 1f, doorProgress);
        for (int i = 0; i < doors.Length; i++)
            doors[i].localPosition = closedPositions[i] +
                (i % 2 == 0 ? Vector3.left : Vector3.right) * offset;
    }

    private void Update()
    {
        if (!initialized || travel.IsTraveling || !travel.IsInBasement || Time.timeScale == 0f)
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm == null || !gm.CanInteractWithPuzzle || gm.Player == null)
            return;

        Vector3 local = cab.InverseTransformPoint(gm.Player.position);
        bool inside = Mathf.Abs(local.x) <= 0.96f && local.y >= -0.2f &&
            local.y <= 2.15f && local.z >= -0.68f && local.z <= 0.68f;
        bool inDoorway = Mathf.Abs(local.x) <= 0.66f &&
            local.y >= -0.2f && local.y <= 2.15f &&
            local.z >= -1f && local.z <= -0.48f;

        if (inDoorway && doorProgress > 0f)
        {
            opening = true;
            doorTimer = OpenSeconds;
        }
        else if (doorProgress >= 1f && opening)
        {
            doorTimer -= Time.deltaTime;
            if (doorTimer <= 0f) opening = false;
        }

        doorProgress = Mathf.MoveTowards(doorProgress, opening ? 1f : 0f,
            DoorSpeed * Time.deltaTime);
        ApplyDoors();

        if (inside)
        {
            int aimed = GetAimedButton(gm.Player);
            if (aimed == 3)
                gm.ShowPrompt("Press E to open or close doors");
            else if (aimed == 2)
                gm.ShowPrompt("Basement (B) - current floor");
            else
                gm.ShowPrompt("Press E or 1 to return to Floor 1");

            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                travel.TravelToFirstFloor();
            else if (Input.GetKeyDown(KeyCode.E))
            {
                if (aimed == 3)
                {
                    opening = !opening;
                    doorTimer = OpenSeconds;
                }
                else if (aimed == 2)
                {
                    opening = true;
                    doorTimer = OpenSeconds;
                }
                else
                    travel.TravelToFirstFloor();
            }
            return;
        }

        if (!NearCallPanel(gm.Player))
            return;

        gm.ShowPrompt(opening ? "Elevator open - step inside" : "Press E to open elevator (B)");
        if (Input.GetKeyDown(KeyCode.E))
        {
            opening = true;
            doorTimer = OpenSeconds;
        }
    }

    private bool NearCallPanel(Transform player)
    {
        Vector3 local = panel.InverseTransformPoint(player.position);
        if (local.z > 0.25f || Mathf.Abs(local.y + 0.5f) > 1.25f)
            return false;

        Vector3 target = panel.TransformPoint(new Vector3(0f, 0f, -0.08f));
        Vector3 delta = target - player.position;
        delta.y = 0f;
        if (delta.magnitude > 2.1f)
            return false;

        return !Physics.Linecast(player.position + Vector3.up * 0.75f,
            target, ~(1 << player.gameObject.layer), QueryTriggerInteraction.Ignore);
    }

    private int GetAimedButton(Transform player)
    {
        Camera cam = player.GetComponentInChildren<Camera>();
        if (cam == null)
            return 0;

        float range = Vector3.Distance(cam.transform.position, player.position + Vector3.up * 0.7f) + 1.9f;
        if (Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit,
            range, ~(1 << player.gameObject.layer), QueryTriggerInteraction.Collide))
        {
            if (hit.collider.name == "CabButton_1F") return 1;
            if (hit.collider.name == "CabButton_2F") return 2;
            if (hit.collider.name == "CabButton_Doors") return 3;
        }

        return 0;
    }
}
