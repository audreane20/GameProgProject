using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Attach to the elevator in Hospital. The prototype stays in a separate scene,
// but we keep the original scene loaded so the player and puzzle state survive.
[RequireComponent(typeof(HospitalElevator))]
public class HospitalBasementTravel : MonoBehaviour
{
    [SerializeField] private string basementSceneName = "HospitalBasement";
    [SerializeField] private Vector3 basementOffset = new Vector3(150f, 0f, 0f);
    [SerializeField] private float fadeSeconds = 0.45f;
    [SerializeField] private float travelSeconds = 1.5f;

    private HospitalElevator mainElevator;
    private BasementElevatorEndpoint basementElevator;
    private Scene basementScene;
    private Vector3 lastArrivalPosition;
    private Quaternion lastArrivalRotation;
    private Camera playerCamera;
    private bool previousOcclusionCulling;
    private bool savedOcclusionCulling;


    public bool IsTraveling { get; private set; }
    public bool IsInBasement { get; private set; }

    private void Awake()
    {
        mainElevator = GetComponent<HospitalElevator>();
    }

    public void TravelToBasement()
    {
        if (IsTraveling || IsInBasement)
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;
        ElevatorCodeLock codeLock = GetComponent<ElevatorCodeLock>();
        if (gm == null || !gm.CanInteractWithPuzzle || gm.Player == null ||
            codeLock == null || !codeLock.IsUnlocked)
            return;

        if (!Application.CanStreamedLevelBeLoaded(basementSceneName))
        {
            gm.DisplayHint("HospitalBasement is missing from the Build Profiles scene list.", 4f);
            return;
        }

        StartCoroutine(Travel(true));
    }

    public void TravelToFirstFloor()
    {
        EscapeGameManager gm = EscapeGameManager.Instance;
        if (IsTraveling || !IsInBasement || gm == null ||
            !gm.CanInteractWithPuzzle || gm.Player == null)
            return;

        StartCoroutine(Travel(false));
    }


    private IEnumerator Travel(bool goingDown)
    {
        EscapeGameManager gm = EscapeGameManager.Instance;
        IsTraveling = true;

        float previousTimeScale = Time.timeScale;
        gm.SetExternalGameplayPaused(true);
        Time.timeScale = 0f;

        yield return Fade(gm, 0f, 1f);

        if (goingDown)
        {
            mainElevator.SetSceneTransferDoors(false);

            if (basementElevator == null)
            {
                SceneManager.sceneLoaded += OnBasementLoaded;
                AsyncOperation operation = SceneManager.LoadSceneAsync(
                    basementSceneName, LoadSceneMode.Additive);
                if (operation != null)
                    yield return operation;
                SceneManager.sceneLoaded -= OnBasementLoaded;
            }

            if (basementElevator == null)
            {
                // Do not leave the player frozen or trapped if the scene is not configured.
                mainElevator.SetSceneTransferDoors(true);
                yield return Fade(gm, 1f, 0f);
                Time.timeScale = previousTimeScale;
                gm.SetExternalGameplayPaused(false);
                IsTraveling = false;
                gm.DisplayHint("Basement elevator is missing. Check HospitalBasement.", 4f);

                if (basementScene.IsValid() && basementScene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(basementScene);
                yield break;
            }
        }
        else
        {
            basementElevator.SetDoorsImmediately(false);
        }

        yield return new WaitForSecondsRealtime(Mathf.Max(0f, travelSeconds));

        // Both doors must be open on arrival, and the player must have solid
        // ground belonging to the destination scene before we change floors.
        Scene targetScene = goingDown ? basementScene : gameObject.scene;
        Vector3 arrival = goingDown ? basementElevator.ArrivalPosition : mainElevator.SceneArrivalPosition;
        Quaternion rotation = goingDown ? basementElevator.ArrivalRotation : mainElevator.SceneArrivalRotation;
        if (goingDown)
            basementElevator.SetDoorsImmediately(true);
        else
            mainElevator.SetSceneTransferDoors(true);
        Physics.SyncTransforms();

        if (!TryGetArrivalFloor(gm.Player, targetScene, arrival, out Vector3 groundedArrival))
        {
            // Try a safe position just outside the elevator, on its landing.
            arrival += rotation * Vector3.forward * 1.7f;
            if (!TryGetArrivalFloor(gm.Player, targetScene, arrival, out groundedArrival))
            {
                if (goingDown)
                {
                    basementElevator.SetDoorsImmediately(false);
                    mainElevator.SetSceneTransferDoors(true);
                }
                else
                {
                    mainElevator.SetSceneTransferDoors(false);
                    basementElevator.SetDoorsImmediately(true);
                }
                yield return Fade(gm, 1f, 0f);
                Time.timeScale = previousTimeScale;
                gm.SetExternalGameplayPaused(false);
                IsTraveling = false;
                gm.DisplayHint("Elevator destination has no safe floor.", 4f);
                Debug.LogError("No safe arrival floor in " + targetScene.name);
                yield break;
            }
        }

        // Baked occlusion data belongs to the original scene coordinates.
        // While inside the relocated basement, don't let it hide geometry.
        if (goingDown)
        {
            playerCamera = gm.Player.GetComponentInChildren<Camera>(true);
            if (playerCamera != null)
            {
                previousOcclusionCulling = playerCamera.useOcclusionCulling;
                savedOcclusionCulling = true;
                playerCamera.useOcclusionCulling = false;
            }
        }
        else if (savedOcclusionCulling && playerCamera != null)
        {
            playerCamera.useOcclusionCulling = previousOcclusionCulling;
            savedOcclusionCulling = false;
        }

        TeleportPlayer(gm.Player, groundedArrival, rotation);
        Physics.SyncTransforms();
        // Keep Hospital active so retry and pause-menu logic still restart the main game.
        yield return null;
        if ((gm.Player.position - groundedArrival).sqrMagnitude > 0.25f)
        {
            Debug.LogWarning("Player moved during elevator transfer. Restoring destination.");
            TeleportPlayer(gm.Player, groundedArrival, rotation);
        }
        Debug.Log("Elevator arrived in " + targetScene.name + " at " + gm.Player.position);
        lastArrivalPosition = groundedArrival;
        lastArrivalRotation = rotation;
        IsInBasement = goingDown;
        gm.RefreshProgressionObjective();

        yield return Fade(gm, 1f, 0f);

        Time.timeScale = previousTimeScale;
        gm.SetExternalGameplayPaused(false);
        IsTraveling = false;
    }

    // This runs before Start in the newly loaded scene. Move it away from Hospital so
    // their floors and walls cannot overlap. Re-register the basement's baked navmesh
    // at its new location before the monster initializes.
    private void OnBasementLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != basementSceneName || mode != LoadSceneMode.Additive)
            return;

        basementScene = scene;
        GameObject[] roots = scene.GetRootGameObjects();
        var surfaces = new List<NavMeshSurface>();
        var agents = new List<NavMeshAgent>();

        foreach (GameObject root in roots)
        {
            foreach (NavMeshSurface surface in root.GetComponentsInChildren<NavMeshSurface>())
            {
                if (!surface.isActiveAndEnabled) continue;
                surface.RemoveData();
                surfaces.Add(surface);
            }

            foreach (NavMeshAgent agent in root.GetComponentsInChildren<NavMeshAgent>())
            {
                if (!agent.enabled) continue;
                agent.enabled = false;
                agents.Add(agent);
            }
        }

        foreach (GameObject root in roots)
        {
            root.transform.position += basementOffset;
            // The basement must use the original player's camera.
            foreach (Camera camera in root.GetComponentsInChildren<Camera>(true))
                camera.enabled = false;
        }

        Physics.SyncTransforms();

        // A static batch cannot be relocated one member at a time. The editor
        // preparation tool clears the batching flag on the basement geometry.
        int batchedRenderers = 0;
        foreach (GameObject root in roots)
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>())
                if (renderer.isPartOfStaticBatch) batchedRenderers++;

        if (batchedRenderers > 0)
            Debug.LogWarning("Basement contains " + batchedRenderers + " statically batched renderers. " +
                "Run Tools/Hospital/Fix Basement Visibility in edit mode and save the scene.");

        foreach (NavMeshSurface surface in surfaces)
            surface.AddData();

        foreach (NavMeshAgent agent in agents)
            agent.enabled = true;

        Transform elevatorRoot = FindActiveObject(roots, "BasementElevator");
        if (elevatorRoot == null)
        {
            Debug.LogError("HospitalBasement needs an active BasementElevator object.");
            return;
        }

        // The copied elevator is a stationary cab. Remove its old travel controller
        // from operation if the component was left on the duplicate.
        HospitalElevator oldElevator = elevatorRoot.GetComponent<HospitalElevator>();
        if (oldElevator != null) oldElevator.enabled = false;
        ElevatorCodeLock oldLock = elevatorRoot.GetComponent<ElevatorCodeLock>();
        if (oldLock != null) oldLock.enabled = false;

        BasementElevatorEndpoint endpoint =
            elevatorRoot.gameObject.AddComponent<BasementElevatorEndpoint>();
        if (!endpoint.Initialize(this))
        {
            Destroy(endpoint);
            Debug.LogError("BasementElevator needs its original ElevatorCab and Floor1_Landing doors.");
            return;
        }

        basementElevator = endpoint;

        Transform wordle = FindActiveObject(roots, "WordlePuzzle");
        Transform keySpawns = FindActiveObject(roots, "KeySpawnPoints");

        EscapeGameManager.Instance?.RegisterBasement(
            wordle != null ? wordle.GetComponent<PuzzleSystem>() : null,
            keySpawns);
    }

    private static Transform FindActiveObject(GameObject[] roots, string objectName)
    {
        foreach (GameObject root in roots)
            foreach (Transform child in root.GetComponentsInChildren<Transform>(false))
                if (child.name == objectName && child.gameObject.activeInHierarchy)
                    return child;
        return null;
    }

    private static bool TryGetArrivalFloor(Transform player, Scene scene, Vector3 position,
        out Vector3 grounded)
    {
        grounded = position;
        // Do not exclude the player's entire layer: the floor can share it.
        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 0.35f, Vector3.down,
            0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.gameObject.scene != scene ||
                hit.collider.transform.IsChildOf(player) || hit.normal.y < 0.75f ||
                hit.distance >= best) continue;
            best = hit.distance;
            grounded = hit.point + Vector3.up * 0.055f;
        }
        return !float.IsPositiveInfinity(best);
    }

    private static void TeleportPlayer(Transform player, Vector3 position, Quaternion rotation)
    {
        ChildPlayerController movement = player.GetComponent<ChildPlayerController>();
        if (movement != null)
        {
            movement.TeleportForElevator(position, rotation);
            return;
        }

        CharacterController controller = player.GetComponent<CharacterController>();
        bool enabledBefore = controller != null && controller.enabled;
        if (enabledBefore) controller.enabled = false;
        player.SetPositionAndRotation(position, rotation);
        if (enabledBefore) controller.enabled = true;
        Physics.SyncTransforms();
    }

    private IEnumerator Fade(EscapeGameManager gm, float from, float to)
    {
        float duration = Mathf.Max(0.01f, fadeSeconds);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            gm.SetScreenFade(Mathf.Lerp(from, to, elapsed / duration));
            yield return null;
        }
        gm.SetScreenFade(to);
    }

    private void LateUpdate()
    {
        // The basement is 150 metres away from Hospital and only about 36
        // metres wide. A player who was accidentally reset to Hospital must
        // be returned to the actual basement, never left with mismatched progress.
        if (!IsInBasement || IsTraveling || Time.timeScale == 0f) return;
        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm == null || gm.Player == null || gm.IsOver || !gm.CanInteractWithPuzzle)
            return;
        Vector3 delta = gm.Player.position - lastArrivalPosition;
        delta.y = 0f;
        if (delta.sqrMagnitude > 90f * 90f)
        {
            Debug.LogWarning("Player left basement unexpectedly at " + gm.Player.position +
                ". Returning to " + lastArrivalPosition);
            TeleportPlayer(gm.Player, lastArrivalPosition, lastArrivalRotation);
        }
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnBasementLoaded;
    }
}
