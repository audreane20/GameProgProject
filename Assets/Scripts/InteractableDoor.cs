using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes any door mesh interactable with [E] to smoothly swing open and closed.
/// Automatically computes the hinge edge from the mesh bounds and adds a BoxCollider if needed.
/// </summary>
public class InteractableDoor : MonoBehaviour
{
    [Header("Interaction")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField] private float interactDistance = 2.2f;
    [SerializeField] private string openPrompt = "Press E to open door";
    [SerializeField] private string closePrompt = "Press E to close door";

    [Header("Swing")]
    [SerializeField] private float openAngle = 90f;
    [SerializeField] private float smoothTime = 0.22f;
    [SerializeField] private bool openAwayFromPlayer = true;
    [SerializeField] private bool flipHingeSide = false;
    [SerializeField] private bool flipOpenDirection = false;

    [Header("Audio (Optional)")]
    [SerializeField] private AudioClip openSound;
    [SerializeField] private AudioClip closeSound;
    [SerializeField, Range(0f, 1f)] private float soundVolume = 0.7f;

    private static readonly List<InteractableDoor> AllDoors = new List<InteractableDoor>();
    private static int lastEvaluatedFrame = -1;
    private static InteractableDoor activeDoor;
    private static Transform cachedPlayer;
    private static MonsterAI cachedMonster;

    private Collider doorCollider;
    private AudioSource audioSource;

    private Vector3 closedPosition;
    private Quaternion closedRotation;
    private Vector3 hingeWorldPos;
    private Vector3 doorCenterOffset;
    private Vector3 closedDoorCenter;
    private Vector3 closedDoorNormal;
    private float closedDoorHalfWidth = 0.5f;

    private bool isOpen;
    private bool openedByMonster;
    private float monsterClearTimer;
    private float currentAngle;
    private float targetAngle;
    private float angleVelocity;

    private void OnEnable()
    {
        if (!AllDoors.Contains(this))
            AllDoors.Add(this);
    }

    private void OnDisable()
    {
        AllDoors.Remove(this);
        if (activeDoor == this)
            activeDoor = null;
    }

    private void Reset()
    {
        EnsureCollider();
    }

    private void Awake()
    {
        EnsureCollider();

        closedPosition = transform.position;
        closedRotation = transform.rotation;

        ComputeHinge();

        if (openSound != null || closeSound != null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1f;
            }
        }
    }

    private void EnsureCollider()
    {
        doorCollider = GetComponent<Collider>();
        if (doorCollider == null)
            doorCollider = gameObject.AddComponent<BoxCollider>();

        if (doorCollider is BoxCollider box)
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                // Fit BoxCollider to the mesh if it is still at default unit bounds.
                if (box.size == Vector3.one && box.center == Vector3.zero)
                {
                    Bounds b = mf.sharedMesh.bounds;
                    box.center = b.center;
                    box.size = b.size;
                }
            }
        }
    }

    private void ComputeHinge()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            hingeWorldPos = transform.position;
            doorCenterOffset = transform.right * 0.5f;
            return;
        }

        Bounds b = mf.sharedMesh.bounds;
        Vector3 lossy = transform.lossyScale;

        Vector3[] localAxes = { Vector3.right, Vector3.up, Vector3.forward };
        Vector3[] worldAxes = { transform.right, transform.up, transform.forward };
        float[] worldSizes =
        {
            b.size.x * Mathf.Abs(lossy.x),
            b.size.y * Mathf.Abs(lossy.y),
            b.size.z * Mathf.Abs(lossy.z)
        };

        // Identify which local axis points most vertically in world space.
        int upAxis = 0;
        float bestUpDot = -1f;
        for (int i = 0; i < 3; i++)
        {
            float dot = Mathf.Abs(Vector3.Dot(worldAxes[i].normalized, Vector3.up));
            if (dot > bestUpDot)
            {
                bestUpDot = dot;
                upAxis = i;
            }
        }

        // Among the two remaining axes, the wider one is door width.
        int a = (upAxis + 1) % 3;
        int c = (upAxis + 2) % 3;
        int widthAxis = worldSizes[a] >= worldSizes[c] ? a : c;

        // If the mesh pivot is near the center of the door along the width axis, shift the hinge to the edge.
        float centerAlongWidth = b.center[widthAxis];
        float extentAlongWidth = b.extents[widthAxis];
        if (Mathf.Abs(centerAlongWidth) < extentAlongWidth * 0.5f)
        {
            float sign = flipHingeSide ? 1f : -1f;
            Vector3 localHinge = b.center + localAxes[widthAxis] * (sign * extentAlongWidth);
            hingeWorldPos = transform.TransformPoint(localHinge);
        }
        else
        {
            hingeWorldPos = transform.position;
        }

        // The remaining axis is the door's thickness/normal direction.
        int thickAxis = 3 - upAxis - widthAxis;
        Vector3 rawNormal = worldAxes[thickAxis];
        rawNormal.y = 0f;
        closedDoorNormal = rawNormal.sqrMagnitude > 0.0001f ? rawNormal.normalized : Vector3.forward;
        closedDoorCenter = transform.TransformPoint(b.center);
        closedDoorHalfWidth = Mathf.Max(0.25f, worldSizes[widthAxis] * 0.5f);

        doorCenterOffset = closedDoorCenter - hingeWorldPos;
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        Transform player = GetPlayerTransform();
        if (player != null)
        {
            EvaluateActiveDoor(player);
            if (activeDoor == this)
            {
                string prompt = isOpen ? closePrompt : openPrompt;
                if (EscapeGameManager.Instance != null)
                    EscapeGameManager.Instance.ShowPrompt(prompt);

                if (Input.GetKeyDown(interactKey))
                {
                    openedByMonster = false;
                    monsterClearTimer = 0f;
                    Toggle(player);
                }
            }
        }

        MonsterAI monster = GetMonster();
        if (monster != null && monster.isActiveAndEnabled && doorCollider != null)
        {
            if (!isOpen)
            {
                if (monster.IsPathCrossingDoor(closedDoorCenter, closedDoorNormal, closedDoorHalfWidth))
                    OpenDoor(monster.transform, byMonster: true);
            }
            else if (openedByMonster)
            {
                bool stillCrossing = monster.IsPathCrossingDoor(closedDoorCenter, closedDoorNormal, closedDoorHalfWidth);
                float floorDiff = Mathf.Abs(monster.transform.position.y - closedDoorCenter.y);
                Vector3 flatDelta = monster.transform.position - closedDoorCenter;
                flatDelta.y = 0f;
                bool farEnough = floorDiff > 2.0f || flatDelta.sqrMagnitude > (1.95f * 1.95f);

                if (!stillCrossing && farEnough)
                {
                    monsterClearTimer += Time.deltaTime;
                    if (monsterClearTimer >= 0.65f)
                        CloseDoor();
                }
                else
                {
                    monsterClearTimer = 0f;
                }
            }
        }

        if (!Mathf.Approximately(currentAngle, targetAngle))
        {
            currentAngle = Mathf.SmoothDamp(currentAngle, targetAngle, ref angleVelocity, smoothTime);
            if (Mathf.Abs(currentAngle - targetAngle) < 0.05f)
            {
                currentAngle = targetAngle;
                angleVelocity = 0f;
            }

            Quaternion rot = Quaternion.AngleAxis(currentAngle, Vector3.up);
            transform.position = hingeWorldPos + rot * (closedPosition - hingeWorldPos);
            transform.rotation = rot * closedRotation;
        }
    }

    private void Toggle(Transform opener)
    {
        if (isOpen)
            CloseDoor();
        else
            OpenDoor(opener, byMonster: false);
    }

    private void OpenDoor(Transform opener, bool byMonster)
    {
        isOpen = true;
        openedByMonster = byMonster;
        monsterClearTimer = 0f;

        float dir = flipOpenDirection ? -1f : 1f;
        if (openAwayFromPlayer && opener != null)
        {
            Vector3 swungPlus = hingeWorldPos + Quaternion.AngleAxis(openAngle, Vector3.up) * doorCenterOffset;
            Vector3 swungMinus = hingeWorldPos + Quaternion.AngleAxis(-openAngle, Vector3.up) * doorCenterOffset;
            float distPlus = Vector3.SqrMagnitude(swungPlus - opener.position);
            float distMinus = Vector3.SqrMagnitude(swungMinus - opener.position);
            dir *= distPlus >= distMinus ? 1f : -1f;
        }
        targetAngle = openAngle * dir;
        PlayClip(openSound);
    }

    private void CloseDoor()
    {
        isOpen = false;
        openedByMonster = false;
        monsterClearTimer = 0f;
        targetAngle = 0f;
        PlayClip(closeSound);
    }

    private void PlayClip(AudioClip clip)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip, soundVolume);
    }

    private void OnGUI()
    {
        // Fallback prompt when running in a scene without EscapeGameManager.
        if (EscapeGameManager.Instance != null || Time.timeScale == 0f)
            return;

        if (activeDoor != this)
            return;

        string text = isOpen ? closePrompt : openPrompt;
        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 20,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = Color.white;

        float width = 320f;
        float height = 40f;
        Rect rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 110f, width, height);
        GUI.Label(rect, text, style);
    }

    private static Transform GetPlayerTransform()
    {
        if (EscapeGameManager.Instance != null && EscapeGameManager.Instance.Player != null)
            return EscapeGameManager.Instance.Player;

        if (cachedPlayer == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
                cachedPlayer = playerObj.transform;
            else if (Camera.main != null)
                cachedPlayer = Camera.main.transform;
        }

        return cachedPlayer;
    }

    private static MonsterAI GetMonster()
    {
        if (cachedMonster == null)
            cachedMonster = FindFirstObjectByType<MonsterAI>();
        return cachedMonster;
    }

    private static void EvaluateActiveDoor(Transform player)
    {
        if (lastEvaluatedFrame == Time.frameCount)
            return;

        lastEvaluatedFrame = Time.frameCount;
        activeDoor = null;

        Vector3 origin = player.position + Vector3.up * 0.8f;
        float bestDist = float.MaxValue;

        for (int i = 0; i < AllDoors.Count; i++)
        {
            InteractableDoor door = AllDoors[i];
            if (door == null || !door.isActiveAndEnabled || door.doorCollider == null)
                continue;

            Vector3 closest = door.doorCollider.ClosestPoint(origin);
            float dist = Vector3.Distance(origin, closest);
            if (dist <= door.interactDistance && dist < bestDist)
            {
                bestDist = dist;
                activeDoor = door;
            }
        }
    }
}
