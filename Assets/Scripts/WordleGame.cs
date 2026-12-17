using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public partial class WordleGame : MonoBehaviour
{
    private const int Rows = 6;
    private const int Columns = 5;

    [Header("Wordle UI")]
    [SerializeField] private Image wordTile;
    [SerializeField] private Button letterButton;
    [SerializeField] private TextAsset wordList;
    [SerializeField] private GameObject solvedPopUp;
    [SerializeField] private GameObject wordDoesNotExistText;

    [Header("Hospital events")]
    [SerializeField] private UnityEvent onSolved = new UnityEvent();
    [SerializeField] private UnityEvent onHudClosed = new UnityEvent();

    private readonly string[] answers =
    {
        "PULSE", "NURSE", "GAUZE", "GLOVE", "MEDIC",
        "BLOOD", "HEART", "BRAIN", "SPINE", "WRIST",
        "CHEST", "FEVER", "COUGH", "SWELL", "GRAFT"
    };

    private enum Clue { Unused, Gray, Yellow, Green }
    private enum RoundState { Playing, Won, Lost, Closed }

    private readonly Image[,] tiles = new Image[Rows, Columns];
    private readonly TMP_Text[,] letters = new TMP_Text[Rows, Columns];
    private readonly HashSet<string> validGuesses = new HashSet<string>();

    private Color emptyTileColor = Color.white;
    private int answerIndex = -1;
    private int currentRow;
    private string guess = "";
    private bool ready;
    private bool invalidRow;
    private RoundState state;
    private float transitionTime;
    private int solvedFrame;

    private bool CanType => ready && state == RoundState.Playing;

    // Mini-game sound effects.
    private MiniGameAudioManager audioManager;

    private void Awake()
    {
        // Automatically find the audio manager inside the prefab.
        audioManager = GetComponentInChildren<MiniGameAudioManager>(true);

        // Hide the error message when the game starts.
        if (wordDoesNotExistText != null)
            wordDoesNotExistText.SetActive(false);
    }

    private void Start()
    {
        if (wordTile == null || letterButton == null ||
            wordList == null || solvedPopUp == null)
        {
            Debug.LogError(
                "Assign Word Tile, Letter Button, Word List, and Solved Pop Up on WordlePanel.",
                this);

            return;
        }

        if (wordTile.GetComponentInChildren<TMP_Text>() == null ||
            letterButton.GetComponentInChildren<TMP_Text>() == null ||
            letterButton.targetGraphic == null)
        {
            Debug.LogError(
                "WordTile and LetterButton each need a text child. " +
                "LetterButton also needs its Target Graphic assigned.", this);

            return;
        }

        LoadDictionary();
        BuildBoard();
        BuildKeyboard();
        StartRound();

        ready = true;
    }

    private void LoadDictionary()
    {
        foreach (string line in wordList.text.Split('\n'))
        {
            string word = line.Trim().ToUpperInvariant();

            if (word.Length == Columns)
                validGuesses.Add(word);
        }

        // Every possible answer must also be accepted as a guess.
        validGuesses.UnionWith(answers);
    }

    private void BuildBoard()
    {
        Transform grid = wordTile.transform.parent;

        // All unsubmitted tiles have a white background.
        emptyTileColor = Color.white;

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                Image tile = row == 0 && column == 0
                    ? wordTile
                    : Instantiate(wordTile, grid);

                tile.name = $"Tile_{row + 1}_{column + 1}";

                tiles[row, column] = tile;

                letters[row, column] =
                    tile.GetComponentInChildren<TMP_Text>();

                // Default tile appearance.
                tiles[row, column].color = Color.white;
                letters[row, column].color = Color.black;
            }
        }
    }

    private void StartRound()
    {
        if (answerIndex < 0)
        {
            answerIndex = UnityEngine.Random.Range(0, answers.Length);
        }
        else
        {
            // After a loss, skip the word that was just played.
            int offset = UnityEngine.Random.Range(1, answers.Length);

            answerIndex = (answerIndex + offset) % answers.Length;
        }

        currentRow = 0;
        guess = "";
        invalidRow = false;
        state = RoundState.Playing;

        solvedPopUp.SetActive(false);

        // Hide the error message when starting a new round.
        if (wordDoesNotExistText != null)
            wordDoesNotExistText.SetActive(false);

        // Reset the board to white tiles with black letters.
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                tiles[row, column].color = emptyTileColor;
                letters[row, column].text = "";
                letters[row, column].color = Color.black;
            }
        }

        ResetKeyboardColors();
    }

    private void AddLetter(char letter)
    {
        if (!CanType)
            return;

        // If the previous word was invalid, start a new guess.
        if (invalidRow)
        {
            ClearInvalidWord();

            for (int column = 0; column < Columns; column++)
            {
                letters[currentRow, column].text = "";
            }

            guess = "";
        }

        if (guess.Length >= Columns)
            return;

        // Play a click when adding a letter.
        audioManager?.PlayClick();

        // Display black letters on white tiles while typing.
        letters[currentRow, guess.Length].text = letter.ToString();
        letters[currentRow, guess.Length].color = Color.black;
        tiles[currentRow, guess.Length].color = Color.white;

        guess += letter;
    }

    private void EraseLetter()
    {
        if (!CanType || guess.Length == 0)
            return;

        // Play a click when deleting a letter.
        audioManager?.PlayClick();

        // Remove the error message and restore tile colors.
        if (invalidRow)
        {
            ClearInvalidWord();
        }

        guess = guess.Substring(0, guess.Length - 1);

        letters[currentRow, guess.Length].text = "";
        letters[currentRow, guess.Length].color = Color.black;
        tiles[currentRow, guess.Length].color = Color.white;
    }

    private void ClearInvalidWord()
    {
        invalidRow = false;

        // Restore white backgrounds and black letters.
        SetCurrentRowColor(emptyTileColor);

        // Hide the error message.
        if (wordDoesNotExistText != null)
            wordDoesNotExistText.SetActive(false);
    }

    private void SubmitGuess()
    {
        if (!CanType || guess.Length != Columns)
            return;

        // Reject nonexistent words without using an attempt.
        if (!validGuesses.Contains(guess))
        {
            invalidRow = true;

            // Play the wrong sound.
            audioManager?.PlayWrongSound();

            // Turn the current row red with white letters.
            SetCurrentRowColor(new Color32(155, 55, 55, 255));

            // Display the error message above the grid.
            if (wordDoesNotExistText != null)
                wordDoesNotExistText.SetActive(true);

            return;
        }

        // Hide any previous error message.
        if (wordDoesNotExistText != null)
            wordDoesNotExistText.SetActive(false);

        string target = answers[answerIndex];

        ScoreRow(target);

        bool correct = guess == target;

        currentRow++;
        guess = "";

        // Player guessed the correct word.
        if (correct)
        {
            state = RoundState.Won;
            solvedFrame = Time.frameCount;

            // Play the puzzle completion sound.
            audioManager?.PlayPuzzleCompleted();

            transitionTime = Time.unscaledTime + 2f;

            solvedPopUp.SetActive(true);

            onSolved.Invoke();
            LayoutSolvedPopup();
        }

        // Player failed all six attempts.
        else if (currentRow == Rows)
        {
            state = RoundState.Lost;

            // Play the losing sound before restarting.
            audioManager?.PlayWrongSound();

            transitionTime = Time.unscaledTime + 2f;
        }

        // Player submitted a valid but incorrect word.
        else
        {
            audioManager?.PlayClick();
        }
    }

    private void SetCurrentRowColor(Color color)
    {
        for (int column = 0; column < Columns; column++)
        {
            tiles[currentRow, column].color = color;

            // Use black letters on white tiles.
            // Use white letters on colored tiles.
            letters[currentRow, column].color =
                color == Color.white ? Color.black : Color.white;
        }
    }

    // Leave the key sprite and success text in separate areas. The game manager
    // supplies the reward-specific message before this layout is applied.
    private void LayoutSolvedPopup()
    {
        if (solvedPopUp == null) return;

        RectTransform popup = solvedPopUp.GetComponent<RectTransform>();
        if (popup == null) return;

        popup.anchorMin = popup.anchorMax = new Vector2(0.5f, 0.5f);
        popup.pivot = new Vector2(0.5f, 0.5f);
        popup.anchoredPosition = Vector2.zero;
        popup.sizeDelta = new Vector2(880f, 450f);
        popup.localScale = Vector3.one;
        popup.SetAsLastSibling();

        Transform keyObject = popup.Find("GoldenKey");
        RectTransform key = keyObject as RectTransform;
        bool hasKey = key != null && key.gameObject.activeSelf;
        if (hasKey)
        {
            key.anchorMin = key.anchorMax = new Vector2(0.5f, 1f);
            key.pivot = new Vector2(0.5f, 0.5f);
            key.sizeDelta = new Vector2(170f, 76f);
            key.anchoredPosition = new Vector2(0f, -62f);

            Image keyImage = key.GetComponent<Image>();
            if (keyImage != null) keyImage.preserveAspect = true;
        }

        Transform textObject = popup.Find("WinningText");
        TMP_Text text = textObject != null ? textObject.GetComponent<TMP_Text>() : null;
        if (text == null) return;

        // Stretch within the card with left/right padding and a reserved icon slot.
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(40f, 28f);
        textRect.offsetMax = new Vector2(-40f, hasKey ? -120f : -28f);
        text.margin = Vector4.zero;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 22f;
        text.fontSizeMax = 35f;

        // Keep the instruction as a separate line, including in a standalone
        // Wordle HUD that does not have the hospital PuzzleSystem.
        if (!text.text.Contains("Press Enter"))
            text.text += "\n\n<size=70%>Press Enter to continue</size>";
    }

    private void ScoreRow(string target)
    {
        var clues = new Clue[Columns];
        var remaining = new int[26];

        // Reserve exact matches first so duplicate letters score correctly.
        for (int i = 0; i < Columns; i++)
        {
            if (guess[i] == target[i])
            {
                clues[i] = Clue.Green;
            }
            else
            {
                remaining[target[i] - 'A']++;
            }
        }

        for (int i = 0; i < Columns; i++)
        {
            char letter = guess[i];
            int index = letter - 'A';

            if (clues[i] != Clue.Green)
            {
                if (remaining[index] > 0)
                {
                    clues[i] = Clue.Yellow;
                    remaining[index]--;
                }
                else
                {
                    clues[i] = Clue.Gray;
                }
            }

            // Apply the appropriate background color.
            tiles[currentRow, i].color = ColorFor(clues[i]);

            // All submitted letters become white.
            letters[currentRow, i].color = Color.white;

            // Update the on-screen keyboard.
            UpdateKeyColor(letter, clues[i]);
        }
    }

    private void Update()
    {
        if (!ready)
            return;

        if (state == RoundState.Lost && Time.unscaledTime >= transitionTime)
        {
            // Restart with a different word after two seconds.
            StartRound();
        }
        else if (state == RoundState.Won && Time.frameCount > solvedFrame &&
                 (Input.GetKeyDown(KeyCode.Return) ||
                  Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            state = RoundState.Closed;

            solvedPopUp.SetActive(false);

            gameObject.SetActive(false);

            onHudClosed.Invoke();
        }
    }

    private static Color ColorFor(Clue clue)
    {
        switch (clue)
        {
            case Clue.Green:
                return new Color32(55, 125, 65, 255);

            case Clue.Yellow:
                return new Color32(151, 116, 25, 255);

            case Clue.Gray:
                return new Color32(58, 58, 62, 255);

            default:
                return new Color32(105, 108, 113, 255);
        }
    }
}