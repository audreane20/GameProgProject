using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Controls a two-floor hospital elevator linking 1F and 2F, including synchronized
/// bi-parting landing/cab doors, smooth CharacterController passenger transport,
/// doorway obstruction safety, floor indicator displays, button glow, and procedural audio.
/// </summary>
[DefaultExecutionOrder(-50)]
public class HospitalElevator : MonoBehaviour
{
    public enum DoorState
    {
        Closed,
        Opening,
        Open,
        Closing
    }

    public enum TravelState
    {
        Idle,
        Moving
    }

    [Header("Floors & Cab")]
    [SerializeField] private Transform cabTransform;
    [SerializeField] private float floor1CabLocalY = 0.012f;
    [SerializeField] private float floor2CabLocalY = 2.512f;
    [SerializeField] private int startingFloor = 1;

    [Header("Motion & Timing")]
    [SerializeField] private float travelSpeed = 1.45f;
    [SerializeField] private float doorSpeed = 1.85f;
    [SerializeField] private float doorSlideDistance = 0.54f;
    [SerializeField] private float autoCloseDelay = 9f;

    [Header("Cab Interior Bounds (Local to Cab)")]
    [SerializeField] private Vector3 cabInteriorMin = new Vector3(-0.96f, -0.20f, -0.68f);
    [SerializeField] private Vector3 cabInteriorMax = new Vector3(0.96f, 2.15f, 0.68f);
    [SerializeField] private float doorwayHalfWidth = 0.66f;
    [SerializeField] private float doorwayMinLocalZ = -1.00f;
    [SerializeField] private float doorwayMaxLocalZ = -0.48f;

    [Header("Synchronized Doors")]
    [SerializeField] private Transform cabLeftDoor;
    [SerializeField] private Transform cabRightDoor;
    [SerializeField] private Transform floor1LeftDoor;
    [SerializeField] private Transform floor1RightDoor;
    [SerializeField] private Transform floor2LeftDoor;
    [SerializeField] private Transform floor2RightDoor;

    [Header("Displays & Indicators")]
    [SerializeField] private TMP_Text floor1Display;
    [SerializeField] private TMP_Text floor2Display;
    [SerializeField] private TMP_Text cabDisplay;
    [SerializeField] private Renderer call1FButtonRenderer;
    [SerializeField] private Renderer call2FButtonRenderer;
    [SerializeField] private Renderer cabBtn1Renderer;
    [SerializeField] private Renderer cabBtn2Renderer;
    [SerializeField] private Renderer cabBtnDoorRenderer;
    [SerializeField] private Light emergencyLight;
    [SerializeField] private float emergencyLightIntensity = 0.45f;

    [Header("Interaction")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField] private float panelAimDistance = 1.9f;
    [SerializeField] private Collider interiorButton1Collider;
    [SerializeField] private Collider interiorButton2Collider;
    [SerializeField] private Collider interiorButtonDoorCollider;

    [Header("Audio (Optional — generated procedurally if left empty)")]
    [SerializeField] private AudioClip arrivalChimeClip;
    [SerializeField] private AudioClip buttonClickClip;
    [SerializeField] private AudioClip doorSlideClip;
    [SerializeField] private AudioClip motorLoopClip;
    [SerializeField, Range(0f, 1f)] private float audioVolume = 0.65f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private static readonly Color BtnStandbyBase = new Color(0.24f, 0.34f, 0.36f, 1f);
    private static readonly Color BtnStandbyEmission = new Color(0.10f, 0.25f, 0.30f, 1f);
    private static readonly Color BtnActiveBase = new Color(0.95f, 0.68f, 0.20f, 1f);
    private static readonly Color BtnActiveEmission = new Color(1.60f, 0.95f, 0.18f, 1f);
    private static readonly Color BtnCurrentFloorBase = new Color(0.26f, 0.65f, 0.45f, 1f);
    private static readonly Color BtnCurrentFloorEmission = new Color(0.16f, 0.55f, 0.32f, 1f);

    private readonly List<ElevatorControlTrigger> exteriorTriggers = new List<ElevatorControlTrigger>();
    private HospitalBasementTravel basementTravel;

    private int currentFloor = 1;
    private int targetFloor = 1;
    private int queuedFloor = 0;

    private DoorState doorState = DoorState.Closed;
    private TravelState travelState = TravelState.Idle;

    private float doorProgress;
    private float doorOpenTimer;
    private float travelT;
    private float travelStartY;
    private float travelEndY;
    private float travelDuration;

    private Vector3 cabLeftClosedLocalPos;
    private Vector3 cabRightClosedLocalPos;
    private Vector3 f1LeftClosedLocalPos;
    private Vector3 f1RightClosedLocalPos;
    private Vector3 f2LeftClosedLocalPos;
    private Vector3 f2RightClosedLocalPos;

    private AudioSource sfxSource;
    private AudioSource motorSource;
    private AudioClip runtimeChime;
    private AudioClip runtimeButton;
    private AudioClip runtimeDoorSlide;
    private AudioClip runtimeMotor;

    private MaterialPropertyBlock propBlock;

    private Transform cachedPlayer;
    private CharacterController cachedPlayerCC;
    private Camera cachedPlayerCam;

    private string fallbackPromptText;
    private int fallbackPromptFrame = -1;

    public int CurrentFloor => currentFloor;
    public int TargetFloor => targetFloor;
    public DoorState CurrentDoorState => doorState;
    public TravelState CurrentTravelState => travelState;
    public float Floor1WorldY => transform.TransformPoint(new Vector3(0f, floor1CabLocalY, 0f)).y;
    public float Floor2WorldY => transform.TransformPoint(new Vector3(0f, floor2CabLocalY, 0f)).y;

    private void Awake()
    {
        propBlock = new MaterialPropertyBlock();

        basementTravel = GetComponent<HospitalBasementTravel>();
        currentFloor = basementTravel != null ? 1 : Mathf.Clamp(startingFloor, 1, 2);
        targetFloor = currentFloor;

        if (basementTravel != null)
            ConfigureBasementPanel(cabTransform);

        if (cabTransform != null)
        {
            Vector3 lp = cabTransform.localPosition;
            lp.y = GetFloorLocalY(currentFloor);
            cabTransform.localPosition = lp;
        }

        CacheClosedDoorPositions();
        ApplyDoorPositions(0f);
        SetupAudio();
        RefreshDisplays();
        RefreshButtonVisuals();
    }

    private void CacheClosedDoorPositions()
    {
        if (cabLeftDoor != null) cabLeftClosedLocalPos = cabLeftDoor.localPosition;
        if (cabRightDoor != null) cabRightClosedLocalPos = cabRightDoor.localPosition;
        if (floor1LeftDoor != null) f1LeftClosedLocalPos = floor1LeftDoor.localPosition;
        if (floor1RightDoor != null) f1RightClosedLocalPos = floor1RightDoor.localPosition;
        if (floor2LeftDoor != null) f2LeftClosedLocalPos = floor2LeftDoor.localPosition;
        if (floor2RightDoor != null) f2RightClosedLocalPos = floor2RightDoor.localPosition;
    }

    private void SetupAudio()
    {
        if (cabTransform != null)
        {
            sfxSource = cabTransform.gameObject.GetComponent<AudioSource>();
            if (sfxSource == null)
                sfxSource = cabTransform.gameObject.AddComponent<AudioSource>();
        }
        else
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
        }

        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 1f;
        sfxSource.rolloffMode = AudioRolloffMode.Linear;
        sfxSource.minDistance = 2.5f;
        sfxSource.maxDistance = 18f;

        GameObject motorObj = new GameObject("ElevatorMotorAudio");
        motorObj.transform.SetParent(cabTransform != null ? cabTransform : transform, false);
        motorSource = motorObj.AddComponent<AudioSource>();
        motorSource.playOnAwake = false;
        motorSource.loop = true;
        motorSource.spatialBlend = 1f;
        motorSource.rolloffMode = AudioRolloffMode.Linear;
        motorSource.minDistance = 2f;
        motorSource.maxDistance = 14f;

        runtimeChime = arrivalChimeClip != null ? arrivalChimeClip : BuildChimeClip();
        runtimeButton = buttonClickClip != null ? buttonClickClip : BuildButtonClip();
        runtimeDoorSlide = doorSlideClip != null ? doorSlideClip : BuildDoorSlideClip();
        runtimeMotor = motorLoopClip != null ? motorLoopClip : BuildMotorLoopClip();

        motorSource.clip = runtimeMotor;
    }

    internal void RegisterTrigger(ElevatorControlTrigger trigger)
    {
        if (trigger != null && !exteriorTriggers.Contains(trigger))
            exteriorTriggers.Add(trigger);
    }

    internal void UnregisterTrigger(ElevatorControlTrigger trigger)
    {
        exteriorTriggers.Remove(trigger);
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
        {
            if (motorSource != null && motorSource.isPlaying)
                motorSource.Pause();
            return;
        }

        if (motorSource != null && travelState == TravelState.Moving && !motorSource.isPlaying)
            motorSource.UnPause();

        UpdateEmergencyLight();
        UpdateElevatorSimulation(Time.deltaTime);
        HandlePlayerInteraction();
    }

    private void UpdateEmergencyLight()
    {
        if (emergencyLight == null)
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;
        bool introFinished = gm == null || gm.CanInteractWithPuzzle;
        if (introFinished && emergencyLight.intensity < emergencyLightIntensity * 0.8f)
            emergencyLight.intensity = Mathf.MoveTowards(emergencyLight.intensity, emergencyLightIntensity, Time.deltaTime * 0.9f);
    }

    private void UpdateElevatorSimulation(float dt)
    {
        if (travelState == TravelState.Moving)
        {
            travelT = Mathf.Clamp01(travelT + dt / Mathf.Max(0.1f, travelDuration));
            float smooth = Mathf.SmoothStep(0f, 1f, travelT);
            float newLocalY = Mathf.Lerp(travelStartY, travelEndY, smooth);

            MoveCabAndCarryPlayer(newLocalY);

            int displayFloor = smooth < 0.5f ? currentFloor : targetFloor;
            if (displayFloor != currentFloor && smooth >= 0.5f)
            {
                currentFloor = targetFloor;
                RefreshDisplays();
            }

            if (travelT >= 1f)
            {
                currentFloor = targetFloor;
                travelState = TravelState.Idle;
                StopMotorSound();
                PlaySfx(runtimeChime, 0.7f);

                if (queuedFloor != 0 && queuedFloor != currentFloor)
                {
                    int next = queuedFloor;
                    queuedFloor = 0;
                    BeginDepartureTo(next);
                }
                else
                {
                    queuedFloor = 0;
                    OpenDoors();
                }

                RefreshDisplays();
                RefreshButtonVisuals();
            }
            return;
        }

        // Idle at currentFloor: manage door state machine.
        switch (doorState)
        {
            case DoorState.Opening:
                doorProgress = Mathf.MoveTowards(doorProgress, 1f, doorSpeed * dt);
                ApplyDoorPositions(Mathf.SmoothStep(0f, 1f, doorProgress));
                if (doorProgress >= 1f)
                {
                    doorProgress = 1f;
                    doorState = DoorState.Open;
                    doorOpenTimer = autoCloseDelay;
                }
                break;

            case DoorState.Open:
                if (IsPlayerInDoorway())
                {
                    doorOpenTimer = autoCloseDelay;
                }
                else
                {
                    doorOpenTimer -= dt;
                    if (doorOpenTimer <= 0f)
                        CloseDoors();
                }
                break;

            case DoorState.Closing:
                if (IsPlayerInDoorway())
                {
                    OpenDoors();
                    break;
                }

                doorProgress = Mathf.MoveTowards(doorProgress, 0f, doorSpeed * dt);
                ApplyDoorPositions(Mathf.SmoothStep(0f, 1f, doorProgress));
                if (doorProgress <= 0f)
                {
                    doorProgress = 0f;
                    doorState = DoorState.Closed;

                    if (queuedFloor != 0 && queuedFloor != currentFloor)
                    {
                        int next = queuedFloor;
                        queuedFloor = 0;
                        BeginDepartureTo(next);
                    }
                }
                break;

            case DoorState.Closed:
                if (queuedFloor != 0 && queuedFloor != currentFloor)
                {
                    int next = queuedFloor;
                    queuedFloor = 0;
                    BeginDepartureTo(next);
                }
                break;
        }
    }

    private void MoveCabAndCarryPlayer(float newLocalY)
    {
        if (cabTransform == null)
            return;

        Vector3 oldLocalPos = cabTransform.localPosition;
        float dy = newLocalY - oldLocalPos.y;
        Vector3 newLocalPos = new Vector3(oldLocalPos.x, newLocalY, oldLocalPos.z);

        if (Mathf.Abs(dy) < 0.000001f)
        {
            cabTransform.localPosition = newLocalPos;
            return;
        }

        Transform player = ResolvePlayer();
        bool carryPlayer = player != null
                        && player.gameObject.activeInHierarchy
                        && cachedPlayerCC != null
                        && cachedPlayerCC.enabled
                        && IsPlayerInsideCab(player);

        if (!carryPlayer)
        {
            cabTransform.localPosition = newLocalPos;
            Physics.SyncTransforms();
            return;
        }

        Vector3 localPlayerBefore = cabTransform.InverseTransformPoint(player.position);
        bool nearCabFloor = localPlayerBefore.y <= 0.22f;

        if (dy > 0f)
        {
            if (nearCabFloor)
            {
                // Move CC above SkinWidth/MinMoveDistance, raise cab, then settle onto cab floor so isGrounded stays true.
                cachedPlayerCC.Move(new Vector3(0f, dy + 0.008f, 0f));
                cabTransform.localPosition = newLocalPos;
                Physics.SyncTransforms();
                cachedPlayerCC.Move(new Vector3(0f, -0.016f, 0f));
            }
            else
            {
                float targetWorldFloorY = transform.TransformPoint(newLocalPos).y;
                if (player.position.y < targetWorldFloorY + 0.01f)
                    cachedPlayerCC.Move(new Vector3(0f, (targetWorldFloorY + 0.01f - player.position.y) + 0.008f, 0f));

                cabTransform.localPosition = newLocalPos;
                Physics.SyncTransforms();
            }
        }
        else
        {
            cabTransform.localPosition = newLocalPos;
            Physics.SyncTransforms();

            if (nearCabFloor)
                cachedPlayerCC.Move(new Vector3(0f, dy - 0.016f, 0f));
        }
    }

    private void HandlePlayerInteraction()
    {
        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm != null && (!gm.CanInteractWithPuzzle || gm.IsOver))
            return;

        Transform player = ResolvePlayer();
        if (player == null || !player.gameObject.activeInHierarchy)
            return;

        if (IsPlayerInsideCab(player))
        {
            ElevatorCodeLock codeLock = GetComponent<ElevatorCodeLock>();
            if (codeLock != null && !codeLock.IsUnlocked)
            {
                ShowInteractionPrompt("Elevator locked. Use the access panel.");
                return;
            }

            HandleInteriorInteraction();
            return;
        }

        HandleExteriorInteraction(player);
    }

    private void HandleInteriorInteraction()
    {
        if (basementTravel != null)
        {
            HandleBasementInteriorInteraction();
            return;
        }

        int aimedControl = GetAimedInteriorButton();

        if (aimedControl == 1)
        {
            ShowInteractionPrompt(currentFloor == 1 && travelState == TravelState.Idle
                ? "Press E to open doors (1F)"
                : "Press E for 1st Floor (1F)");
        }
        else if (aimedControl == 2)
        {
            ShowInteractionPrompt(currentFloor == 2 && travelState == TravelState.Idle
                ? "Press E to open doors (2F)"
                : "Press E for 2nd Floor (2F)");
        }
        else if (aimedControl == 3)
        {
            bool openOrOpening = doorState == DoorState.Open || doorState == DoorState.Opening;
            ShowInteractionPrompt(openOrOpening ? "Press E to close doors" : "Press E to open doors");
        }
        else if (travelState == TravelState.Moving)
        {
            ShowInteractionPrompt($"Going to {targetFloor}F...");
        }
        else
        {
            int otherFloor = currentFloor == 1 ? 2 : 1;
            ShowInteractionPrompt($"Press E to go to {otherFloor}F  ([1] 1F / [2] 2F)");
        }

        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
        {
            RequestFloor(1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
        {
            RequestFloor(2);
            return;
        }

        if (!Input.GetKeyDown(interactKey))
            return;

        if (aimedControl == 1)
            RequestFloor(1);
        else if (aimedControl == 2)
            RequestFloor(2);
        else if (aimedControl == 3)
            ToggleDoors();
        else if (travelState == TravelState.Idle)
            RequestFloor(currentFloor == 1 ? 2 : 1);
    }

    private void HandleBasementInteriorInteraction()
    {
        if (basementTravel.IsTraveling)
            return;

        int aimed = GetAimedInteriorButton();
        if (aimed == 1)
            ShowInteractionPrompt("Press E to open doors (1F)");
        else if (aimed == 3)
            ShowInteractionPrompt("Press E to open or close doors");
        else
            ShowInteractionPrompt("Press E or B to go to the basement");

        if (Input.GetKeyDown(KeyCode.B) || Input.GetKeyDown(KeyCode.Alpha2) ||
            Input.GetKeyDown(KeyCode.Keypad2))
            RequestFloor(2);
        else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
            RequestFloor(1);
        else if (Input.GetKeyDown(interactKey))
        {
            if (aimed == 1) RequestFloor(1);
            else if (aimed == 3) ToggleDoors();
            else RequestFloor(2);
        }
    }

    // Move the complete controls (including their colliders) rather than just changing labels.
    public static void ConfigureBasementPanel(Transform cab)
    {
        Transform panel = cab != null ? cab.Find("Cab_ControlPanel") : null;
        if (panel == null) return;

        SwapVerticalOrder(panel.Find("CabButton_1F"), panel.Find("CabButton_2F"));
        Transform labelOne = panel.Find("Label1");
        Transform labelB = panel.Find("Label2");
        SwapVerticalOrder(labelOne, labelB);
        if (labelOne != null && labelOne.TryGetComponent(out TMP_Text one)) one.text = "1";
        if (labelB != null && labelB.TryGetComponent(out TMP_Text basement)) basement.text = "B";
    }

    private static void SwapVerticalOrder(Transform firstFloor, Transform basement)
    {
        if (firstFloor == null || basement == null ||
            firstFloor.localPosition.y >= basement.localPosition.y) return;
        Vector3 previous = firstFloor.localPosition;
        firstFloor.localPosition = basement.localPosition;
        basement.localPosition = previous;
    }

    public Vector3 SceneArrivalPosition =>
        cabTransform != null ? cabTransform.TransformPoint(new Vector3(0f, 0.05f, 0f)) : transform.position;

    public Quaternion SceneArrivalRotation => Quaternion.LookRotation(-transform.forward, Vector3.up);

    // Used during a black-screen scene transfer; no vertical cab motion is required.
    public void SetSceneTransferDoors(bool open)
    {
        currentFloor = 1;
        targetFloor = 1;
        queuedFloor = 0;
        travelState = TravelState.Idle;
        StopMotorSound();
        doorProgress = open ? 1f : 0f;
        ApplyDoorPositions(doorProgress);
        doorState = open ? DoorState.Open : DoorState.Closed;
        doorOpenTimer = autoCloseDelay;
        RefreshDisplays();
        RefreshButtonVisuals();
    }

    private void HandleExteriorInteraction(Transform player)
    {
        ElevatorControlTrigger best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < exteriorTriggers.Count; i++)
        {
            ElevatorControlTrigger trig = exteriorTriggers[i];
            if (trig == null || !trig.isActiveAndEnabled ||
                (basementTravel != null && trig.FloorNumber != 1))
                continue;

            float d = trig.GetDistanceIfUsable(player);
            if (d < bestDist)
            {
                bestDist = d;
                best = trig;
            }
        }

        if (best == null)
            return;

        int floor = best.FloorNumber;

        ElevatorCodeLock codeLock = GetComponent<ElevatorCodeLock>();

        if (codeLock != null && !codeLock.IsUnlocked)
        {
            if (floor == 1)
                codeLock.HandleLockedPanel();
            else
                ShowInteractionPrompt("Elevator locked");

            return;
        }

        bool dockedHere = travelState == TravelState.Idle && currentFloor == floor;

        if (dockedHere)
        {
            if (doorState == DoorState.Closed || doorState == DoorState.Closing)
            {
                ShowInteractionPrompt($"Press E to open elevator ({floor}F)");
                if (Input.GetKeyDown(interactKey))
                {
                    PlaySfx(runtimeButton, 0.55f);
                    OpenDoors();
                }
            }
            else
            {
                ShowInteractionPrompt("Elevator open - step inside");
                if (Input.GetKeyDown(interactKey))
                    doorOpenTimer = autoCloseDelay;
            }
        }
        else
        {
            bool alreadyComing = (travelState == TravelState.Moving && targetFloor == floor) || queuedFloor == floor;
            ShowInteractionPrompt(alreadyComing
                ? $"Elevator heading to {floor}F..."
                : $"Press E to call elevator ({floor}F)");

            if (Input.GetKeyDown(interactKey))
                RequestFloor(floor);
        }
    }

    private int GetAimedInteriorButton()
    {
        if (cachedPlayerCam == null && cachedPlayer != null)
            cachedPlayerCam = cachedPlayer.GetComponentInChildren<Camera>();
        if (cachedPlayerCam == null)
            cachedPlayerCam = Camera.main;
        if (cachedPlayerCam == null)
            return 0;

        int mask = cachedPlayer != null ? ~(1 << cachedPlayer.gameObject.layer) : Physics.DefaultRaycastLayers;
        float camToPlayer = cachedPlayer != null ? Vector3.Distance(cachedPlayerCam.transform.position, cachedPlayer.position + Vector3.up * 0.7f) : 0f;
        float maxDist = camToPlayer + panelAimDistance;

        Ray ray = new Ray(cachedPlayerCam.transform.position, cachedPlayerCam.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, maxDist, mask, QueryTriggerInteraction.Collide))
        {
            if (hit.collider == interiorButton1Collider) return 1;
            if (hit.collider == interiorButton2Collider) return 2;
            if (hit.collider == interiorButtonDoorCollider) return 3;
        }
        return 0;
    }

    public void RequestFloor(int floor)
    {
        ElevatorCodeLock codeLock = GetComponent<ElevatorCodeLock>();
        if (codeLock != null && !codeLock.IsUnlocked)
            return;

        if (basementTravel != null && floor == 2)
        {
            if (IsPlayerInsideCab(ResolvePlayer()))
                basementTravel.TravelToBasement();
            return;
        }

        floor = Mathf.Clamp(floor, 1, 2);
        PlaySfx(runtimeButton, 0.55f);

        if (travelState == TravelState.Moving)
        {
            if (targetFloor != floor)
                queuedFloor = floor;
            RefreshButtonVisuals();
            return;
        }

        if (currentFloor == floor)
        {
            queuedFloor = 0;
            if (doorState == DoorState.Closed || doorState == DoorState.Closing)
                OpenDoors();
            else
                doorOpenTimer = autoCloseDelay;
            RefreshButtonVisuals();
            return;
        }

        queuedFloor = floor;
        if (doorState == DoorState.Closed)
        {
            queuedFloor = 0;
            BeginDepartureTo(floor);
        }
        else
        {
            CloseDoors();
        }

        RefreshButtonVisuals();
    }

    public void ToggleDoors()
    {
        ElevatorCodeLock codeLock = GetComponent<ElevatorCodeLock>();
        if (codeLock != null && !codeLock.IsUnlocked)
            return;

        if (travelState != TravelState.Idle)
            return;

        PlaySfx(runtimeButton, 0.55f);
        if (doorState == DoorState.Open || doorState == DoorState.Opening)
        {
            queuedFloor = 0;
            CloseDoors();
        }
        else
        {
            OpenDoors();
        }
    }

    private void BeginDepartureTo(int floor)
    {
        targetFloor = Mathf.Clamp(floor, 1, 2);
        travelStartY = cabTransform != null ? cabTransform.localPosition.y : GetFloorLocalY(currentFloor);
        travelEndY = GetFloorLocalY(targetFloor);
        float distance = Mathf.Abs(travelEndY - travelStartY);
        travelDuration = Mathf.Max(0.4f, distance / Mathf.Max(0.25f, travelSpeed));
        travelT = 0f;
        travelState = TravelState.Moving;
        doorState = DoorState.Closed;
        doorProgress = 0f;
        ApplyDoorPositions(0f);

        if (motorSource != null && runtimeMotor != null)
        {
            motorSource.volume = audioVolume * 0.42f;
            if (!motorSource.isPlaying)
                motorSource.Play();
        }

        RefreshDisplays();
        RefreshButtonVisuals();
    }

    private void OpenDoors()
    {
        if (doorState != DoorState.Opening && doorState != DoorState.Open)
            PlaySfx(runtimeDoorSlide, 0.4f);

        doorState = DoorState.Opening;
        doorOpenTimer = autoCloseDelay;
        RefreshButtonVisuals();
    }

    private void CloseDoors()
    {
        if (doorState != DoorState.Closing && doorState != DoorState.Closed)
            PlaySfx(runtimeDoorSlide, 0.4f);

        doorState = DoorState.Closing;
        RefreshButtonVisuals();
    }

    private void StopMotorSound()
    {
        if (motorSource != null && motorSource.isPlaying)
            motorSource.Stop();
    }

    private void ApplyDoorPositions(float openFraction)
    {
        float offset = doorSlideDistance * Mathf.Clamp01(openFraction);

        if (cabLeftDoor != null)
            cabLeftDoor.localPosition = cabLeftClosedLocalPos + Vector3.left * offset;
        if (cabRightDoor != null)
            cabRightDoor.localPosition = cabRightClosedLocalPos + Vector3.right * offset;

        float f1Offset = currentFloor == 1 && travelState == TravelState.Idle ? offset : 0f;
        if (floor1LeftDoor != null)
            floor1LeftDoor.localPosition = f1LeftClosedLocalPos + Vector3.left * f1Offset;
        if (floor1RightDoor != null)
            floor1RightDoor.localPosition = f1RightClosedLocalPos + Vector3.right * f1Offset;

        float f2Offset = currentFloor == 2 && travelState == TravelState.Idle ? offset : 0f;
        if (floor2LeftDoor != null)
            floor2LeftDoor.localPosition = f2LeftClosedLocalPos + Vector3.left * f2Offset;
        if (floor2RightDoor != null)
            floor2RightDoor.localPosition = f2RightClosedLocalPos + Vector3.right * f2Offset;
    }

    private void RefreshDisplays()
    {
        string text;
        if (travelState == TravelState.Moving)
        {
            string arrow = targetFloor > currentFloor ? "^" : "v";
            text = $"{arrow} {currentFloor}F";
        }
        else
        {
            text = $"{currentFloor}F";
        }

        if (floor1Display != null) floor1Display.text = text;
        if (floor2Display != null) floor2Display.text = text;
        if (cabDisplay != null) cabDisplay.text = text;
    }

    private void RefreshButtonVisuals()
    {
        int activeDest = travelState == TravelState.Moving ? targetFloor : queuedFloor;

        SetButtonGlow(call1FButtonRenderer,
            activeDest == 1 ? BtnActiveBase : BtnStandbyBase,
            activeDest == 1 ? BtnActiveEmission : BtnStandbyEmission);

        SetButtonGlow(call2FButtonRenderer,
            activeDest == 2 ? BtnActiveBase : BtnStandbyBase,
            activeDest == 2 ? BtnActiveEmission : BtnStandbyEmission);

        SetButtonGlow(cabBtn1Renderer,
            activeDest == 1 ? BtnActiveBase : (currentFloor == 1 && travelState == TravelState.Idle ? BtnCurrentFloorBase : BtnStandbyBase),
            activeDest == 1 ? BtnActiveEmission : (currentFloor == 1 && travelState == TravelState.Idle ? BtnCurrentFloorEmission : BtnStandbyEmission));

        SetButtonGlow(cabBtn2Renderer,
            activeDest == 2 ? BtnActiveBase : (currentFloor == 2 && travelState == TravelState.Idle ? BtnCurrentFloorBase : BtnStandbyBase),
            activeDest == 2 ? BtnActiveEmission : (currentFloor == 2 && travelState == TravelState.Idle ? BtnCurrentFloorEmission : BtnStandbyEmission));

        bool doorsActive = doorState == DoorState.Opening;
        SetButtonGlow(cabBtnDoorRenderer,
            doorsActive ? BtnActiveBase : BtnStandbyBase,
            doorsActive ? BtnActiveEmission : BtnStandbyEmission);
    }

    private void SetButtonGlow(Renderer rend, Color baseColor, Color emissionColor)
    {
        if (rend == null || propBlock == null)
            return;

        rend.GetPropertyBlock(propBlock);
        propBlock.SetColor(BaseColorId, baseColor);
        propBlock.SetColor(EmissionColorId, emissionColor);
        rend.SetPropertyBlock(propBlock);
    }

    public bool IsPlayerInsideCab(Transform player)
    {
        if (player == null || cabTransform == null)
            return false;

        Vector3 local = cabTransform.InverseTransformPoint(player.position);
        return local.x >= cabInteriorMin.x && local.x <= cabInteriorMax.x
            && local.y >= cabInteriorMin.y && local.y <= cabInteriorMax.y
            && local.z >= cabInteriorMin.z && local.z <= cabInteriorMax.z;
    }

    private bool IsPlayerInDoorway()
    {
        Transform player = ResolvePlayer();
        if (player == null || cabTransform == null)
            return false;

        Vector3 local = cabTransform.InverseTransformPoint(player.position);
        return Mathf.Abs(local.x) <= doorwayHalfWidth
            && local.z >= doorwayMinLocalZ && local.z <= doorwayMaxLocalZ
            && local.y >= -0.25f && local.y <= 1.85f;
    }

    private float GetFloorLocalY(int floor)
    {
        return floor == 2 ? floor2CabLocalY : floor1CabLocalY;
    }

    private Transform ResolvePlayer()
    {
        if (EscapeGameManager.Instance != null && EscapeGameManager.Instance.Player != null)
        {
            if (cachedPlayer != EscapeGameManager.Instance.Player)
            {
                cachedPlayer = EscapeGameManager.Instance.Player;
                cachedPlayerCC = cachedPlayer.GetComponent<CharacterController>();
                cachedPlayerCam = cachedPlayer.GetComponentInChildren<Camera>();
            }
            return cachedPlayer;
        }

        if (cachedPlayer == null)
        {
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null)
            {
                ChildPlayerController pc = FindAnyObjectByType<ChildPlayerController>();
                if (pc != null) p = pc.gameObject;
            }
            if (p != null)
            {
                cachedPlayer = p.transform;
                cachedPlayerCC = p.GetComponent<CharacterController>();
                cachedPlayerCam = p.GetComponentInChildren<Camera>();
            }
        }

        return cachedPlayer;
    }

    private void ShowInteractionPrompt(string text)
    {
        if (EscapeGameManager.Instance != null)
        {
            EscapeGameManager.Instance.ShowPrompt(text);
            return;
        }

        fallbackPromptText = text;
        fallbackPromptFrame = Time.frameCount;
    }

    private void OnGUI()
    {
        if (EscapeGameManager.Instance != null || Time.timeScale == 0f)
            return;

        if (fallbackPromptFrame < Time.frameCount - 1 || string.IsNullOrEmpty(fallbackPromptText))
            return;

        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 20,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = Color.white;

        float width = 420f;
        float height = 40f;
        Rect rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 110f, width, height);
        GUI.Label(rect, fallbackPromptText, style);
    }

    private void PlaySfx(AudioClip clip, float scale)
    {
        if (sfxSource != null && clip != null)
            sfxSource.PlayOneShot(clip, audioVolume * scale);
    }

    private static AudioClip BuildChimeClip()
    {
        const int sampleRate = 22050;
        const float duration = 0.85f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float env1 = t < 0.01f ? t / 0.01f : Mathf.Exp(-(t) * 6.5f);
            float tone1 = Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.15f;

            float tone2 = 0f;
            if (t >= 0.22f)
            {
                float t2 = t - 0.22f;
                float env2 = t2 < 0.01f ? t2 / 0.01f : Mathf.Exp(-t2 * 5.2f);
                tone2 = (Mathf.Sin(2f * Mathf.PI * 659.25f * t2) * 0.55f + Mathf.Sin(2f * Mathf.PI * 1318.5f * t2) * 0.12f) * env2;
            }

            data[i] = Mathf.Clamp(tone1 * env1 * 0.45f + tone2 * 0.45f, -0.8f, 0.8f);
        }

        AudioClip clip = AudioClip.Create("ElevatorChime_Proc", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildButtonClip()
    {
        const int sampleRate = 22050;
        const float duration = 0.07f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 55f);
            data[i] = Mathf.Sin(2f * Mathf.PI * 1180f * t) * env * 0.35f;
        }

        AudioClip clip = AudioClip.Create("ElevatorButton_Proc", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildDoorSlideClip()
    {
        const int sampleRate = 22050;
        const float duration = 0.55f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        float lp = 0f;
        uint seed = 0x51A7E2u;
        for (int i = 0; i < samples; i++)
        {
            float u = i / (float)samples;
            float env = Mathf.Sin(Mathf.PI * u);
            seed = seed * 1664525u + 1013904223u;
            float white = ((seed >> 16) & 0xFFFF) / 32768f - 1f;
            lp = Mathf.Lerp(lp, white, 0.08f);
            float mech = Mathf.Sin(2f * Mathf.PI * 95f * (i / (float)sampleRate)) * 0.15f;
            data[i] = Mathf.Clamp((lp * 0.35f + mech) * env * 0.5f, -0.7f, 0.7f);
        }

        AudioClip clip = AudioClip.Create("ElevatorDoor_Proc", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildMotorLoopClip()
    {
        const int sampleRate = 22050;
        const float duration = 1.0f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float hum = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.45f
                      + Mathf.Sin(2f * Mathf.PI * 116f * t) * 0.25f
                      + Mathf.Sin(2f * Mathf.PI * 174f * t) * 0.08f;
            data[i] = hum * 0.3f;
        }

        AudioClip clip = AudioClip.Create("ElevatorMotor_Proc", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
