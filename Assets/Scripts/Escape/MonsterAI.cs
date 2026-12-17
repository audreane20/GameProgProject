using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;


[RequireComponent(typeof(NavMeshAgent))]
public class MonsterAI : MonoBehaviour
{
    public enum State { Roam, Investigate, Watch, Chase, Search, Attack }

    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private Renderer eyeRenderer;
    [SerializeField] private Light eyeLight;
    [SerializeField] private Transform eyePoint;
    [SerializeField] private Transform[] waypoints;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 1.5f;
    [SerializeField] private float investigateSpeed = 2.2f;
    [SerializeField] private float runSpeed = 4.6f;
    [SerializeField] private float catchDistance = 1.3f;
    [SerializeField] private Vector2 pauseAtWaypoint = new Vector2(1f, 3.5f);

    [Header("Sight")]
    [SerializeField] private float viewAngle = 120f;
    [SerializeField] private float viewDistance = 12f;
    [SerializeField] private float flashlightBonus = 7f;
    [SerializeField] private float crouchMultiplier = 0.6f;
    [SerializeField] private float closeSenseDistance = 2.2f;
    [SerializeField] private float moveThreshold = 0.25f;
    [SerializeField] private float startDelay = 10f;

    [Header("Watching")]
    [SerializeField] private Vector2 watchTime = new Vector2(3f, 5.5f);
    [SerializeField] private float reactionTime = 0.5f;
    [SerializeField] private float freezeToStopChase = 1.0f;
    [SerializeField] private float ignoreStillAfterWatch = 5f;

    [Header("Hearing")]
    [SerializeField] private float hearSprintDistance = 11f;
    [SerializeField] private float hearWalkDistance = 4f;

    [Header("Eyes")]
    [SerializeField, ColorUsage(false, true)] private Color calmEyes = new Color(0.25f, 0.01f, 0.005f);
    [SerializeField, ColorUsage(false, true)] private Color angryEyes = new Color(12f, 0.3f, 0.1f);
    [SerializeField] private float calmLight = 0.15f;
    [SerializeField] private float angryLight = 3f;

    [Header("Audio")]
    [SerializeField] private AudioClip chaseMusic;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.8f;
    [SerializeField] private AudioClip spottedSting;
    [SerializeField] private AudioClip jumpscareScream;
    [SerializeField] private AudioClip footstep;
    [SerializeField] private AudioClip dragStep;
    [SerializeField] private AudioClip growl;
    [SerializeField] private AudioClip boneCrack;

    [Header("Creepy head")]
    [SerializeField] private float headTrackLimit = 80f;
    [SerializeField] private Vector2 headSnapEvery = new Vector2(0.8f, 2.2f);

    public State CurrentState => state;
    public Transform FacePoint => eyePoint != null ? eyePoint : transform;

    private NavMeshAgent agent;
    private EscapeGameManager gm;
    private Transform player;
    private CharacterController playerCC;
    private ChildPlayerController playerMove;
    private Flashlight flashlight;

    private State state = State.Roam;
    private float stateTimer, watchDuration, pauseTimer, stepTimer, movingTime, stillTime, lostTime;
    private float ignoreStillUntil, startTime;
    private int waypointIndex = -1;
    private Vector3 lastSeen;
    private float eyeBlend;
    private Material eyeMat;
    private AudioSource music, sfx2D, steps, growlSource;
    private string currentAnim;
    private Transform headBone;
    private Vector3 headLocalForward;
    private float headWeight, snapTimer, snapAmount, snapTarget, crackTimer, stuckTimer, navRetryTimer;
    private bool stepToggle;

    private float stunTimer;
    private bool isStunned = false;    

    private void OnEnable()
    {
        startTime = Time.time;
    }

    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        gm = EscapeGameManager.Instance;
        ResolvePlayer();
        startTime = Time.time;

        if (eyeRenderer != null)
        {
            eyeMat = eyeRenderer.material;
            eyeMat.EnableKeyword("_EMISSION");
        }

        music = NewSource("ChaseMusic", chaseMusic, true, 0f, 0f);
        sfx2D = NewSource("Stingers", null, false, 1f, 0f);
        steps = NewSource("Footsteps", null, false, 1f, 1f, 2f, 24f);
        growlSource = NewSource("Growl", growl, true, 0.55f, 1f, 1f, 10f);
        if (growl != null) growlSource.Play();
        if (chaseMusic != null) music.Play();

        if (animator != null)
        {
            foreach (Transform t in animator.GetComponentsInChildren<Transform>(true))
                if (t.name == "Head") { headBone = t; break; }
            if (headBone != null) headLocalForward = Quaternion.Inverse(headBone.rotation) * transform.forward;
        }
        crackTimer = Random.Range(4f, 9f);

        if (TryPlaceOnNavMesh()) EnterState(State.Roam);
    }

    /// <summary>
    /// Returns true when the monster is navigating and its upcoming path crosses through this doorway,
    /// preventing it from opening doors while merely walking past them in a hallway.
    /// </summary>
    public bool IsPathCrossingDoor(Vector3 doorCenter, Vector3 doorNormal, float doorHalfWidth)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isStopped || !agent.hasPath)
            return false;

        if (Mathf.Abs(transform.position.y - doorCenter.y) > 2.0f)
            return false;

        Vector3 flatToDoor = doorCenter - transform.position;
        flatToDoor.y = 0f;
        if (flatToDoor.sqrMagnitude > 1.75f * 1.75f)
            return false;

        Vector3[] corners = agent.path.corners;
        if (corners == null || corners.Length < 2)
            return SegmentCrossesDoor(transform.position, agent.steeringTarget, doorCenter, doorNormal, doorHalfWidth);

        int limit = Mathf.Min(corners.Length - 1, 4);
        Vector3 prev = transform.position;
        for (int i = 1; i <= limit; i++)
        {
            Vector3 next = corners[i];
            if (SegmentCrossesDoor(prev, next, doorCenter, doorNormal, doorHalfWidth))
                return true;
            prev = next;
        }
        return false;
    }

    private static bool SegmentCrossesDoor(Vector3 a, Vector3 b, Vector3 doorCenter, Vector3 doorNormal, float doorHalfWidth)
    {
        Vector2 n = new Vector2(doorNormal.x, doorNormal.z);
        if (n.sqrMagnitude < 0.0001f)
            return false;
        n.Normalize();

        Vector2 da = new Vector2(a.x - doorCenter.x, a.z - doorCenter.z);
        Vector2 db = new Vector2(b.x - doorCenter.x, b.z - doorCenter.z);

        float sideA = Vector2.Dot(da, n);
        float sideB = Vector2.Dot(db, n);
        if (sideA * sideB > 0.04f)
            return false;

        float denom = sideA - sideB;
        float t = Mathf.Abs(denom) > 0.0001f ? Mathf.Clamp01(sideA / denom) : 0.5f;
        Vector2 hitXZ = Vector2.Lerp(da, db, t);

        Vector2 tangent = new Vector2(-n.y, n.x);
        float lateral = Mathf.Abs(Vector2.Dot(hitXZ, tangent));
        return lateral <= doorHalfWidth + 0.35f;
    }

    private bool TryPlaceOnNavMesh()
    {
        if (agent.isOnNavMesh) return true;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 6f, NavMesh.AllAreas) ||
            NavMesh.SamplePosition(transform.position, out hit, 40f, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
            return agent.isOnNavMesh;
        }
        NavMeshSurface surface = FindAnyObjectByType<NavMeshSurface>();
        if (surface != null)
        {
            Debug.LogWarning("MonsterAI: no NavMesh found, baking one now. Run Tools > Hospital Escape > Add or Reset Monster to bake it in the editor.", this);
            // Temporarily disable door colliders and our own collider so doorways and spawn remain walkable.
            Collider ownCol = GetComponent<Collider>();
            bool ownColWasEnabled = ownCol != null && ownCol.enabled;
            if (ownCol != null)
                ownCol.enabled = false;

            InteractableDoor[] doors = FindObjectsByType<InteractableDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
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
            // Add temporary smooth ramp bridges over Hospital's central stairs so 2F <-> 1F NavMesh connects cleanly.
            var tempRamps = new System.Collections.Generic.List<GameObject>(2);
            if (GameObject.Find("Object_2") != null)
            {
                tempRamps.Add(CreateTempStairRamp(new Vector3(-5.04f, 6.66f, 6.10f), new Vector3(-5.04f, 4.16f, 1.35f), 1.3f));
                tempRamps.Add(CreateTempStairRamp(new Vector3(4.10f, 6.66f, 6.10f), new Vector3(4.10f, 4.16f, 1.35f), 1.3f));
            }

            surface.BuildNavMesh();

            for (int i = 0; i < tempRamps.Count; i++)
            {
                if (tempRamps[i] != null)
                    Destroy(tempRamps[i]);
            }
            for (int i = 0; i < doors.Length; i++)
            {
                if (doorCols[i] != null)
                    doorCols[i].enabled = wasEnabled[i];
            }
            if (ownCol != null)
                ownCol.enabled = ownColWasEnabled;
            if (NavMesh.SamplePosition(transform.position, out hit, 40f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                return agent.isOnNavMesh;
            }
        }
        Debug.LogError("MonsterAI: there is no NavMesh for the monster to walk on. Use Tools > Hospital Escape > Add or Reset Monster.", this);
        return false;
    }

    private static GameObject CreateTempStairRamp(Vector3 top, Vector3 bottom, float width)
    {
        GameObject ramp = new GameObject("TempStairNavRamp");
        Vector3 delta = top - bottom;
        float length = delta.magnitude + 0.6f;
        ramp.transform.position = (top + bottom) * 0.5f + Vector3.down * 0.06f;
        ramp.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
        BoxCollider col = ramp.AddComponent<BoxCollider>();
        col.size = new Vector3(width, 0.14f, length);
        return ramp;
    }

    private AudioSource NewSource(string name, AudioClip clip, bool loop, float volume, float spatial, float minDist = 1f, float maxDist = 20f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 1.5f;
        var a = go.AddComponent<AudioSource>();
        a.clip = clip;
        a.loop = loop;
        a.volume = volume;
        a.spatialBlend = spatial;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = minDist;
        a.maxDistance = maxDist;
        a.playOnAwake = false;
        return a;
    }

    private void ResolvePlayer()
    {
        if (player != null) return;
        GameObject p = GameObject.FindWithTag("Player");
        if (p == null && gm != null && gm.Player != null)
            p = gm.Player.gameObject;
        if (p == null)
        {
            ChildPlayerController pc = FindFirstObjectByType<ChildPlayerController>(FindObjectsInactive.Include);
            if (pc != null) p = pc.gameObject;
        }
        if (p != null)
        {
            player = p.transform;
            playerCC = p.GetComponent<CharacterController>();
            playerMove = p.GetComponent<ChildPlayerController>();
        }
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        if (gm == null) gm = EscapeGameManager.Instance;
        if (player == null) ResolvePlayer();
        if (player == null || !player.gameObject.activeInHierarchy) return;
        if (!agent.isOnNavMesh)
        {
            navRetryTimer -= Time.deltaTime;
            if (navRetryTimer <= 0f)
            {
                navRetryTimer = 1f;
                if (TryPlaceOnNavMesh()) EnterState(State.Roam);
            }
            return;
        }
        if (flashlight == null) flashlight = player.GetComponentInChildren<Flashlight>();

        bool over = gm != null && gm.IsOver;
        if (over && state != State.Attack)
        {
            agent.isStopped = true;
            SetAnim("Idle");
            UpdateEyesAndMusic(false);
            return;
        }

        if (isStunned)
        {
            ContinueStunned();
            SetAnim("Idle");
            UpdateEyesAndMusic(false);
            return;
        }
        
        Vector3 pv = playerCC != null ? playerCC.velocity : Vector3.zero;
        pv.y = 0f;
        bool airborne = playerMove != null && !playerMove.IsGroundedStable;
        bool playerMoving = pv.magnitude > moveThreshold || airborne;
        movingTime = playerMoving ? movingTime + Time.deltaTime : 0f;
        stillTime = playerMoving ? 0f : stillTime + Time.deltaTime;
        bool sees = CanSeePlayer();
        if (sees) lastSeen = player.position;
        float dist = Vector3.Distance(transform.position, player.position);
        stateTimer += Time.deltaTime;

        switch (state)
        {
            case State.Roam:
            case State.Investigate:
            case State.Search:
                if (sees && (movingTime > 0.1f || Time.time > ignoreStillUntil))
                {
                    EnterState(State.Watch);
                    break;
                }
                if (Heard(dist))
                {
                    lastSeen = player.position;
                    EnterState(State.Investigate);
                }
                if (state == State.Roam) UpdateRoam();
                else UpdateGoToPoint();
                break;

            case State.Watch:
                FacePlayer();
                if (sees && stateTimer > reactionTime && movingTime > 0.12f)
                {
                    EnterState(State.Chase);
                    break;
                }
                lostTime = sees ? 0f : lostTime + Time.deltaTime;
                if (lostTime > 1.5f) { EnterState(State.Search); break; }
                if (stateTimer > watchDuration)
                {
                    ignoreStillUntil = Time.time + ignoreStillAfterWatch;
                    EnterState(State.Roam);
                }
                break;

            case State.Chase:
                lostTime = sees ? 0f : lostTime + Time.deltaTime;
                agent.SetDestination(sees ? player.position : lastSeen);
                if (dist <= catchDistance && stillTime < freezeToStopChase)
                {
                    EnterState(State.Attack);
                    break;
                }
                if (sees && stillTime >= freezeToStopChase)
                {
                    EnterState(State.Watch);
                    break;
                }
                if (!sees && (lostTime > 6f || (!agent.pathPending && agent.remainingDistance < 0.6f)))
                    EnterState(State.Search);
                break;

            case State.Attack:
                FacePlayer();
                break;
        }

        UpdateEyesAndMusic(state == State.Watch || state == State.Chase || state == State.Attack);
        UpdateFootsteps();
        UpdateStuck();
        UpdateCracks();
    }

    private void UpdateStuck()
    {
        bool shouldMove = !agent.isStopped && (state == State.Roam || state == State.Investigate || state == State.Search || state == State.Chase)
                          && !agent.pathPending && agent.remainingDistance > 1f;
        stuckTimer = shouldMove && agent.velocity.sqrMagnitude < 0.04f ? stuckTimer + Time.deltaTime : 0f;
        if (stuckTimer < 2.5f) return;
        stuckTimer = 0f;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            agent.Warp(hit.position);
        if (state == State.Chase) agent.SetDestination(lastSeen);
        else EnterState(State.Roam);
    }

    private void UpdateCracks()
    {
        if (boneCrack == null || state == State.Chase || state == State.Attack) return;
        crackTimer -= Time.deltaTime;
        if (crackTimer > 0f) return;
        crackTimer = Random.Range(5f, 12f);
        steps.pitch = Random.Range(0.8f, 1.2f);
        steps.PlayOneShot(boneCrack, 0.8f);
    }

    private void LateUpdate()
    {
        if (headBone == null || player == null) return;

        float targetWeight = state == State.Watch || state == State.Attack ? 1f
                           : state == State.Chase ? 0.8f
                           : state == State.Investigate || state == State.Search ? 0.4f : 0f;
        headWeight = Mathf.MoveTowards(headWeight, targetWeight, Time.deltaTime * 3f);

        if (state == State.Watch)
        {
            snapTimer -= Time.deltaTime;
            if (snapTimer <= 0f)
            {
                snapTimer = Random.Range(headSnapEvery.x, headSnapEvery.y);
                snapTarget = Random.Range(-35f, 35f);
                snapAmount = snapTarget;
                if (boneCrack != null && Random.value < 0.6f) steps.PlayOneShot(boneCrack, 0.6f);
            }
        }
        else snapTarget = 0f;
        snapAmount = Mathf.MoveTowards(snapAmount, 0f, Time.deltaTime * 12f);
        if (headWeight <= 0.001f && Mathf.Abs(snapAmount) < 0.01f) return;

        Vector3 lookAt = state == State.Investigate || state == State.Search ? lastSeen + Vector3.up * 0.6f
                                                                            : player.position + Vector3.up * 0.7f;
        Vector3 toTarget = lookAt - headBone.position;
        Vector3 headFwd = headBone.rotation * headLocalForward;
        Quaternion delta = Quaternion.FromToRotation(headFwd, toTarget);
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        angle = Mathf.Clamp(angle, -headTrackLimit, headTrackLimit) * headWeight;
        Quaternion look = Quaternion.AngleAxis(angle, axis);
        Quaternion roll = Quaternion.AngleAxis(snapAmount, toTarget.normalized);
        headBone.rotation = roll * look * headBone.rotation;
    }

    private void EnterState(State next)
    {
        state = next;
        stateTimer = 0f;
        lostTime = 0f;

        switch (next)
        {
            case State.Roam:
                agent.isStopped = false;
                agent.updateRotation = true;
                agent.speed = walkSpeed;
                pauseTimer = 0f;
                PickWaypoint(preferAwayFromPlayer: Time.time < ignoreStillUntil);
                break;

            case State.Investigate:
            case State.Search:
                agent.isStopped = false;
                agent.updateRotation = true;
                agent.speed = next == State.Investigate ? investigateSpeed : walkSpeed;
                agent.SetDestination(lastSeen);
                pauseTimer = 0f;
                break;

            case State.Watch:
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                agent.updateRotation = false;
                watchDuration = Random.Range(watchTime.x, watchTime.y);
                SetAnim("Stare");
                if (spottedSting != null && eyeBlend < 0.5f) sfx2D.PlayOneShot(spottedSting, 0.9f);
                break;

            case State.Chase:
                agent.isStopped = false;
                agent.updateRotation = true;
                agent.speed = runSpeed;
                SetAnim("Run");
                break;

            case State.Attack:
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                agent.updateRotation = false;
                SetAnim("Attack", 0.05f);
                if (music != null) music.Stop();
                if (jumpscareScream != null) sfx2D.PlayOneShot(jumpscareScream, 1f);
                if (gm != null) gm.OnPlayerCaught(this);
                break;
        }
    }

    private void UpdateRoam()
    {
        if (agent.pathPending) return;
        if (agent.remainingDistance > 0.5f)
        {
            SetAnim("Walk");
            return;
        }
        if (pauseTimer <= 0f) pauseTimer = Random.Range(pauseAtWaypoint.x, pauseAtWaypoint.y);
        SetAnim("Idle");
        pauseTimer -= Time.deltaTime;
        if (pauseTimer <= 0.01f) PickWaypoint(false);
    }

    private void UpdateGoToPoint()
    {
        if (agent.pathPending) return;
        if (agent.remainingDistance > 0.5f)
        {
            SetAnim("Walk");
            return;
        }
        SetAnim("Stare");
        if (stateTimer > 3.5f) EnterState(State.Roam);
    }

    private void PickWaypoint(bool preferAwayFromPlayer)
    {
        if (waypoints == null || waypoints.Length == 0) return;
        int best = -1;
        float bestScore = float.MinValue;
        NavMeshPath testPath = new NavMeshPath();

        for (int tries = 0; tries < 8; tries++)
        {
            int i = Random.Range(0, waypoints.Length);
            if (waypoints[i] == null) continue;
            if (i == waypointIndex && waypoints.Length > 1) continue;

            Vector3 candidate = waypoints[i].position;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit candidateHit, 3f, NavMesh.AllAreas))
                candidate = candidateHit.position;

            bool reachable = agent.CalculatePath(candidate, testPath) && testPath.status == NavMeshPathStatus.PathComplete;
            float score = preferAwayFromPlayer && player != null
                ? Vector3.Distance(candidate, player.position)
                : Random.value;
            if (!reachable) score -= 1000f;

            if (score > bestScore) { bestScore = score; best = i; }
        }
        if (best < 0) best = (waypointIndex + 1) % waypoints.Length;
        waypointIndex = best;

        Vector3 target = waypoints[best].position;
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            target = hit.position;
        agent.SetDestination(target);
        SetAnim("Walk");
    }

    private bool CanSeePlayer()
    {
        if (Time.time - startTime < startDelay) return false;

        Vector3 eye = FacePoint.position;
        Vector3 chest = player.position + Vector3.up * 0.55f;
        Vector3 toPlayer = chest - eye;
        float dist = toPlayer.magnitude;

        float range = viewDistance;
        if (flashlight != null && flashlight.IsOn) range += flashlightBonus;
        if (playerMove != null && playerMove.IsCrouching) range *= crouchMultiplier;
        if (dist > range) return false;

        Vector3 flatDir = toPlayer; flatDir.y = 0f;
        if (dist > closeSenseDistance && Vector3.Angle(transform.forward, flatDir) > viewAngle * 0.5f)
            return false;

        int mask = ~((1 << 2) | (1 << gameObject.layer));
        Vector3 head = player.position + Vector3.up * 0.9f;
        return LineToPlayer(eye, chest, mask) || LineToPlayer(eye, head, mask);
    }

    private bool LineToPlayer(Vector3 from, Vector3 to, int mask)
    {
        Vector3 d = to - from;
        if (Physics.Raycast(from, d.normalized, out RaycastHit hit, d.magnitude + 0.3f, mask, QueryTriggerInteraction.Ignore))
            return hit.transform == player || hit.transform.IsChildOf(player);
        return false;
    }

    private bool Heard(float dist)
    {
        if (playerMove == null || !playerMove.IsMoving) return false;
        if (playerMove.IsSprinting && dist < hearSprintDistance) return true;
        return !playerMove.IsCrouching && dist < hearWalkDistance;
    }

    private void FacePlayer()
    {
        Vector3 d = player.position - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360f * Time.deltaTime);
    }

    private void SetAnim(string name, float fade = 0.25f)
    {
        if (animator == null || currentAnim == name) return;
        currentAnim = name;
        animator.CrossFadeInFixedTime(name, fade);
    }

    private void UpdateEyesAndMusic(bool alert)
    {
        eyeBlend = Mathf.MoveTowards(eyeBlend, alert ? 1f : 0f, Time.deltaTime * (alert ? 5f : 0.7f));
        if (eyeMat != null) eyeMat.SetColor("_EmissionColor", Color.Lerp(calmEyes, angryEyes, eyeBlend));
        if (eyeLight != null) eyeLight.intensity = Mathf.Lerp(calmLight, angryLight, eyeBlend);

        if (music != null && music.clip != null)
        {
            float target = alert ? musicVolume : 0f;
            music.volume = Mathf.MoveTowards(music.volume, target, Time.deltaTime * (alert ? 2f : 0.35f));
        }
    }

    private void UpdateFootsteps()
    {
        if (footstep == null) return;
        float speed = agent.velocity.magnitude;
        if (speed < 0.3f) { stepTimer = 0.1f; return; }
        stepTimer -= Time.deltaTime;
        if (stepTimer > 0f) return;
        bool running = speed > walkSpeed + 0.8f;
        stepTimer = running ? 0.28f : 0.8f;
        steps.pitch = Random.Range(0.85f, 1.05f);
        stepToggle = !stepToggle;
        if (!running && stepToggle && dragStep != null)
            steps.PlayOneShot(dragStep, 0.7f);
        else
            steps.PlayOneShot(footstep, running ? 1f : 0.65f);
    }

    public void InvestigateObject(Vector3 position)
    {
        if (state == State.Chase || state == State.Attack || isStunned) return;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;

        lastSeen = NavMesh.SamplePosition(position, out NavMeshHit hit, 5f, NavMesh.AllAreas)
            ? hit.position
            : position;
        EnterState(State.Investigate);
    }
    public void Stunned(float duration)
    {
        if (state == State.Attack) return;

        isStunned = true;
        stunTimer = duration;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    private void ContinueStunned()
    {
        if (!isStunned) return;
        stunTimer -= Time.deltaTime;

        if (stunTimer > 0f) return;
        isStunned = false;

        Debug.Log("Monster is no longer stunned. Monster will roam again.");
        EnterState(State.Roam);        
    }
}
