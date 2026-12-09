using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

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

    [Header("Mini-Games")]
    [SerializeField] private GameObject connectTheDotsHUD;
    [SerializeField] private GameObject wordSearchHUD;
    [SerializeField] private GameObject hangmanHUD;
    [SerializeField] private GameObject wordleHUD;

    [Header("Events")]
    [SerializeField]
    private UnityEvent onPuzzleCompleted =
        new UnityEvent();

    private GameObject currentPuzzle;
    private bool puzzleOpen;
    private bool puzzleSolved;

    private float previousTimeScale;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    private readonly List<Behaviour> suspendedScripts =
        new List<Behaviour>();

    public bool IsSolved => puzzleSolved;
    public bool IsOpen => puzzleOpen;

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
        if (puzzleSolved || puzzleOpen || Time.timeScale == 0f)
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

        gm.ShowPrompt("Press E to solve the puzzle");

        if (Input.GetKeyDown(KeyCode.E))
        {
            OpenPuzzle();
        }
    }

    private void SpawnPostIt()
    {
        List<Transform> availablePoints = new List<Transform>();

        foreach (Transform point in postItSpawnPoints)
        {
            if (point.gameObject.activeInHierarchy)
                availablePoints.Add(point);
        }

        if (availablePoints.Count == 0)
        {
            Debug.LogError("No active Post-it spawn points.", this);
            puzzlePostIt.SetActive(false);
            enabled = false;
            return;
        }

        // Select a random wall location.
        int randomIndex = Random.Range(0, availablePoints.Count);

        Transform selectedPoint = availablePoints[randomIndex];

        // Copy the position and rotation of the spawn point.
        puzzlePostIt.transform.SetPositionAndRotation(
            selectedPoint.position,
            selectedPoint.rotation
        );

        puzzlePostIt.SetActive(true);

        Debug.Log("Post-it spawned at " + selectedPoint.name);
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
        if (puzzleOpen || puzzleSolved || currentPuzzle == null)
            return;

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

        // Remove the Post-it from the wall.
        puzzlePostIt.SetActive(false);

        // Notify the hospital game manager.
        onPuzzleCompleted.Invoke();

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