using System.Collections; // For IEnumerator and coroutines
using TMPro; // For objectives, prompts and story messages
using UnityEngine;
using UnityEngine.AI; // For stopping and restoring the monster navigation
using UnityEngine.Rendering.Universal; // For the player camera post-processing settings
using UnityEngine.SceneManagement; // For restarting the hospital and loading the ending
using UnityEngine.UI; // For the canvas scaler and fade image

// Runs the hospital opening, escape objectives and what happens when the player wins or gets caught
public class EscapeGameManager : MonoBehaviour
{
    // Lets the puzzle, key and exit scripts reach the same game manager
    public static EscapeGameManager Instance { get; private set; }

    // Assign the conversation, characters and pause menu from the hospital scene
    [Header("Story Opening")]
    [SerializeField] private BedWakeUpIntro bedWakeUpIntro;
    [SerializeField] private HospitalConversation hospitalConversation;
    [SerializeField] private GameObject motherObject;
    [SerializeField] private GameObject nurseObject;
    [SerializeField] private PauseMenu pauseMenu;

    [Header("Puzzles")]
    [SerializeField] private PuzzleSystem paperPuzzle;
    [SerializeField] private PuzzleSystem puzzle;

    [Header("Four Puzzle Progression (Hospital)")]
    [SerializeField] private bool useFourPuzzleProgression;
    [SerializeField] private PuzzleSystem hangmanPuzzle;
    [SerializeField] private PuzzleSystem wordlePuzzle;
    [SerializeField] private GameObject staircaseBlockers;
    [SerializeField] private ElevatorCodeLock elevatorCodeLock;

    // The key can appear at any of the spawn points assigned in the Inspector
    [Header("Key")]
    [SerializeField] private KeyPickup key;
    [SerializeField] private Transform[] keySpawnPoints;

    [Header("Ending")]
    [SerializeField] private string escapeSceneName = "EndingScene";
    [SerializeField] private float fadeOutTime = 2.5f;

    [Header("Audio")]
    [SerializeField] private AudioClip ambience;

    [SerializeField, Range(0f, 1f)]
    private float ambienceVolume = 0.35f;

    [SerializeField] private AudioClip keyPickupSound;
    [SerializeField] private AudioClip doorLockedSound;
    [SerializeField] private AudioClip doorOpenSound;
    [SerializeField] private AudioClip footstepSound;
    [SerializeField] private AudioClip[] scarySounds;

    [SerializeField]
    private Vector2 scarySoundInterval = new Vector2(18f, 40f);

    [Header("Player")]
    [SerializeField] private bool givePlayerFlashlight = true;

    [Header("Caught by the monster")]

    [SerializeField] private Sprite deathBackground;






    [SerializeField]
    private string[] caughtQuotes =
    {
        "You can't stop now...",
        "It saw you move.",
        "Don't. Move.",
        "It's still hungry...",
        "When its eyes turn red... freeze."
    };

    [SerializeField] private float quoteTime = 3.5f;

    // Other scripts can check progress while this manager controls when the key is collected
    public bool HasKey { get; private set; }
    public Transform Player { get; private set; }
    public bool IsOver => escaping || caught;

    // Keep the puzzle closed during the opening, pause states, and after a win or loss
    public bool CanInteractWithPuzzle => !openingInProgress && !externalPaused && !IsOver;

    private TextMeshProUGUI objectiveText;

    private TextMeshProUGUI viewHintText;
    private TextMeshProUGUI promptText;
    private TextMeshProUGUI messageText;

    private Image fadeImage;
    private int promptFrame = -1;
    private Coroutine messageRoutine;
    private AudioSource sfx;
    private AudioSource hospitalAmbience;
    [SerializeField, Range(0f, 1f)] private float puzzleAmbienceFactor = 0.1f;

    // Remember which scene to restart so a retry can skip the opening dialogue
    private static int retryScene = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRetry() => retryScene = -1;

    private bool escaping;
    private bool caught;
    private bool openingInProgress = true;
    private bool waitingForPuzzle;
    private bool keySpawnFailed;
    private bool externalPaused;
    private bool extMoveWasEnabled;
    private bool extStepsWasEnabled;
    private bool extPickWasEnabled;
    private bool extPauseWasEnabled;
    private bool extMonsterWasEnabled;
    private bool extAgentWasStopped;
    private bool extAgentSaved;
    private MonsterAI extPausedMonster;
    private NavMeshAgent extPausedAgent;
    private ChildPlayerController extPausedMovement;
    private ChildFootsteps extPausedSteps;
    private PickUpScript extPausedPickup;
    private PauseMenu extPausedMenu;

    // Remember the gameplay settings during the opening
    private ChildPlayerController openingMovement;
    private bool movementWasEnabled;

    private MonsterAI openingMonster;
    private bool monsterWasEnabled;

    private NavMeshAgent openingAgent;
    private bool agentWasStopped;
    private bool agentStateSaved;

    private bool pauseWasEnabled;
    private bool openingStateSaved;

    private void Awake()
    {
        Instance = this;
    }

    // Set up the player, objective text and puzzle before starting the opening
    private void Start()
    {
        GameObject playerObject = GameObject.FindWithTag("Player");
        if (playerObject == null)
        {
            ChildPlayerController pc = FindFirstObjectByType<ChildPlayerController>(FindObjectsInactive.Include);
            if (pc != null) playerObject = pc.gameObject;
        }
        Player = playerObject != null ? playerObject.transform : null;

        if (bedWakeUpIntro == null)
            bedWakeUpIntro = FindFirstObjectByType<BedWakeUpIntro>(FindObjectsInactive.Include);

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;

        BuildUI();
        if (bedWakeUpIntro != null && pauseMenu != null)
        {
            if (pauseMenu.pausePanel != null) pauseMenu.pausePanel.SetActive(false);
            if (pauseMenu.controlsPanel != null) pauseMenu.controlsPanel.SetActive(false);
            Canvas hudCanvas = pauseMenu.GetComponent<Canvas>();
            if (hudCanvas != null) hudCanvas.enabled = false;
        }
        if (Player != null && Player.gameObject.activeInHierarchy)
            SetUpPlayer();
        if (useFourPuzzleProgression)
        {
            // The existing Puzzle field is the cafeteria Word Search in this layout.
            waitingForPuzzle = true;
            if (paperPuzzle == null || puzzle == null || hangmanPuzzle == null ||
                staircaseBlockers == null || elevatorCodeLock == null)
                Debug.LogWarning("Finish assigning the four-puzzle progression references.", this);

            if (elevatorCodeLock != null)
                elevatorCodeLock.ConfigureHangmanPuzzle(hangmanPuzzle);
        }
        else
        {
            ResolveProgressionPuzzles();
            waitingForPuzzle = puzzle != null && puzzle.isActiveAndEnabled && !puzzle.IsSolved;
        }
        // Keep the key hidden until the player solves the puzzle
        if (waitingForPuzzle && key != null)
            key.gameObject.SetActive(false);
        else
            PlaceKey();

        // The escape objective appears after the story opening
        SetObjective("");

        bool retry = retryScene >= 0 && retryScene == gameObject.scene.buildIndex;
        retryScene = -1;
        StartCoroutine(Intro(retry));
    }

    private void LateUpdate()
    {
        // Lower the hospital ambience while the puzzle is open even though game time is paused
        if (hospitalAmbience != null)
        {
            bool anyOpen = (puzzle != null && puzzle.IsOpen) ||
                           (paperPuzzle != null && paperPuzzle.IsOpen) ||
                           (hangmanPuzzle != null && hangmanPuzzle.IsOpen) ||
                           (wordlePuzzle != null && wordlePuzzle.IsOpen) ||
                           (elevatorCodeLock != null && elevatorCodeLock.IsKeypadOpen);
            float target = anyOpen ? puzzleAmbienceFactor : 1f;
            hospitalAmbience.volume = Mathf.MoveTowards(hospitalAmbience.volume,
                ambienceVolume * target, ambienceVolume * 4f * Time.unscaledDeltaTime);
        }

        // Also works when a prefab is placed without a scene event reference
        if (waitingForPuzzle && !keySpawnFailed && CanRevealKey())
            RevealKey();

        if (messageText != null)
            messageText.enabled = Time.timeScale > 0f;

        // Clear interaction prompts when nothing refreshes them
        if (promptText != null && promptFrame < Time.frameCount)
            promptText.text = "";
    }

    // The door, puzzle and close objects can use this to show an interaction prompt
    public void ShowPrompt(string text)
    {
        if (openingInProgress || IsOver || promptText == null)
            return;

        promptText.text = text;
        promptFrame = Time.frameCount;
    }

    // Update the objective when the player collects the key
    public void OnKeyPickedUp()
    {
        HasKey = true;

        PlaySound(keyPickupSound, 0.9f);
        ShowMessage("You found the key!", 3f);
        SetObjective("Escape through the front door");
    }

    // Tell the player what they still need before they can leave
    public void OnDoorLocked()
    {
        PlaySound(doorLockedSound, 0.7f);

        string msg;
        if (useFourPuzzleProgression)
            msg = "It's locked. " + GetOpeningObjectiveText() + ".";
        else if (paperPuzzle != null && paperPuzzle.isActiveAndEnabled && !paperPuzzle.IsSolved)
            msg = "It's locked. Find the torn paper note on Floor 2 first.";
        else if (waitingForPuzzle)
            msg = "It's locked. Find and solve the key Post-It in the Cafeteria first.";
        else
            msg = "It's locked. Search Floor 1 (Radiology or rooms) for the key...";

        ShowMessage(msg, 3f);
    }

    public void OnExitOpened()
    {
        if (openingInProgress || IsOver)
            return;

        escaping = true;

        PlaySound(doorOpenSound, 1f);
        SetObjective("");

        StartCoroutine(EscapeSequence());
    }

    // Play the hospital conversation and fade into the nightmare before giving control to the player
    private IEnumerator Intro(bool retry)
    {
        // Keep the scene hidden until its scripts finish starting
        SetFade(1f);
        yield return null;

        SaveAndSuspendOpeningGameplay();

        if (bedWakeUpIntro != null)
        {
            SetFade(0f);

            if (retry)
            {
                bedWakeUpIntro.SkipForRetry();
                yield return null;
            }
            else
            {
                bedWakeUpIntro.OnPowerOutage += HandleOpeningPowerOutage;
                // Wait one frame for BedWakeUpIntro.Start() to begin, then wait until it finishes.
                yield return null;
                while (bedWakeUpIntro.IsPlaying)
                    yield return null;
                bedWakeUpIntro.OnPowerOutage -= HandleOpeningPowerOutage;
            }

            // Re-resolve Player now that BedWakeUpIntro has activated ChildPlayer.
            GameObject activePlayer = GameObject.FindWithTag("Player");
            if (activePlayer != null)
                Player = activePlayer.transform;
            SetUpPlayer();
            SaveAndSuspendOpeningGameplay();
        }
        else
        {
            if (!retry)
            {
                // Show the mother and nurse during the conversation.
                SetFade(0f);

                if (hospitalConversation != null)
                {
                    yield return hospitalConversation.PlayOpening();
                }
                else
                {
                    Debug.LogWarning(
                        "Assign HospitalConversationManager to the " +
                        "Hospital Conversation field on EscapeGameManager."
                    );
                }

                ShowMessage(
                    "Child: I'm tired... I think I'll close my eyes.",
                    3f
                );

                yield return new WaitForSeconds(3.5f);

                // The child closes his eyes.
                for (float t = 0f; t < 2f; t += Time.deltaTime)
                {
                    SetFade(t / 2f);
                    yield return null;
                }

                SetFade(1f);
                ClearMessage();
            }

            // The family is absent from the nightmare.
            if (motherObject != null)
                motherObject.SetActive(false);

            if (nurseObject != null)
                nurseObject.SetActive(false);

            if (!retry)
            {
                yield return new WaitForSeconds(2f);

                // The nightmare hospital becomes visible.
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    SetFade(1f - t / 3f);
                    yield return null;
                }

            }
        }

        SetFade(0f);
        RestoreOpeningGameplay();
        openingInProgress = false;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        SetObjective(GetOpeningObjectiveText());

        // Start the horror audio when the nightmare begins
        StartAmbience();

        if (scarySounds != null && scarySounds.Length > 0)
            StartCoroutine(ScarySoundLoop());

        // Skip the opening tips when the player is retrying the same scene
        if (retry) yield break;

        if (bedWakeUpIntro == null)
        {
            ShowMessage(
                "Where did everyone go? Something is wrong...",
                4f
            );

            yield return new WaitForSeconds(5f);

            if (IsOver)
                yield break;
        }

        string wakeHint = useFourPuzzleProgression
            ? "F toggles your flashlight. " + GetOpeningObjectiveText() + "."
            : (paperPuzzle != null && paperPuzzle.isActiveAndEnabled && !paperPuzzle.IsSolved)
            ? "F toggles your flashlight. Find the torn paper note on Floor 2 and press E."
            : (waitingForPuzzle
                ? "F toggles your flashlight. Find the glowing Post-It in the Cafeteria and press E."
                : "F toggles your flashlight. Find the key and get out.");
        ShowMessage(wakeHint, 4f);

        yield return new WaitForSeconds(6f);

        if (!IsOver)
        {
            ShowMessage("Something walks these halls. " + "If its eyes turn red... don't move.", 5f);
        }
    }

    // Save which controls and monster systems are active before turning them off for the opening
    private void SaveAndSuspendOpeningGameplay()
    {
        bool firstSave = !openingStateSaved;

        openingMovement = Player != null
            ? Player.GetComponent<ChildPlayerController>()
            : null;

        if (firstSave || !movementWasEnabled)
            movementWasEnabled = openingMovement != null && openingMovement.enabled;

        if (openingMonster == null)
            openingMonster = FindFirstObjectByType<MonsterAI>(FindObjectsInactive.Include);

        if (firstSave)
            monsterWasEnabled = openingMonster != null && openingMonster.enabled;

        if (openingAgent == null && openingMonster != null)
            openingAgent = openingMonster.GetComponent<NavMeshAgent>();

        // Stop an existing navigation path as well as the AI script
        if (openingAgent != null && openingAgent.enabled && openingAgent.isOnNavMesh)
        {
            if (!agentStateSaved)
            {
                agentWasStopped = openingAgent.isStopped;
                agentStateSaved = true;
            }
            openingAgent.isStopped = true;
        }

        if (pauseMenu == null)
            pauseMenu = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);

        if (firstSave)
            pauseWasEnabled = pauseMenu != null && pauseMenu.enabled;
        openingStateSaved = true;

        // Disable pause and hide HUD Canvas during the opening intro/conversation.
        if (pauseMenu != null)
        {
            if (pauseMenu.pausePanel != null) pauseMenu.pausePanel.SetActive(false);
            if (pauseMenu.controlsPanel != null) pauseMenu.controlsPanel.SetActive(false);
            Canvas hudCanvas = pauseMenu.GetComponent<Canvas>();
            if (hudCanvas != null) hudCanvas.enabled = false;
            pauseMenu.enabled = false;
        }

        if (openingMovement != null)
            openingMovement.enabled = false;

        if (openingMonster != null)
        {
            openingMonster.enabled = false;
            if (bedWakeUpIntro != null)
                openingMonster.gameObject.SetActive(false);
        }
    }

    // Put the controls and monster systems back the way they were before the opening
    private void RestoreOpeningGameplay()
    {
        if (!openingStateSaved)
            return;

        if (openingMovement != null)
            openingMovement.enabled = movementWasEnabled || bedWakeUpIntro != null;

        if (openingMonster != null)
        {
            if (!openingMonster.gameObject.activeSelf)
                openingMonster.gameObject.SetActive(true);
            openingMonster.enabled = monsterWasEnabled || bedWakeUpIntro != null;
        }

        if (agentStateSaved &&
            openingAgent != null &&
            openingAgent.enabled &&
            openingAgent.isOnNavMesh)
        {
            openingAgent.isStopped = agentWasStopped;
        }

        if (pauseMenu != null)
        {
            if (pauseMenu.pausePanel != null) pauseMenu.pausePanel.SetActive(false);
            if (pauseMenu.controlsPanel != null) pauseMenu.controlsPanel.SetActive(false);
            Canvas hudCanvas = pauseMenu.GetComponent<Canvas>();
            if (hudCanvas != null) hudCanvas.enabled = true;
            pauseMenu.enabled = pauseWasEnabled || bedWakeUpIntro != null;
        }

        openingStateSaved = false;
    }

    // Set up the camera, flashlight and footstep sound for the hospital
    private void SetUpPlayer()
    {
        Camera cam = Player != null ? Player.GetComponentInChildren<Camera>() : Camera.main;

        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            var data = cam.GetUniversalAdditionalCameraData();

            if (data != null)
                data.renderPostProcessing = true;

            if (givePlayerFlashlight &&
                cam.GetComponent<Flashlight>() == null)
            {
                cam.gameObject.AddComponent<Flashlight>();
            }
        }

        if (Player != null && footstepSound != null)
        {
            var steps = Player.GetComponent<ChildFootsteps>();

            if (steps == null)
                steps = Player.gameObject.AddComponent<ChildFootsteps>();

            steps.clip = footstepSound;
        }
    }

    private static bool IsSolved(PuzzleSystem stage)
    {
        return stage != null && stage.IsSolved;
    }

    private bool CanRevealKey()
    {
        if (!useFourPuzzleProgression)
            return IsSolved(puzzle);

        return IsSolved(paperPuzzle) && IsSolved(puzzle) &&
               IsSolved(hangmanPuzzle) && IsSolved(wordlePuzzle) &&
               elevatorCodeLock != null && elevatorCodeLock.IsUnlocked;
    }

    // Enforce the puzzle order even if the player finds a later note early.
    public string GetProgressionLockMessage(PuzzleSystem stage)
    {
        if (!useFourPuzzleProgression)
            return null;

        if (stage == puzzle && !IsSolved(paperPuzzle))
            return "Solve the Connect the Dots puzzle first.";
        if (stage == hangmanPuzzle && (!IsSolved(paperPuzzle) || !IsSolved(puzzle)))
            return "Solve the cafeteria Word Search first.";
        if (stage == wordlePuzzle &&
            (!IsSolved(hangmanPuzzle) || elevatorCodeLock == null || !elevatorCodeLock.IsUnlocked))
            return "Unlock the elevator first.";

        return null;
    }

    // Called once per puzzle, before adding the Enter instruction.
    public void OnProgressionPuzzleSolved(PuzzleSystem stage)
    {
        if (!useFourPuzzleProgression || stage == null || IsOver)
            return;

        if (stage == paperPuzzle)
        {
            stage.SetSolvedMessage(
                "<size=150%><b>Puzzle solved!</b></size>\nThe vent is now accessible. Find it in Room 204 to reach the cafeteria.", false);
            SetObjective("Use the vent to reach the cafeteria");
        }
        else if (stage == puzzle)
        {
            if (staircaseBlockers != null)
                staircaseBlockers.SetActive(false);

            stage.SetSolvedMessage(
                "<size=150%><b>Puzzle solved!</b></size>\nThe staircase is unlocked. Go to Floor 1 and search for the next Post-it.", false);
            SetObjective("Go downstairs and find the Hangman Post-it");
        }
        else if (stage == hangmanPuzzle)
        {
            if (elevatorCodeLock != null)
                elevatorCodeLock.RevealCode();
            else
                stage.SetSolvedMessage("Puzzle solved! Elevator code lock is not assigned.", false);
        }
        else if (stage == wordlePuzzle)
        {
            RevealKey();
            stage.SetSolvedMessage(
                !waitingForPuzzle
                    ? "<size=150%><b>Puzzle solved!</b></size>\nThe key is hidden in another room somewhere in the hospital. Find it and return to the main exit."
                    : "Puzzle solved! The key could not be placed. Check the game manager setup.",
                !waitingForPuzzle);
        }
    }

    // The final puzzle reveals one key at one of the assigned spawn locations.
    public void RevealKey()
    {
        if (!waitingForPuzzle || !CanRevealKey() || HasKey || IsOver || keySpawnFailed)
            return;

        if (key == null)
        {
            Debug.LogError("Assign the hospital key on EscapeGameManager.", this);
            keySpawnFailed = true;
            return;
        }

        bool placed = PlaceKey();
        if (useFourPuzzleProgression && !placed)
        {
            Debug.LogError("Assign at least one active key spawn point.", this);
            keySpawnFailed = true;
            return;
        }

        waitingForPuzzle = false;
        key.gameObject.SetActive(true);
        SetObjective(useFourPuzzleProgression
            ? "Find the key in a room anywhere in the hospital"
            : "Find the key on Floor 1");
        ShowMessage(useFourPuzzleProgression
            ? "The key has appeared somewhere in the hospital!"
            : "The key has appeared downstairs on Floor 1!", 4f);
    }

    private void ResolveProgressionPuzzles()
    {
        PuzzleSystem[] allPuzzles = FindObjectsByType<PuzzleSystem>(FindObjectsInactive.Include);
        if (puzzle == null)
        {
            foreach (PuzzleSystem candidate in allPuzzles)
            {
                if (candidate != null && candidate != paperPuzzle && candidate.isActiveAndEnabled)
                {
                    puzzle = candidate;
                    break;
                }
            }
            if (puzzle == null && allPuzzles.Length > 0)
                puzzle = allPuzzles[0];
        }

        if (paperPuzzle == null)
        {
            foreach (PuzzleSystem candidate in allPuzzles)
            {
                if (candidate != null && candidate != puzzle && candidate.isActiveAndEnabled)
                {
                    paperPuzzle = candidate;
                    break;
                }
            }
        }
    }

    private string GetOpeningObjectiveText()
    {
        if (useFourPuzzleProgression)
        {
            if (HasKey)
                return "Escape through the front door";
            if (!IsSolved(paperPuzzle))
                return "Find the torn paper note on Floor 2";
            if (!IsSolved(puzzle))
                return "Find the cafeteria Word Search Post-it";
            if (!IsSolved(hangmanPuzzle))
                return "Find the Hangman Post-it on Floor 1";
            if (elevatorCodeLock == null || !elevatorCodeLock.IsUnlocked)
                return "Find the elevator and enter the access code";
            if (!IsSolved(wordlePuzzle))
                return "Find the Wordle Post-it in the basement";
            return "Find the key anywhere in the hospital";
        }
        if (paperPuzzle != null && paperPuzzle.isActiveAndEnabled && !paperPuzzle.IsSolved)
            return "Find the torn paper note";
        if (waitingForPuzzle)
            return "Find the key Post-It in the Cafeteria";
        return "Find the key to the front door";
    }

    // The basement scene is loaded later, so its puzzle and spawn points are assigned at runtime.
    public void RegisterBasement(PuzzleSystem basementPuzzle, Transform basementKeySpawnPoints)
    {
        if (!useFourPuzzleProgression)
            return;

        if (basementPuzzle != null)
            wordlePuzzle = basementPuzzle;
        else
            Debug.LogWarning("Create an active WordlePuzzle object in HospitalBasement.", this);

        var points = new System.Collections.Generic.List<Transform>();
        if (keySpawnPoints != null)
            foreach (Transform point in keySpawnPoints)
                if (point != null && !points.Contains(point))
                    points.Add(point);

        if (basementKeySpawnPoints != null)
            foreach (Transform point in basementKeySpawnPoints)
                if (point != null && !points.Contains(point))
                    points.Add(point);

        keySpawnPoints = points.ToArray();
    }

    public void RefreshProgressionObjective()
    {
        SetObjective(GetOpeningObjectiveText());
    }

    public void SetObjectiveText(string text)
    {
        SetObjective(text);
    }

    public void DisplayHint(string text, float seconds)
    {
        ShowMessage(text, seconds);
    }

    public void ClearHint()
    {
        ClearMessage();
    }

    public void SetScreenFade(float alpha)
    {
        SetFade(alpha);
    }

    public void PlayOneShotSfx(AudioClip clip, float volume)
    {
        PlaySound(clip, volume);
    }

    public void SetExternalGameplayPaused(bool paused)
    {
        if (paused == externalPaused)
            return;

        if (paused)
        {
            externalPaused = true;

            extPausedMovement = Player != null
                ? Player.GetComponent<ChildPlayerController>()
                : FindAnyObjectByType<ChildPlayerController>();
            extMoveWasEnabled = extPausedMovement != null && extPausedMovement.enabled;
            if (extPausedMovement != null)
                extPausedMovement.enabled = false;

            extPausedSteps = Player != null
                ? Player.GetComponent<ChildFootsteps>()
                : FindAnyObjectByType<ChildFootsteps>();
            extStepsWasEnabled = extPausedSteps != null && extPausedSteps.enabled;
            if (extPausedSteps != null)
                extPausedSteps.enabled = false;

            extPausedPickup = Player != null
                ? Player.GetComponentInChildren<PickUpScript>()
                : FindAnyObjectByType<PickUpScript>();
            extPickWasEnabled = extPausedPickup != null && extPausedPickup.enabled;
            if (extPausedPickup != null)
                extPausedPickup.enabled = false;

            extPausedMonster = FindAnyObjectByType<MonsterAI>();
            extMonsterWasEnabled = extPausedMonster != null && extPausedMonster.enabled;
            extPausedAgent = extPausedMonster != null ? extPausedMonster.GetComponent<NavMeshAgent>() : null;
            extAgentSaved = false;
            if (extPausedAgent != null && extPausedAgent.enabled && extPausedAgent.isOnNavMesh)
            {
                extAgentWasStopped = extPausedAgent.isStopped;
                extPausedAgent.isStopped = true;
                extAgentSaved = true;
            }
            if (extPausedMonster != null)
                extPausedMonster.enabled = false;

            if (pauseMenu == null)
                pauseMenu = FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include);
            extPausedMenu = pauseMenu;
            extPauseWasEnabled = extPausedMenu != null && extPausedMenu.enabled;
            if (extPausedMenu != null)
                extPausedMenu.enabled = false;
        }
        else
        {
            if (extPausedMovement != null && extMoveWasEnabled)
                extPausedMovement.enabled = true;
            if (extPausedSteps != null && extStepsWasEnabled)
                extPausedSteps.enabled = true;
            if (extPausedPickup != null && extPickWasEnabled)
                extPausedPickup.enabled = true;
            if (extPausedMonster != null && extMonsterWasEnabled)
                extPausedMonster.enabled = true;
            if (extAgentSaved && extPausedAgent != null && extPausedAgent.enabled && extPausedAgent.isOnNavMesh)
                extPausedAgent.isStopped = extAgentWasStopped;
            if (extPausedMenu != null && extPauseWasEnabled)
                extPausedMenu.enabled = true;

            externalPaused = false;
        }
    }

    // Pick one of the active preset key locations at random, ignoring missing entries.
    private bool PlaceKey()
    {
        if (key == null || keySpawnPoints == null)
            return false;

        if (useFourPuzzleProgression)
            return PlaceRoomKey();

        Transform spot = null;
        int count = 0;
        foreach (Transform candidate in keySpawnPoints)
        {
            if (candidate == null || !candidate.gameObject.activeInHierarchy)
                continue;

            count++;
            if (Random.Range(0, count) == 0)
                spot = candidate;
        }

        if (spot == null)
            return false;

        key.transform.SetPositionAndRotation(spot.position, spot.rotation);
        return true;
    }

    // Every tagged room gets an equal chance, even if some rooms have several hiding spots.
    private bool PlaceRoomKey()
    {
        string excludedRoom = wordlePuzzle != null ? wordlePuzzle.SpawnedRoomId : null;
        if (string.IsNullOrEmpty(excludedRoom))
        {
            Debug.LogError("Wordle spawn points need RoomSpawnPoint room IDs.", this);
            return false;
        }

        var rooms = new System.Collections.Generic.Dictionary<string,
            System.Collections.Generic.List<Transform>>();

        foreach (Transform candidate in keySpawnPoints)
        {
            if (candidate == null || !candidate.gameObject.activeInHierarchy)
                continue;

            RoomSpawnPoint room = candidate.GetComponent<RoomSpawnPoint>();
            if (room == null || string.IsNullOrEmpty(room.RoomId) ||
                room.RoomId == excludedRoom)
                continue;

            if (!rooms.TryGetValue(room.RoomId, out var spots))
            {
                spots = new System.Collections.Generic.List<Transform>();
                rooms.Add(room.RoomId, spots);
            }
            if (!spots.Contains(candidate))
                spots.Add(candidate);
        }

        if (rooms.Count == 0)
            return false;

        var availableRooms = new System.Collections.Generic.List<string>(rooms.Keys);
        string selectedRoom = availableRooms[Random.Range(0, availableRooms.Count)];
        var selectedSpots = rooms[selectedRoom];
        Transform spot = selectedSpots[Random.Range(0, selectedSpots.Count)];

        key.transform.SetPositionAndRotation(spot.position, spot.rotation);
        Debug.Log("Key spawned in " + selectedRoom + "; excluded Wordle room: " + excludedRoom, this);
        return true;
    }

    private void HandleOpeningPowerOutage()
    {
        StartAmbience();
    }

    // Play the hospital background sound on a loop
    private void StartAmbience()
    {
        if (hospitalAmbience != null || ambience == null)
            return;

        AudioSource source = gameObject.AddComponent<AudioSource>();
        hospitalAmbience = source;
        source.clip = ambience;
        source.loop = true;
        source.volume = ambienceVolume;
        source.spatialBlend = 0f;
        source.Play();
    }

    // Play scary sounds at random intervals from positions behind the player
    private IEnumerator ScarySoundLoop()
    {
        yield return new WaitForSeconds(Random.Range(8f, 14f));

        while (!IsOver)
        {
            if (Player != null)
            {
                AudioClip clip = scarySounds[Random.Range(0, scarySounds.Length)];

                Vector2 direction = Random.insideUnitCircle.normalized;

                Vector3 behind = -Player.forward * 0.7f + new Vector3(direction.x, 0f, direction.y) * 0.5f;

                Vector3 position = Player.position + behind.normalized * Random.Range(5f, 9f) + Vector3.up * 1.2f;

                if (clip != null)
                    AudioSource.PlayClipAtPoint(clip, position, 0.9f);
            }

            yield return new WaitForSeconds(
                Random.Range(scarySoundInterval.x, scarySoundInterval.y)
            );
        }
    }

    public void OnPlayerCaught(MonsterAI monster)
    {
        if (openingInProgress || IsOver)
            return;

        caught = true;
        StartCoroutine(CaughtSequence(monster));
    }

    // Stop player control, show a close up of the monster and restart the hospital
    private IEnumerator CaughtSequence(MonsterAI monster)
    {
        SetObjective("");

        if (promptText != null)
            promptText.text = "";

        ClearMessage();
        PrepareEndSequenceState();

        if (Player != null)
        {
            var movement = Player.GetComponent<ChildPlayerController>();

            if (movement != null)
            {
                movement.RememberViewForRetry();
                movement.enabled = false;
            }

            var steps = Player.GetComponent<ChildFootsteps>();

            if (steps != null)
                steps.enabled = false;
        }

        Camera cam = Player != null ? Player.GetComponentInChildren<Camera>() : Camera.main;

        if (cam != null && monster != null)
        {
            Transform cameraTransform = cam.transform;
            cameraTransform.SetParent(null, true);

            Vector3 face = monster.FacePoint.position;
            Vector3 away = cameraTransform.position - face;
            away.y = 0f;

            if (away.sqrMagnitude < 0.01f)
                away = monster.transform.forward;

            Vector3 target = face + away.normalized * 0.7f - Vector3.up * 0.05f;

            Vector3 start = cameraTransform.position;

            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.12f)
            {
                cameraTransform.position = Vector3.Lerp(start, target, t);
                cameraTransform.rotation = Quaternion.LookRotation(face - cameraTransform.position);

                yield return null;
            }

            for (float t = 0f; t < 1.1f; t += Time.deltaTime)
            {
                cameraTransform.position = target + Random.insideUnitSphere * 0.03f;

                cameraTransform.rotation = Quaternion.LookRotation(monster.FacePoint.position - cameraTransform.position);

                if (fadeImage != null)
                {
                    fadeImage.color = new Color(0.5f, 0f, 0f, Random.value < 0.5f ? 0.45f : 0f);
                }

                yield return null;
            }
        }
        else
        {
            yield return new WaitForSeconds(1.2f);
        }

        SetFade(1f);

        if (fadeImage != null && deathBackground != null)
        {
            fadeImage.sprite = deathBackground;
            fadeImage.color = Color.white;
        }

        if (messageText != null && caughtQuotes != null && caughtQuotes.Length > 0)
        {
            messageText.color = new Color(0.75f, 0.05f, 0.05f, 1f);
            messageText.fontSize = 64;
            messageText.alpha = 1f;

            messageText.text = caughtQuotes[Random.Range(0, caughtQuotes.Length)];
        }

        yield return new WaitForSeconds(quoteTime);

        // Mark this scene as a retry before reloading it
        retryScene = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // Show the escape message, fade the screen to black and load the ending scene
    private IEnumerator EscapeSequence()
    {
        PrepareEndSequenceState();
        ShowMessage("You escaped...", fadeOutTime + 2f);

        yield return new WaitForSeconds(0.8f);

        for (float t = 0f; t < fadeOutTime; t += Time.deltaTime)
        {
            SetFade(t / fadeOutTime);
            yield return null;
        }

        SetFade(1f);

        yield return new WaitForSeconds(1f);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (Application.CanStreamedLevelBeLoaded(escapeSceneName))
        {
            SceneManager.LoadScene(escapeSceneName);
        }
        else
        {
            Debug.LogWarning($"EscapeGameManager: scene '{escapeSceneName}' " + "isn't in the build settings.");
        }
    }

    private void PrepareEndSequenceState()
    {
        if (pauseMenu == null)
            pauseMenu = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);

        if (pauseMenu != null)
        {
            if (pauseMenu.pausePanel != null) pauseMenu.pausePanel.SetActive(false);
            if (pauseMenu.controlsPanel != null) pauseMenu.controlsPanel.SetActive(false);
            pauseMenu.enabled = false;
        }

        if (Player != null)
        {
            PickUpScript pickup = Player.GetComponentInChildren<PickUpScript>();
            if (pickup != null)
                pickup.enabled = false;
        }
    }

    // Build the objective text, interaction prompt, story message and screen fade
    private void BuildUI()
    {
        var canvasObject = new GameObject("EscapeUI", typeof(Canvas), typeof(CanvasScaler));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

        // Use 1920 by 1080 as the reference size so the UI scales with the screen
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        objectiveText = MakeText(canvas.transform, "Objective", new Vector2(0f, 1f), new Vector2(40f, -100f), 34, TextAlignmentOptions.TopLeft, new Vector2(900f, 80f));

        objectiveText.color = new Color(0.85f, 0.85f, 0.8f, 0.9f);

        viewHintText = MakeText(
            canvas.transform,
            "ViewHint",
            new Vector2(1f, 1f),
            new Vector2(-40f, -100f),
            34,
            TextAlignmentOptions.TopRight,
            new Vector2(600f, 80f)
        );

        viewHintText.color = objectiveText.color;
        viewHintText.text = "Press V to change the view";

        promptText = MakeText(canvas.transform, "Prompt", new Vector2(0.5f, 0f), new Vector2(0f, 160f), 36,TextAlignmentOptions.Center, new Vector2(1400f, 80f));

        messageText = MakeText(canvas.transform, "Message", new Vector2(0.5f, 0.5f), new Vector2(0f, -180f), 40, TextAlignmentOptions.Center, new Vector2(1600f, 140f));

        messageText.color = new Color(0.9f, 0.85f, 0.8f, 1f);

        var fadeObject = new GameObject("Fade", typeof(RectTransform), typeof(Image));

        fadeObject.transform.SetParent(canvas.transform, false);

        RectTransform rect = fadeObject.GetComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        fadeImage = fadeObject.GetComponent<Image>();
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = false;

        // Keep the game's messages readable over the fade
        fadeObject.transform.SetAsFirstSibling();
    }

    // Use the same setup for all three text elements
    private static TextMeshProUGUI MakeText(Transform parent, string objectName, Vector2 anchor, Vector2 position, float size, TextAlignmentOptions alignment,Vector2 box)
    {
        var textObject = new GameObject(objectName,typeof(RectTransform));

        textObject.transform.SetParent(parent, false);

        RectTransform rect = textObject.GetComponent<RectTransform>();

        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = box;

        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();

        text.fontSize = size;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.text = "";

        return text;
    }

    private void SetObjective(string text)
    {
        if (objectiveText != null)
        {
            objectiveText.text = string.IsNullOrEmpty(text)
                ? ""
                : "Objective: " + text;
        }

        if (viewHintText != null)
        {
            viewHintText.gameObject.SetActive(
                !string.IsNullOrEmpty(text)
            );
        }
    }

    // Replace the previous message so two message timers do not run at once
    private void ShowMessage(string text, float seconds)
    {
        if (messageText == null)
            return;

        if (messageRoutine != null)
            StopCoroutine(messageRoutine);

        messageRoutine = StartCoroutine(
            MessageRoutine(text, seconds)
        );
    }

    private void ClearMessage()
    {
        if (messageRoutine != null)
        {
            StopCoroutine(messageRoutine);
            messageRoutine = null;
        }

        if (messageText != null)
            messageText.text = "";
    }

    // Keep the message visible for the requested time and then fade it out
    private IEnumerator MessageRoutine(string text, float seconds)
    {
        messageText.text = text;
        messageText.alpha = 1f;

        yield return new WaitForSeconds(seconds);

        for (float t = 0f; t < 1f; t += Time.deltaTime)
        {
            messageText.alpha = 1f - t;
            yield return null;
        }

        messageText.text = "";
        messageRoutine = null;
    }

    // Alpha controls how much of the view is covered by the black image
    private void SetFade(float alpha)
    {
        if (fadeImage != null)
        {
            fadeImage.color = new Color(0f, 0f, 0f, alpha);
        }
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip != null && sfx != null)
            sfx.PlayOneShot(clip, volume);
    }

    // Restore gameplay if the manager is disabled during the opening
    private void OnDisable()
    {
        RestoreOpeningGameplay();
    }

    private void OnDestroy()
    {
        if (bedWakeUpIntro != null)
            bedWakeUpIntro.OnPowerOutage -= HandleOpeningPowerOutage;

        if (Instance == this)
            Instance = null;
    }
}