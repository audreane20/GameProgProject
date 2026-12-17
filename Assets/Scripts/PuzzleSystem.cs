using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using TMPro;

public class PuzzleSystem : MonoBehaviour
{
    public enum PuzzleType
    {
        ConnectTheDots,
        WordSearch,
        Hangman,
        Wordle
    }

    [Header("Puzzle Settings")]
    [SerializeField] private PuzzleType puzzleType;
    [SerializeField] private float interactionDistance = 1.5f;

    [Header("Post-it Settings")]
    [SerializeField] private GameObject puzzlePostIt;
    [SerializeField] private Transform postItSpawnPoints;
    [SerializeField] private bool overrideVisualWithPostIt = true;
    [SerializeField] private bool useCustomPaperMesh;
    [SerializeField] private Material customPaperMaterial;
    [SerializeField] private string interactPrompt = "Press E to solve the puzzle";

    [Header("Progression")]
    [SerializeField] private PuzzleSystem prerequisitePuzzle;
    [SerializeField] private string prerequisiteLockedPrompt = "Inspect the hospital paper clue first";

    [Header("Mini-Games")]
    [SerializeField] private GameObject connectTheDotsHUD;
    [SerializeField] private GameObject wordSearchHUD;
    [SerializeField] private GameObject hangmanHUD;
    [SerializeField] private GameObject wordleHUD;

    [Header("Events")]
    [SerializeField]
    private UnityEvent onPuzzleCompleted =
        new UnityEvent();

    [SerializeField]
    private UnityEvent onPuzzleClosed =
        new UnityEvent();

    private GameObject currentPuzzle;
    private bool puzzleOpen;
    private bool puzzleSolved;
    private bool reviewingSolvedMessage;
    private int reviewOpenedFrame;

    private float previousTimeScale;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    private readonly List<Behaviour> suspendedScripts =
        new List<Behaviour>();

    public bool IsSolved => puzzleSolved;
    public bool IsOpen => puzzleOpen;
    public string SpawnedRoomId { get; private set; }

    private void Awake()
    {
        ApplyCollectibleVisual();
    }

    private void Start()
    {
        // Hide all mini-games when the scene starts.
        HideAllMiniGames();

        // Select the puzzle assigned in the Inspector.
        currentPuzzle = GetSelectedPuzzle();

        if (currentPuzzle == null || puzzlePostIt == null ||
            postItSpawnPoints == null)
        {
            Debug.LogError("Missing PuzzleSystem references.", this);
            enabled = false;
            return;
        }

        SpawnPostIt();
    }

    private void Update()
    {
        if (puzzleOpen)
        {
            if (reviewingSolvedMessage && Time.frameCount > reviewOpenedFrame &&
                (Input.GetKeyDown(KeyCode.Return) ||
                 Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                ClosePuzzle();
            }

            return;
        }

        if (Time.timeScale == 0f)
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;

        if (gm == null || gm.Player == null || gm.IsOver)
            return;

        if (!gm.CanInteractWithPuzzle)
            return;

        // Measure distance from the player's upper body.
        Vector3 playerPosition =
            gm.Player.position + Vector3.up * 0.8f;

        float distance = Vector3.Distance(
            playerPosition,
            puzzlePostIt.transform.position
        );

        if (distance > interactionDistance)
            return;

        // Prevent interaction through walls.
        if (Physics.Linecast(
            playerPosition,
            puzzlePostIt.transform.position,
            out RaycastHit hit,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            if (hit.transform != puzzlePostIt.transform &&
                !hit.transform.IsChildOf(puzzlePostIt.transform) &&
                !hit.transform.IsChildOf(gm.Player))
            {
                return;
            }
        }

        if (prerequisitePuzzle != null && !prerequisitePuzzle.IsSolved)
        {
            gm.ShowPrompt(prerequisiteLockedPrompt);
            return;
        }

        if (!puzzleSolved)
        {
            string lockedMessage = gm.GetProgressionLockMessage(this);
            if (!string.IsNullOrEmpty(lockedMessage))
            {
                gm.ShowPrompt(lockedMessage);
                return;
            }
        }

        gm.ShowPrompt(puzzleSolved
            ? "Press E to review the completed puzzle"
            : interactPrompt);

        if (Input.GetKeyDown(KeyCode.E))
        {
            OpenPuzzle();
        }
    }

    private void SpawnPostIt()
    {
        List<Transform> availablePoints = new List<Transform>();
        List<RaycastHit> hangmanWalls = new List<RaycastHit>();
        puzzlePostIt.SetActive(false);
        Physics.SyncTransforms();

        foreach (Transform point in postItSpawnPoints)
        {
            if (!point.gameObject.activeInHierarchy) continue;
            if (puzzleType == PuzzleType.Hangman)
            {
                if (!TryFindHangmanWall(point, out RaycastHit hit)) continue;
                hangmanWalls.Add(hit);
            }
            availablePoints.Add(point);
        }

        if (availablePoints.Count == 0)
        {
            Debug.LogError("No valid Post-it spawn points for " + puzzleType + ". Check the spawn markers; Hangman needs a solid wall.", this);
            puzzlePostIt.SetActive(false);
            enabled = false;
            return;
        }

        // Select a random wall location.
        int randomIndex = Random.Range(0, availablePoints.Count);

        Transform selectedPoint = availablePoints[randomIndex];
        RoomSpawnPoint room = selectedPoint.GetComponent<RoomSpawnPoint>();
        SpawnedRoomId = room != null ? room.RoomId : null;

        // Copy the position and rotation of the spawn point, and snap flush to the wall behind it if present.
        Vector3 spawnPos = selectedPoint.position;
        Quaternion spawnRot = selectedPoint.rotation;

        if (puzzleType == PuzzleType.Hangman)
        {
            RaycastHit hit = hangmanWalls[randomIndex];
            spawnPos = hit.point + hit.normal * 0.012f;
            spawnRot = Quaternion.LookRotation(hit.normal, Vector3.up);
        }
        else if (Physics.Raycast(
            selectedPoint.position + selectedPoint.forward * 0.3f,
            -selectedPoint.forward,
            out RaycastHit wallHit,
            1.2f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            spawnPos = wallHit.point + wallHit.normal * 0.012f;
            spawnRot = Quaternion.LookRotation(wallHit.normal, Vector3.up);
        }

        puzzlePostIt.transform.SetPositionAndRotation(spawnPos, spawnRot);
        ApplyCollectibleVisual();
        EnsurePostItTexture();
        puzzlePostIt.SetActive(true);

        Debug.Log("Post-it spawned at " + selectedPoint.name);
    }

    // A copied marker without a wall behind it is not a usable Hangman location.
    public static bool TryFindHangmanWall(Transform point, out RaycastHit hit)
    {
        if (!Physics.Raycast(point.position + point.forward * 0.3f,
            -point.forward, out hit, 1.2f, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
            return false;

        return hit.collider.gameObject.scene == point.gameObject.scene &&
            hit.collider.name.IndexOf("wall", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
            Mathf.Abs(hit.normal.y) < 0.2f &&
            Vector3.Dot(hit.normal, point.forward) > 0.9f;
    }

    public void ApplyCollectibleVisual()
    {
        if (!useCustomPaperMesh || puzzlePostIt == null)
            return;

        Mesh resolvedMesh = null;
#if UNITY_EDITOR
        resolvedMesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(PaperCollectibleVisual.DefaultPaperMeshAssetPath);
#endif
        if (resolvedMesh != null && !PaperMeshBuilder.HasValidFrontNormals(resolvedMesh))
            resolvedMesh = null;
        if (resolvedMesh == null)
            resolvedMesh = PaperMeshBuilder.GetOrCreateRuntimeMesh();

        MeshFilter mf = puzzlePostIt.GetComponentInChildren<MeshFilter>(true);
        if (mf != null && mf.sharedMesh != resolvedMesh)
            mf.sharedMesh = resolvedMesh;

        Material resolvedMat = customPaperMaterial;
#if UNITY_EDITOR
        if (resolvedMat == null)
            resolvedMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(PaperCollectibleVisual.DefaultPaperMaterialPath);
#endif
        Renderer rend = puzzlePostIt.GetComponentInChildren<Renderer>(true);
        if (rend != null && resolvedMat != null && rend.sharedMaterial != resolvedMat)
            rend.sharedMaterial = resolvedMat;

        puzzlePostIt.transform.localScale = Vector3.one;

        BoxCollider box = puzzlePostIt.GetComponentInChildren<BoxCollider>(true);
        if (box != null)
        {
            box.center = new Vector3(0f, 0f, 0.006f);
            box.size = new Vector3(PaperMeshBuilder.SheetWidth, PaperMeshBuilder.SheetHeight, 0.045f);
        }
    }

    private void EnsurePostItTexture()
    {
        if (!overrideVisualWithPostIt || puzzlePostIt == null)
            return;

        Renderer rend = puzzlePostIt.GetComponentInChildren<Renderer>();
        if (rend == null)
            return;

        Material mat = rend.sharedMaterial;
        if (mat != null && (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") != null : mat.mainTexture != null))
            return;

        Texture2D tex = Resources.Load<Texture2D>("PostitNote");
        if (tex == null)
            return;

        Material inst = rend.material;
        if (inst.HasProperty("_BaseMap")) inst.SetTexture("_BaseMap", tex);
        if (inst.HasProperty("_MainTex")) inst.SetTexture("_MainTex", tex);
        if (inst.HasProperty("_EmissionMap")) inst.SetTexture("_EmissionMap", tex);
        if (inst.HasProperty("_BaseColor")) inst.SetColor("_BaseColor", Color.white);
        if (inst.HasProperty("_EmissionColor"))
        {
            inst.EnableKeyword("_EMISSION");
            inst.SetColor("_EmissionColor", new Color(0.45f, 0.42f, 0.18f, 1f));
        }
    }

    private GameObject GetSelectedPuzzle()
    {
        switch (puzzleType)
        {
            case PuzzleType.ConnectTheDots:
                return connectTheDotsHUD;

            case PuzzleType.WordSearch:
                return wordSearchHUD;

            case PuzzleType.Hangman:
                return hangmanHUD;

            case PuzzleType.Wordle:
                return wordleHUD;

            default:
                return null;
        }
    }

    private void HideAllMiniGames()
    {
        if (connectTheDotsHUD != null)
            connectTheDotsHUD.SetActive(false);

        if (wordSearchHUD != null)
            wordSearchHUD.SetActive(false);

        if (hangmanHUD != null)
            hangmanHUD.SetActive(false);

        if (wordleHUD != null)
            wordleHUD.SetActive(false);
    }

    private void OpenPuzzle()
    {
        if (puzzleOpen || currentPuzzle == null)
            return;

        reviewingSolvedMessage = puzzleSolved;
        reviewOpenedFrame = Time.frameCount;
        puzzleOpen = true;

        // Remember the current gameplay settings.
        previousTimeScale = Time.timeScale;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        // Temporarily disable gameplay scripts.
        SuspendScripts<PauseMenu>();
        SuspendScripts<MonsterAI>();
        SuspendScripts<PickUpScript>();

        // Freeze gameplay.
        Time.timeScale = 0f;

        // Allow the player to use the mouse.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Display the selected puzzle above the hospital HUD.
        Canvas puzzleCanvas = currentPuzzle.GetComponent<Canvas>();

        if (puzzleCanvas != null)
            puzzleCanvas.sortingOrder = 100;

        currentPuzzle.SetActive(true);

        if (reviewingSolvedMessage)
        {
            GameObject solvedPopup = FindSolvedPopup();

            if (solvedPopup != null)
                solvedPopup.SetActive(true);
            else
            {
                Debug.LogWarning("The solved popup is missing.", this);
                ClosePuzzle();
            }
        }
    }

    private GameObject FindSolvedPopup()
    {
        if (currentPuzzle == null)
            return null;

        foreach (Transform child in currentPuzzle.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "SolvedPopUp" || child.name == "SolvedPopup")
                return child.gameObject;
        }

        return null;
    }

    // Update the existing solved popup without creating another Canvas.
    public void SetSolvedMessage(string message, bool showKey)
    {
        GameObject solvedPopup = FindSolvedPopup();
        if (solvedPopup == null)
            return;

        TMP_Text winningText = solvedPopup.GetComponentInChildren<TMP_Text>(true);
        if (winningText != null)
            winningText.text = message;

        foreach (Transform child in solvedPopup.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "GoldenKey")
                child.gameObject.SetActive(showKey);
        }
    }

    private void AddContinueHint()
    {
        GameObject solvedPopup = FindSolvedPopup();
        if (solvedPopup == null)
            return;

        TMP_Text winningText = solvedPopup.GetComponentInChildren<TMP_Text>(true);
        if (winningText == null)
            return;

        if (!winningText.text.Contains("Press Enter"))
        {
            winningText.text += "\n\n<size=70%>Press Enter to continue</size>";
        }

        // Fit the longer success message, including the Enter instruction.
        winningText.fontSizeMin = 16f;
        winningText.fontSizeMax = Mathf.Max(16f, winningText.fontSize);
        winningText.enableAutoSizing = true;
    }

    private void SuspendScripts<T>() where T : Behaviour
    {
        T[] scripts = FindObjectsByType<T>(
            FindObjectsSortMode.None
        );

        foreach (T script in scripts)
        {
            if (script.enabled)
            {
                suspendedScripts.Add(script);
                script.enabled = false;
            }
        }
    }

    // Called when the player successfully solves the puzzle.
    public void PuzzleCompleted()
    {
        if (!puzzleOpen || puzzleSolved)
            return;

        puzzleSolved = true;

        // Keep the Post-it available so the solved message can be reviewed.

        // Notify the game manager once, then add the Enter hint
        // after any reward-specific message has been set.
        onPuzzleCompleted.Invoke();
        EscapeGameManager.Instance?.OnProgressionPuzzleSolved(this);
        AddContinueHint();

        Debug.Log("Puzzle completed!");
    }

    // Called after the solved popup disappears.
    public void ClosePuzzle()
    {
        if (!puzzleOpen)
            return;

        puzzleOpen = false;

        HideAllMiniGames();

        // Restore the suspended gameplay scripts.
        foreach (Behaviour script in suspendedScripts)
        {
            if (script != null)
                script.enabled = true;
        }

        suspendedScripts.Clear();

        // Restore gameplay and mouse settings.
        Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;

        if (!reviewingSolvedMessage)
            onPuzzleClosed.Invoke();

        reviewingSolvedMessage = false;
    }

    private void OnDisable()
    {
        if (puzzleOpen)
            ClosePuzzle();
    }

    // Display possible Post-it locations in the Scene view.
    private void OnDrawGizmos()
    {
        if (postItSpawnPoints == null)
            return;

        Matrix4x4 originalMatrix = Gizmos.matrix;
        Color originalColor = Gizmos.color;

        foreach (Transform point in postItSpawnPoints)
        {
            if (point == null)
                continue;

            Gizmos.color = point.gameObject.activeSelf
                ? Color.yellow
                : Color.gray;

            Gizmos.matrix = Matrix4x4.TRS(
                point.position,
                point.rotation,
                Vector3.one
            );

            // Preview the Post-it dimensions.
            Gizmos.DrawWireCube(
                Vector3.zero,
                new Vector3(0.25f, 0.25f, 0.005f)
            );

            // Show the spawn point's orientation.
            Gizmos.DrawLine(
                Vector3.zero,
                Vector3.forward * 0.3f
            );
        }

        Gizmos.matrix = originalMatrix;
        Gizmos.color = originalColor;
    }
}
