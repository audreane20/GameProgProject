using UnityEngine;
using TMPro;

public class ElevatorCodeLock : MonoBehaviour
{
    [SerializeField] private PuzzleSystem hangmanPuzzle;
    [SerializeField] private TMP_Text solvedPopupText;

    private string accessCode;
    private string enteredCode = "";
    private string feedback = "";

    private bool keypadOpen;
    private float previousTimeScale;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    public bool IsUnlocked { get; private set; }
    public bool IsKeypadOpen => keypadOpen;
    private bool codeRevealed;

    public void ConfigureHangmanPuzzle(PuzzleSystem puzzle)
    {
        if (puzzle != null)
            hangmanPuzzle = puzzle;
    }

    private void Awake()
    {
        accessCode = Random.Range(1000, 10000).ToString();
    }

    public void RevealCode()
    {
        if (hangmanPuzzle == null || !hangmanPuzzle.IsSolved || codeRevealed)
            return;

        // Keep the same code and message for reviews during this run.
        codeRevealed = true;
        string message =
            "<size=150%><b>Puzzle solved!</b></size>\n\n" +
            "Elevator access code\n" +
            "<size=170%><b>" + accessCode + "</b></size>\n\n" +
            "Use this code to unlock the elevator and reach your next puzzle.";

        hangmanPuzzle.SetSolvedMessage(message, false);

        if (solvedPopupText != null)
            solvedPopupText.text = message;

        EscapeGameManager.Instance?.SetObjectiveText(
            "Find the elevator and enter the access code"
        );
    }

    public void HandleLockedPanel()
    {
        EscapeGameManager gm = EscapeGameManager.Instance;

        if (gm == null || !gm.CanInteractWithPuzzle || Time.timeScale == 0f ||
            keypadOpen || IsUnlocked)
            return;

        if (hangmanPuzzle == null || !hangmanPuzzle.IsSolved)
        {
            gm.ShowPrompt("Elevator locked. Find the access code.");
            return;
        }

        gm.ShowPrompt("Press E to enter the elevator code");

        if (Input.GetKeyDown(KeyCode.E))
            OpenKeypad();
    }

    private void OpenKeypad()
    {
        keypadOpen = true;
        enteredCode = "";
        feedback = "";

        previousTimeScale = Time.timeScale;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        EscapeGameManager.Instance?.SetExternalGameplayPaused(true);

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Update()
    {
        if (!keypadOpen)
            return;

        for (int i = 0; i <= 9; i++)
        {
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + i)) ||
                Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad0 + i)))
            {
                AddDigit(i.ToString());
            }
        }

        if (Input.GetKeyDown(KeyCode.Backspace))
            RemoveDigit();

        if (Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter))
            SubmitCode();

        if (Input.GetKeyDown(KeyCode.Escape))
            CloseKeypad();
    }

    private void AddDigit(string digit)
    {
        if (enteredCode.Length < 4)
            enteredCode += digit;
    }

    private void RemoveDigit()
    {
        if (enteredCode.Length > 0)
            enteredCode = enteredCode.Substring(
                0, enteredCode.Length - 1
            );
    }

    private void SubmitCode()
    {
        if (enteredCode.Length != 4)
        {
            feedback = "Enter four digits";
            return;
        }

        if (enteredCode != accessCode)
        {
            feedback = "Incorrect code";
            enteredCode = "";
            return;
        }

        IsUnlocked = true;
        CloseKeypad();

        EscapeGameManager.Instance?.DisplayHint(
            "Access granted. The elevator is unlocked!", 4f
        );

        EscapeGameManager.Instance?.SetObjectiveText(
            "Take the elevator to the basement and find the Wordle Post-it"
        );
    }

    private void CloseKeypad()
    {
        if (!keypadOpen)
            return;

        keypadOpen = false;

        Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;

        EscapeGameManager.Instance?.SetExternalGameplayPaused(false);
    }

    private void OnDisable()
    {
        CloseKeypad();
    }

    private void OnGUI()
    {
        if (!keypadOpen)
            return;

        float width = 340f;
        float height = 420f;

        float x = (Screen.width - width) / 2f;
        float y = (Screen.height - height) / 2f;

        GUILayout.BeginArea(
            new Rect(x, y, width, height),
            GUI.skin.box
        );

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.alignment = TextAnchor.MiddleCenter;
        titleStyle.fontSize = 24;

        GUILayout.Label("ELEVATOR ACCESS", titleStyle);
        GUILayout.Space(10);

        GUILayout.Label(enteredCode.PadRight(4, '_'), titleStyle);
        GUILayout.Space(15);

        for (int row = 0; row < 3; row++)
        {
            GUILayout.BeginHorizontal();

            for (int col = 1; col <= 3; col++)
            {
                int number = row * 3 + col;

                if (GUILayout.Button(
                    number.ToString(), GUILayout.Height(55)))
                {
                    AddDigit(number.ToString());
                }
            }

            GUILayout.EndHorizontal();
        }

        GUILayout.BeginHorizontal();

        if (GUILayout.Button("Clear", GUILayout.Height(55)))
            enteredCode = "";

        if (GUILayout.Button("0", GUILayout.Height(55)))
            AddDigit("0");

        if (GUILayout.Button("Enter", GUILayout.Height(55)))
            SubmitCode();

        GUILayout.EndHorizontal();

        GUILayout.Label(feedback, titleStyle);

        if (GUILayout.Button("Cancel"))
            CloseKeypad();

        GUILayout.EndArea();
    }
}