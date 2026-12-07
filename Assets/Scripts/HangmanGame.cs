using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class HangmanGame : MonoBehaviour
{
    private const int MaxMisses = 6;

    [Header("Hangman UI")]
    [SerializeField] private TMP_Text answer;
    [SerializeField] private TMP_Text wrongLetters;
    [SerializeField] private TMP_InputField letterInput;
    [SerializeField] private Button letterButton;
    [SerializeField] private GameObject solvedPopUp;

    [Header("Body parts in reveal order")]
    [Tooltip("Head, Body, LeftArm, RightArm, LeftLeg, RightLeg")]
    [SerializeField] private GameObject[] bodyParts = new GameObject[MaxMisses];

    [Header("Hospital events")]
    [SerializeField] private UnityEvent onSolved = new UnityEvent();
    [SerializeField] private UnityEvent onHudClosed = new UnityEvent();

    private readonly string[] words =
    {
        "BANDAGE", "PATIENT", "STRETCHER", "THERMOMETER",
        "BANDAGES", "CLIPBOARD", "SURGEON", "PHARMACY",
        "BANDWIDTH", "SCALPEL", "SYRINGE", "BANDANA"
    };

    private readonly Dictionary<char, Button> keys = new Dictionary<char, Button>();
    private readonly HashSet<char> guesses = new HashSet<char>();
    private readonly List<char> missedLetters = new List<char>();

    private int wordIndex = -1;
    private bool roundLocked;

    private void Start()
    {
        if (answer == null || wrongLetters == null || letterInput == null ||
            letterButton == null || solvedPopUp == null)
        {
            Debug.LogError(
                "Assign Answer, Wrong Letters, Letter Input, Letter Button, " +
                "and Solved Pop Up on HangmanPanel.", this);
            enabled = false;
            return;
        }

        solvedPopUp.SetActive(false);

        // Keep physical typing available while hiding the input box.
        CanvasGroup inputGroup = letterInput.GetComponent<CanvasGroup>();
        if (inputGroup == null)
            inputGroup = letterInput.gameObject.AddComponent<CanvasGroup>();

        inputGroup.alpha = 0f;
        inputGroup.interactable = true;
        inputGroup.blocksRaycasts = false;

        letterInput.characterLimit = 1;
        letterInput.lineType = TMP_InputField.LineType.SingleLine;
        letterInput.onSubmit.AddListener(SubmitTypedLetter);

        BuildKeyboard();
        StartRound();
    }

    private void OnEnable()
    {
        // Restore typing if the player reopens an unfinished puzzle.
        if (wordIndex >= 0 && !roundLocked)
            FocusInput();
    }

    private void BuildKeyboard()
    {
        string[] rows = { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
        Transform keyboard = letterButton.transform.parent;

        for (int row = 0; row < rows.Length; row++)
        {
            string letters = rows[row];

            for (int column = 0; column < letters.Length; column++)
            {
                char letter = letters[column];

                Button key = row == 0 && column == 0
                    ? letterButton
                    : Instantiate(letterButton, keyboard);

                key.name = "Key_" + letter;
                key.GetComponentInChildren<TMP_Text>().text = letter.ToString();

                RectTransform rect = (RectTransform)key.transform;
                Vector2 center = new Vector2(0.5f, 0.5f);
                rect.anchorMin = center;
                rect.anchorMax = center;
                rect.pivot = center;
                rect.sizeDelta = new Vector2(58f, 48f);

                // Center each row independently to stagger the keys.
                float x = (column - (letters.Length - 1) / 2f) * 65f;
                float y = (1 - row) * 57f;
                rect.anchoredPosition = new Vector2(x, y);

                keys.Add(letter, key);
            }
        }

        foreach (KeyValuePair<char, Button> pair in keys)
        {
            char letter = pair.Key;
            pair.Value.onClick.AddListener(() => Guess(letter));
        }
    }

    private void StartRound()
    {
        if (wordIndex < 0)
        {
            wordIndex = Random.Range(0, words.Length);
        }
        else
        {
            // A loss always starts a different word.
            int offset = Random.Range(1, words.Length);
            wordIndex = (wordIndex + offset) % words.Length;
        }

        guesses.Clear();
        missedLetters.Clear();
        roundLocked = false;

        foreach (GameObject part in bodyParts)
        {
            if (part != null)
                part.SetActive(false);
        }

        foreach (Button key in keys.Values)
            key.interactable = true;

        wrongLetters.text = "Wrong letters\n—";
        letterInput.interactable = true;

        RefreshAnswer();
        FocusInput();
    }

    private void SubmitTypedLetter(string input)
    {
        if (roundLocked)
            return;

        if (!string.IsNullOrEmpty(input) && input.Length == 1)
        {
            char letter = char.ToUpperInvariant(input[0]);

            if (keys.ContainsKey(letter))
            {
                Guess(letter);
                return;
            }
        }

        FocusInput();
    }

    private void Guess(char letter)
    {
        if (roundLocked)
            return;

        // Both input methods share the same guess history.
        if (!guesses.Add(letter))
        {
            FocusInput();
            return;
        }

        keys[letter].interactable = false;
        string word = words[wordIndex];

        if (word.IndexOf(letter) < 0)
        {
            int partIndex = missedLetters.Count;
            missedLetters.Add(letter);

            wrongLetters.text =
                "Wrong letters\n" + string.Join("   ", missedLetters);

            if (partIndex < bodyParts.Length && bodyParts[partIndex] != null)
                bodyParts[partIndex].SetActive(true);
        }

        bool solved = RefreshAnswer();

        if (solved || missedLetters.Count == MaxMisses)
            StartCoroutine(FinishRound(solved));
        else
            FocusInput();
    }

    private bool RefreshAnswer()
    {
        string word = words[wordIndex];
        string[] displayedLetters = new string[word.Length];
        bool solved = true;

        for (int i = 0; i < word.Length; i++)
        {
            if (guesses.Contains(word[i]))
            {
                displayedLetters[i] = word[i].ToString();
            }
            else
            {
                displayedLetters[i] = "_";
                solved = false;
            }
        }

        int guessesLeft = MaxMisses - missedLetters.Count;

        answer.text = string.Join(" ", displayedLetters) +
                      "\nWrong guesses left: " + guessesLeft;

        return solved;
    }

    private void FocusInput()
    {
        letterInput.SetTextWithoutNotify("");
        letterInput.Select();
        letterInput.ActivateInputField();
    }

    private IEnumerator FinishRound(bool solved)
    {
        roundLocked = true;
        letterInput.SetTextWithoutNotify("");
        letterInput.interactable = false;

        foreach (Button key in keys.Values)
            key.interactable = false;

        if (solved)
        {
            solvedPopUp.SetActive(true);
            onSolved.Invoke();

            yield return new WaitForSecondsRealtime(2f);

            solvedPopUp.SetActive(false);
            gameObject.SetActive(false);
            onHudClosed.Invoke();
        }
        else
        {
            answer.text = "The word was " + words[wordIndex] +
                          ".\nTry a new word!";

            yield return new WaitForSecondsRealtime(2f);
            StartRound();
        }
    }
}