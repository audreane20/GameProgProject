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
    [SerializeField] private HospitalConversation hospitalConversation;
    [SerializeField] private GameObject motherObject;
    [SerializeField] private GameObject nurseObject;
    [SerializeField] private PauseMenu pauseMenu;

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

    // Keep the puzzle closed during the opening and after a win or loss
    public bool CanInteractWithPuzzle => !openingInProgress && !IsOver;

    private TextMeshProUGUI objectiveText;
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
    private PuzzleSystem puzzle;
    private bool waitingForPuzzle;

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
        Player = playerObject != null ? playerObject.transform : null;

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;

        BuildUI();
        SetUpPlayer();
        puzzle = FindFirstObjectByType<PuzzleSystem>();
        waitingForPuzzle = puzzle != null && puzzle.isActiveAndEnabled;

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
            float target = puzzle != null && puzzle.IsOpen ? puzzleAmbienceFactor : 1f;
            hospitalAmbience.volume = Mathf.MoveTowards(hospitalAmbience.volume, ambienceVolume * target, ambienceVolume * 4f * Time.unscaledDeltaTime);
        }

        // Also works when a prefab is placed without a scene event reference
        if (waitingForPuzzle && puzzle != null && puzzle.IsSolved)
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

        ShowMessage(waitingForPuzzle ? "It's locked. Find the glowing Post-it first." : "It's locked. There must be a key somewhere...", 3f);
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

        if (!retry)
        {
            // Show the mother and nurse during the conversation
            SetFade(0f);

            // Wait for the player to finish the dialogue before moving on
            if (hospitalConversation != null)
            {
                yield return hospitalConversation.PlayOpening();
            }
            else
            {
                Debug.LogWarning("Assign HospitalConversationManager to the " + "Hospital Conversation field on EscapeGameManager.");
            }

            ShowMessage("Child: I'm tired... I think I'll close my eyes.", 3f);

            yield return new WaitForSeconds(3.5f);

            // The child closes his eyes
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                SetFade(t / 2f);
                yield return null;
            }

            SetFade(1f);
            ClearMessage();
        }

        // The family is absent from the nightmare
        if (motherObject != null)
            motherObject.SetActive(false);

        if (nurseObject != null)
            nurseObject.SetActive(false);

        if (!retry)
        {
            yield return new WaitForSeconds(2f);

            // The nightmare hospital becomes visible
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                SetFade(1f - t / 3f);
                yield return null;
            }
        }

        SetFade(0f);
        RestoreOpeningGameplay();
        openingInProgress = false;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        SetObjective(waitingForPuzzle ? "Find the glowing Post-it" : "Find the key to the front door");

        // Start the horror audio when the nightmare begins
        StartAmbience();

        if (scarySounds != null && scarySounds.Length > 0)
            StartCoroutine(ScarySoundLoop());

        // Skip the opening tips when the player is retrying the same scene
        if (retry) yield break;

        ShowMessage("Where did everyone go? Something is wrong...", 4f);

        yield return new WaitForSeconds(5f);

        if (IsOver)
            yield break;

        ShowMessage(waitingForPuzzle ? "F toggles your flashlight. Find the glowing Post-it and press E." : "F toggles your flashlight. Find the key and get out.", 4f);

        yield return new WaitForSeconds(6f);

        if (!IsOver)
        {
            ShowMessage("Something walks these halls. " + "If its eyes turn red... don't move.", 5f);
        }
    }

    // Save which controls and monster systems are active before turning them off for the opening
    private void SaveAndSuspendOpeningGameplay()
    {
        openingMovement = Player != null ? Player.GetComponent<ChildPlayerController>() : null;

        movementWasEnabled = openingMovement != null && openingMovement.enabled;

        openingMonster = FindFirstObjectByType<MonsterAI>();

        monsterWasEnabled = openingMonster != null && openingMonster.enabled;

        openingAgent = openingMonster != null ? openingMonster.GetComponent<NavMeshAgent>() : null;

        // Stop an existing navigation path as well as the AI script
        if (openingAgent != null && openingAgent.enabled && openingAgent.isOnNavMesh)
        {
            agentWasStopped = openingAgent.isStopped;
            agentStateSaved = true;
            openingAgent.isStopped = true;
        }

        if (pauseMenu == null)
            pauseMenu = FindFirstObjectByType<PauseMenu>();

        pauseWasEnabled = pauseMenu != null && pauseMenu.enabled;
        openingStateSaved = true;

        // Disable pause before the conversation changes timeScale
        if (pauseMenu != null)
            pauseMenu.enabled = false;

        if (openingMovement != null)
            openingMovement.enabled = false;

        if (openingMonster != null)
            openingMonster.enabled = false;
    }

    // Put the controls and monster systems back the way they were before the opening
    private void RestoreOpeningGameplay()
    {
        if (!openingStateSaved)
            return;

        if (openingMovement != null)
            openingMovement.enabled = movementWasEnabled;

        if (openingMonster != null)
            openingMonster.enabled = monsterWasEnabled;

        if (agentStateSaved &&
            openingAgent != null &&
            openingAgent.enabled &&
            openingAgent.isOnNavMesh)
        {
            openingAgent.isStopped = agentWasStopped;
        }

        if (pauseMenu != null)
            pauseMenu.enabled = pauseWasEnabled;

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

    // Show the key and update the objective once the puzzle is solved
    public void RevealKey()
    {
        if (!waitingForPuzzle || puzzle == null || !puzzle.IsSolved || HasKey || IsOver)
            return;

        waitingForPuzzle = false;
        if (key == null)
        {
            Debug.LogError("Assign the hospital key on EscapeGameManager.", this);
            return;
        }

        PlaceKey();
        key.gameObject.SetActive(true);
        SetObjective("Find the key to the front door");
        ShowMessage("A key has appeared somewhere in the hospital!", 4f);
    }

    // Pick one of the preset key locations at random
    private void PlaceKey()
    {
        if (key == null ||
            keySpawnPoints == null ||
            keySpawnPoints.Length == 0)
        {
            return;
        }

        Transform spot = keySpawnPoints[Random.Range(0, keySpawnPoints.Length)];

        if (spot != null)
        {
            key.transform.SetPositionAndRotation(spot.position, spot.rotation);
        }
    }

    // Play the hospital background sound on a loop
    private void StartAmbience()
    {
        if (ambience == null)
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

        if (Player != null)
        {
            var movement = Player.GetComponent<ChildPlayerController>();

            if (movement != null)
                movement.enabled = false;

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
            objectiveText.text = string.IsNullOrEmpty(text) ? "" : "Objective: " + text;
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
        if (Instance == this)
            Instance = null;
    }
}