using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class EscapeGameManager : MonoBehaviour
{
    public static EscapeGameManager Instance { get; private set; }

    [Header("Story Opening")]
    [SerializeField] private BedWakeUpIntro bedWakeUpIntro;
    [SerializeField] private HospitalConversation hospitalConversation;
    [SerializeField] private GameObject motherObject;
    [SerializeField] private GameObject nurseObject;
    [SerializeField] private PauseMenu pauseMenu;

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

    public bool HasKey { get; private set; }
    public Transform Player { get; private set; }
    public bool IsOver => escaping || caught;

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
    private static int retryScene = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRetry() => retryScene = -1;

    private bool escaping;
    private bool caught;
    private bool openingInProgress = true;
    private PuzzleSystem puzzle;
    private bool waitingForPuzzle;

    // Remember the gameplay settings during the opening.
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
        puzzle = FindFirstObjectByType<PuzzleSystem>();
        waitingForPuzzle = puzzle != null && puzzle.isActiveAndEnabled;
        if (waitingForPuzzle && key != null)
            key.gameObject.SetActive(false);
        else
            PlaceKey();

        // The escape objective appears after the story opening.
        SetObjective("");

        bool retry = retryScene >= 0 && retryScene == gameObject.scene.buildIndex;
        retryScene = -1;
        StartCoroutine(Intro(retry));
    }

    private void LateUpdate()
    {
        if (hospitalAmbience != null)
        {
            float target = puzzle != null && puzzle.IsOpen ? puzzleAmbienceFactor : 1f;
            hospitalAmbience.volume = Mathf.MoveTowards(hospitalAmbience.volume,
                ambienceVolume * target, ambienceVolume * 4f * Time.unscaledDeltaTime);
        }

        // Also works when a prefab is placed without a scene event reference.
        if (waitingForPuzzle && puzzle != null && puzzle.IsSolved)
            RevealKey();

        if (messageText != null)
            messageText.enabled = Time.timeScale > 0f;

        // Clear interaction prompts when nothing refreshes them.
        if (promptText != null && promptFrame < Time.frameCount)
            promptText.text = "";
    }

    public void ShowPrompt(string text)
    {
        if (openingInProgress || IsOver || promptText == null)
            return;

        promptText.text = text;
        promptFrame = Time.frameCount;
    }

    public void OnKeyPickedUp()
    {
        HasKey = true;

        PlaySound(keyPickupSound, 0.9f);
        ShowMessage("You found the key!", 3f);
        SetObjective("Escape through the front door");
    }

    public void OnDoorLocked()
    {
        PlaySound(doorLockedSound, 0.7f);

        ShowMessage(
            waitingForPuzzle ? "It's locked. Find the glowing Post-it first." : "It's locked. There must be a key somewhere...",
            3f
        );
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

    private IEnumerator Intro(bool retry)
    {
        // Keep the scene hidden until its scripts finish starting.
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
                // Wait one frame for BedWakeUpIntro.Start() to begin, then wait until it finishes.
                yield return null;
                while (bedWakeUpIntro.IsPlaying)
                    yield return null;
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

        SetObjective(waitingForPuzzle ? "Find the glowing Post-it" : "Find the key to the front door");

        // Start the horror audio when the nightmare begins.
        StartAmbience();

        if (scarySounds != null && scarySounds.Length > 0)
            StartCoroutine(ScarySoundLoop());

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

        ShowMessage(
            waitingForPuzzle ? "F toggles your flashlight. Find the glowing Post-it and press E." : "F toggles your flashlight. Find the key and get out.",
            4f
        );

        yield return new WaitForSeconds(6f);

        if (!IsOver)
        {
            ShowMessage(
                "Something walks these halls. " +
                "If its eyes turn red... don't move.",
                5f
            );
        }
    }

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

        // Stop an existing navigation path as well as the AI script.
        if (openingAgent != null &&
            openingAgent.enabled &&
            openingAgent.isOnNavMesh)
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

    private void SetUpPlayer()
    {
        Camera cam = Player != null
            ? Player.GetComponentInChildren<Camera>()
            : Camera.main;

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

    private void PlaceKey()
    {
        if (key == null ||
            keySpawnPoints == null ||
            keySpawnPoints.Length == 0)
        {
            return;
        }

        Transform spot =
            keySpawnPoints[Random.Range(0, keySpawnPoints.Length)];

        if (spot != null)
        {
            key.transform.SetPositionAndRotation(
                spot.position,
                spot.rotation
            );
        }
    }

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

    private IEnumerator ScarySoundLoop()
    {
        yield return new WaitForSeconds(Random.Range(8f, 14f));

        while (!IsOver)
        {
            if (Player != null)
            {
                AudioClip clip =
                    scarySounds[Random.Range(0, scarySounds.Length)];

                Vector2 direction = Random.insideUnitCircle.normalized;

                Vector3 behind =
                    -Player.forward * 0.7f +
                    new Vector3(direction.x, 0f, direction.y) * 0.5f;

                Vector3 position =
                    Player.position +
                    behind.normalized * Random.Range(5f, 9f) +
                    Vector3.up * 1.2f;

                if (clip != null)
                    AudioSource.PlayClipAtPoint(clip, position, 0.9f);
            }

            yield return new WaitForSeconds(
                Random.Range(
                    scarySoundInterval.x,
                    scarySoundInterval.y
                )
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

        Camera cam = Player != null
            ? Player.GetComponentInChildren<Camera>()
            : Camera.main;

        if (cam != null && monster != null)
        {
            Transform cameraTransform = cam.transform;
            cameraTransform.SetParent(null, true);

            Vector3 face = monster.FacePoint.position;
            Vector3 away = cameraTransform.position - face;
            away.y = 0f;

            if (away.sqrMagnitude < 0.01f)
                away = monster.transform.forward;

            Vector3 target =
                face + away.normalized * 0.7f - Vector3.up * 0.05f;

            Vector3 start = cameraTransform.position;

            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.12f)
            {
                cameraTransform.position = Vector3.Lerp(start, target, t);
                cameraTransform.rotation =
                    Quaternion.LookRotation(face - cameraTransform.position);

                yield return null;
            }

            for (float t = 0f; t < 1.1f; t += Time.deltaTime)
            {
                cameraTransform.position =
                    target + Random.insideUnitSphere * 0.03f;

                cameraTransform.rotation = Quaternion.LookRotation(
                    monster.FacePoint.position - cameraTransform.position
                );

                if (fadeImage != null)
                {
                    fadeImage.color = new Color(
                        0.5f, 0f, 0f,
                        Random.value < 0.5f ? 0.45f : 0f
                    );
                }

                yield return null;
            }
        }
        else
        {
            yield return new WaitForSeconds(1.2f);
        }

        SetFade(1f);

        if (messageText != null &&
            caughtQuotes != null &&
            caughtQuotes.Length > 0)
        {
            messageText.color = new Color(0.75f, 0.05f, 0.05f, 1f);
            messageText.fontSize = 64;
            messageText.alpha = 1f;

            messageText.text =
                caughtQuotes[Random.Range(0, caughtQuotes.Length)];
        }

        yield return new WaitForSeconds(quoteTime);

        retryScene = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(
            SceneManager.GetActiveScene().buildIndex
        );
    }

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
            Debug.LogWarning(
                $"EscapeGameManager: scene '{escapeSceneName}' " +
                "isn't in the build settings."
            );
        }
    }

    private void BuildUI()
    {
        var canvasObject = new GameObject(
            "EscapeUI",
            typeof(Canvas),
            typeof(CanvasScaler)
        );

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler =
            canvasObject.GetComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        objectiveText = MakeText(
            canvas.transform,
            "Objective",
            new Vector2(0f, 1f),
            new Vector2(40f, -100f),
            34,
            TextAlignmentOptions.TopLeft,
            new Vector2(900f, 80f)
        );

        objectiveText.color =
            new Color(0.85f, 0.85f, 0.8f, 0.9f);

        promptText = MakeText(
            canvas.transform,
            "Prompt",
            new Vector2(0.5f, 0f),
            new Vector2(0f, 160f),
            36,
            TextAlignmentOptions.Center,
            new Vector2(1400f, 80f)
        );

        messageText = MakeText(
            canvas.transform,
            "Message",
            new Vector2(0.5f, 0.5f),
            new Vector2(0f, -180f),
            40,
            TextAlignmentOptions.Center,
            new Vector2(1600f, 140f)
        );

        messageText.color =
            new Color(0.9f, 0.85f, 0.8f, 1f);

        var fadeObject = new GameObject(
            "Fade",
            typeof(RectTransform),
            typeof(Image)
        );

        fadeObject.transform.SetParent(canvas.transform, false);

        RectTransform rect =
            fadeObject.GetComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        fadeImage = fadeObject.GetComponent<Image>();
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = false;

        // Keep the game's messages readable over the fade.
        fadeObject.transform.SetAsFirstSibling();
    }

    private static TextMeshProUGUI MakeText(
        Transform parent,
        string objectName,
        Vector2 anchor,
        Vector2 position,
        float size,
        TextAlignmentOptions alignment,
        Vector2 box)
    {
        var textObject = new GameObject(
            objectName,
            typeof(RectTransform)
        );

        textObject.transform.SetParent(parent, false);

        RectTransform rect =
            textObject.GetComponent<RectTransform>();

        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = box;

        TextMeshProUGUI text =
            textObject.AddComponent<TextMeshProUGUI>();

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
    }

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

    private void SetFade(float alpha)
    {
        if (fadeImage != null)
        {
            fadeImage.color =
                new Color(0f, 0f, 0f, alpha);
        }
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip != null && sfx != null)
            sfx.PlayOneShot(clip, volume);
    }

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


