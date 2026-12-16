using System.Collections; // For IEnumerator and coroutines
using TMPro; // For the text inside the dialogue box
using UnityEngine;
using UnityEngine.UI; // For the panel image and canvas scaler

// Plays the hospital conversation before the child enters the nightmare
public class HospitalConversation : MonoBehaviour
{
    // Other scripts can read this to check if the conversation is open
    public static bool IsTalking { get; private set; }

    [Header("Conversation Camera")]
    [SerializeField] private Camera conversationCamera;

    // These empty objects mark where the camera goes for each speaker
    [SerializeField] private Transform motherView;
    [SerializeField] private Transform childView;
    [SerializeField] private Transform nurseView;

    // Keep the camera position and rotation from before the first shot
    private Vector3 previousCameraPosition;
    private Quaternion previousCameraRotation;
    private bool cameraPositionSaved;

    [Header("Monster scripts to pause while reading")]

    // Assign the monster components to pause in the Inspector
    [SerializeField] private Behaviour[] monsterScripts;

    private GameObject panel;
    private TMP_Text dialogueText;

    // Track the current conversation and which line is on screen
    private string[] currentLines;
    private int lineIndex;
    private float previousTimeScale;
    private bool[] previousMonsterStates;

    private void Awake()
    {
        IsTalking = false;
        CreateInterface();
    }

    private void Update()
    {
        if (!IsTalking)
            return;

        // The player can use Enter or the number pad Enter key
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            lineIndex++;

            // Close the dialogue after the player advances past the last line
            if (lineIndex >= currentLines.Length)
                EndConversation();
            else
                ShowCurrentLine();
        }
    }

    // EscapeGameManager calls this when the hospital scene starts
    public IEnumerator PlayOpening()
    {
        BeginConversation(new[]
        {
            "Nurse: How are you feeling today?",

            "Child: Tired. Why do I have to stay here?",

            "Mother: You're sick, sweetheart. The doctors are treating your cancer.",

            "Nurse: The treatment can make you feel tired. It's okay to rest.",

            "Child: I keep having dreams about this hospital. Everything is dark, and something follows me.",

            "Mother: That sounds frightening. But I'm here with you now.",

            "Child: Will you stay while I sleep?",

            "Mother: Of course. Close your eyes, sweetheart.",

            "Child: These hallways... I've seen them in my dreams."
        });

        // Wait one frame at a time until the player finishes the dialogue
        while (IsTalking)
            yield return null;
    }

    private void BeginConversation(string[] lines)
    {
        if (IsTalking || lines == null || lines.Length == 0)
            return;

        currentLines = lines;
        lineIndex = 0;

        // Remember the game speed so it can be restored at the end
        previousTimeScale = Time.timeScale;

        previousMonsterStates = new bool[monsterScripts.Length];

        for (int i = 0; i < monsterScripts.Length; i++)
        {
            if (monsterScripts[i] == null)
                continue;

            // Save each component's enabled state before turning it off
            previousMonsterStates[i] = monsterScripts[i].enabled;
            monsterScripts[i].enabled = false;
        }

        IsTalking = true;
        Time.timeScale = 0f;

        // Save the camera before moving it to the first speaker
        SaveConversationCamera();
        panel.SetActive(true);
        ShowCurrentLine();
    }

    private void EndConversation()
    {
        if (!IsTalking)
            return;

        // Put the camera back before the rest of the opening plays
        RestoreConversationCamera();

        IsTalking = false;
        panel.SetActive(false);
        Time.timeScale = previousTimeScale;

        // Restore each monster component to the state it had before the dialogue
        for (int i = 0; i < monsterScripts.Length; i++)
        {
            if (monsterScripts[i] != null)
                monsterScripts[i].enabled = previousMonsterStates[i];
        }
    }

    // Clean up if the object is disabled during the conversation
    private void OnDisable()
    {
        EndConversation();
        RestoreConversationCamera();
    }

    // Build the dialogue box and the Enter hint when the scene starts
    private void CreateInterface()
    {
        GameObject canvasObject = new GameObject("ConversationCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);

        // Draw the dialogue on top of the camera view
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        // Use the same 1920 by 1080 reference size as the game UI
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        panel = new GameObject("DialoguePanel", typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);

        // Keep the dialogue panel near the bottom of the screen
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.1f, 0.05f);
        rect.anchorMax = new Vector2(0.9f, 0.32f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        // The dark background makes the white text easier to read
        Image background = panel.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.9f);
        background.raycastTarget = false;

        dialogueText = MakeText(panel.transform, "Dialogue", 36, new Vector2(0.04f, 0.3f), new Vector2(0.96f, 0.94f));

        TMP_Text hint = MakeText(panel.transform, "ContinueHint", 26, new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.25f));
        hint.text = "Press Enter to continue";
        panel.SetActive(false);
    }

    // Set up the dialogue text and the Enter hint the same way
    private TMP_Text MakeText(Transform parent, string objectName, float size, Vector2 minimum, Vector2 maximum){
        GameObject textObject = new GameObject(objectName, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = minimum;
        rect.anchorMax = maximum;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TMP_Text text = textObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = "";

        return text;
    }

    private void ShowCurrentLine()
    {
        string line = currentLines[lineIndex];
        dialogueText.text = line;

        if (conversationCamera == null)
            return;

        Transform viewpoint = null;

        // Use the name at the start of the line to pick the speaker shot
        if (line.StartsWith("Mother:"))
        {
            viewpoint = motherView;
        }
        else if (line.StartsWith("Child:"))
        {
            viewpoint = childView;
        }
        else if (line.StartsWith("Nurse:"))
        {
            viewpoint = nurseView;
        }

        if (viewpoint != null)
        {
            conversationCamera.transform.SetPositionAndRotation(viewpoint.position,viewpoint.rotation);
        }
    }

    private void SaveConversationCamera()
    {
        // Use the main camera if none was assigned in the Inspector
        if (conversationCamera == null)
            conversationCamera = Camera.main;

        if (conversationCamera == null)
            return;

        previousCameraPosition = conversationCamera.transform.position;
        previousCameraRotation = conversationCamera.transform.rotation;
        cameraPositionSaved = true;
    }

    private void RestoreConversationCamera()
    {
        if (!cameraPositionSaved || conversationCamera == null)
            return;

        conversationCamera.transform.SetPositionAndRotation(previousCameraPosition, previousCameraRotation);

        // Clear the flag once the camera is back in its original position
        cameraPositionSaved = false;
    }
}