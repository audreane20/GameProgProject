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

    private Color emptyTileColor;
    private int answerIndex = -1;
    private int currentRow;
    private string guess = "";
    private bool ready;
    private bool invalidRow;
    private RoundState state;
    private float transitionTime;

    private bool CanType => ready && state == RoundState.Playing;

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
        emptyTileColor = wordTile.color;

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                Image tile = row == 0 && column == 0
                    ? wordTile
                    : Instantiate(wordTile, grid);

                tile.name = $"Tile_{row + 1}_{column + 1}";
                tiles[row, column] = tile;
                letters[row, column] = tile.GetComponentInChildren<TMP_Text>();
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

        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                tiles[row, column].color = emptyTileColor;
                letters[row, column].text = "";
                letters[row, column].color = Color.white;
            }
        }

        ResetKeyboardColors();
    }

    private void AddLetter(char letter)
    {
        if (!CanType || guess.Length >= Columns)
            return;

        letters[currentRow, guess.Length].text = letter.ToString();
        guess += letter;
    }

    private void EraseLetter()
    {
        if (!CanType || guess.Length == 0)
            return;

        if (invalidRow)
        {
            SetCurrentRowColor(emptyTileColor);
            invalidRow = false;
        }

        guess = guess.Substring(0, guess.Length - 1);
        letters[currentRow, guess.Length].text = "";
    }

    private void SubmitGuess()
    {
        if (!CanType || guess.Length != Columns)
            return;

        if (!validGuesses.Contains(guess))
        {
            invalidRow = true;
            SetCurrentRowColor(new Color32(155, 55, 55, 255));
            return;
        }

        string target = answers[answerIndex];
        ScoreRow(target);

        bool correct = guess == target;
        currentRow++;
        guess = "";

        if (correct)
        {
            state = RoundState.Won;
            transitionTime = Time.unscaledTime + 2f;
            solvedPopUp.SetActive(true);
            onSolved.Invoke();
        }
        else if (currentRow == Rows)
        {
            state = RoundState.Lost;
            transitionTime = Time.unscaledTime + 2f;
        }
    }

    private void SetCurrentRowColor(Color color)
    {
        for (int column = 0; column < Columns; column++)
            tiles[currentRow, column].color = color;
    }

    private void ScoreRow(string target)
    {
        var clues = new Clue[Columns];
        var remaining = new int[26];

        // Reserve exact matches first so duplicate letters score correctly.
        for (int i = 0; i < Columns; i++)
        {
            if (guess[i] == target[i])
                clues[i] = Clue.Green;
            else
                remaining[target[i] - 'A']++;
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

            tiles[currentRow, i].color = ColorFor(clues[i]);
            UpdateKeyColor(letter, clues[i]);
        }
    }

    private void Update()
    {
        if (!ready || Time.unscaledTime < transitionTime)
            return;

        if (state == RoundState.Lost)
        {
            StartRound();
        }
        else if (state == RoundState.Won)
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