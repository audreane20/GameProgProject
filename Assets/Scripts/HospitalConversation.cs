using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HospitalConversation : MonoBehaviour
{
    public static bool IsTalking { get; private set; }

    [Header("Scene references")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform mother;
    [SerializeField] private Transform nurse;
    [Header("Conversation Camera")]
    [SerializeField] private Camera conversationCamera;
    [SerializeField] private Transform motherView;
    [SerializeField] private Transform childView;
    [SerializeField] private Transform nurseView;

    private Vector3 previousCameraPosition;
    private Quaternion previousCameraRotation;
    private bool cameraPositionSaved;

    [Header("Interaction")]
    [SerializeField] private float talkDistance = 2.5f;

    [Header("Monster scripts to pause while reading")]
    [SerializeField] private Behaviour[] monsterScripts;

    private GameObject panel;
    private TMP_Text dialogueText;
    private TMP_Text promptText;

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
        if (IsTalking)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                lineIndex++;

                if (lineIndex >= currentLines.Length)
                    EndConversation();
               else
                    ShowCurrentLine();
            }

            return;
        }

        promptText.text = "";

        // Do not start a conversation from the pause menu.
        if (Time.timeScale == 0f || player == null)
            return;

        bool nearMother = IsNearby(mother);
        bool nearNurse = IsNearby(nurse);

        if (!nearMother && !nearNurse)
            return;

        promptText.text = "Press E to talk";

        if (Input.GetKeyDown(KeyCode.E))
        {
            BeginConversation(new[]
            {
                "Mother: I'm here, sweetheart. How are you feeling?",
                "Child: Why does everything feel so strange?",
                "Nurse: You've been through a lot. Tell us if you're worried.",
                "Mother: Can someone stay nearby while he rests?",
                "Nurse: We'll keep checking on him.",
                "Child: I keep dreaming about these hallways...",
                "Mother: You can always talk to me."
            });
        }
    }

    private bool IsNearby(Transform character)
    {
        return player != null &&
            character != null &&
            character.gameObject.activeInHierarchy &&
            Vector3.Distance(player.position, character.position)
            <= talkDistance;
    }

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

        while (IsTalking)
            yield return null;
    }

    private void BeginConversation(string[] lines)
    {
        if (IsTalking || lines == null || lines.Length == 0)
            return;

        currentLines = lines;
        lineIndex = 0;
        previousTimeScale = Time.timeScale;

        previousMonsterStates = new bool[monsterScripts.Length];

        for (int i = 0; i < monsterScripts.Length; i++)
        {
            if (monsterScripts[i] == null)
                continue;

            previousMonsterStates[i] = monsterScripts[i].enabled;
            monsterScripts[i].enabled = false;
        }

        IsTalking = true;
        Time.timeScale = 0f;

    SaveConversationCamera();

    promptText.text = "";
    panel.SetActive(true);

    ShowCurrentLine();
    }

    private void EndConversation()
    {
        if (!IsTalking)
            return;

       RestoreConversationCamera();

        IsTalking = false;
        panel.SetActive(false);
        Time.timeScale = previousTimeScale;

        for (int i = 0; i < monsterScripts.Length; i++)
        {
            if (monsterScripts[i] != null)
                monsterScripts[i].enabled = previousMonsterStates[i];
        }
    }

    private void OnDisable()
    {
        EndConversation();
        RestoreConversationCamera();
    }

    private void CreateInterface()
    {
        GameObject canvasObject = new GameObject(
            "ConversationCanvas",
            typeof(Canvas),
            typeof(CanvasScaler)
        );

        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        panel = new GameObject("DialoguePanel", typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.1f, 0.05f);
        rect.anchorMax = new Vector2(0.9f, 0.32f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image background = panel.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.9f);
        background.raycastTarget = false;

        dialogueText = MakeText(
            panel.transform, "Dialogue", 36,
            new Vector2(0.04f, 0.3f), new Vector2(0.96f, 0.94f)
        );

        TMP_Text hint = MakeText(
            panel.transform, "ContinueHint", 26,
            new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.25f)
        );
        hint.text = "Press Enter to continue";

        promptText = MakeText(
            canvasObject.transform, "TalkPrompt", 32,
            new Vector2(0.25f, 0.36f), new Vector2(0.75f, 0.43f)
        );
        promptText.alignment = TextAlignmentOptions.Center;

        panel.SetActive(false);
    }

    private TMP_Text MakeText(
        Transform parent, string objectName, float size,
        Vector2 minimum, Vector2 maximum)
    {
        GameObject textObject = new GameObject(
            objectName, typeof(RectTransform)
        );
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
            conversationCamera.transform.SetPositionAndRotation(
                viewpoint.position,
                viewpoint.rotation
            );
        }
    }

    private void SaveConversationCamera()
    {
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

        conversationCamera.transform.SetPositionAndRotation(
            previousCameraPosition,
            previousCameraRotation
        );

        cameraPositionSaved = false;
    }
}
