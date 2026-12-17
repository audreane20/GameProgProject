using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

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
        "RADIOLOGY", "SCANNER", "CAFETERIA", "HALLWAY",
        "BANDAGE", "STRETCHER", "THERMOMETER", "CLIPBOARD",
        "PHARMACY", "EMERGENCY", "SCALPEL", "HOSPITAL"
    };

    private readonly Dictionary<char, Button> keys =
        new Dictionary<char, Button>();

    private readonly HashSet<char> guesses = new HashSet<char>();
    private readonly List<char> missedLetters = new List<char>();

    private int wordIndex = -1;
    private bool roundLocked;

    // Mini-game sound effects.
    private MiniGameAudioManager audioManager;

    private void Awake()
    {
        // Automatically find the audio manager inside the prefab.
        audioManager = GetComponentInChildren<MiniGameAudioManager>(true);
    }

    private void Start()
    {
        if (answer == null || wrongLetters == null ||
            letterButton == null || solvedPopUp == null)
        {
            Debug.LogError(
                "Assign Answer, Wrong Letters, Letter Button, " +
                "and Solved Pop Up on HangmanPanel.", this);

            enabled = false;
            return;
        }

        solvedPopUp.SetActive(false);

        // Physical keyboard input is detected directly.
        // The old input field is no longer required.
        if (letterInput != null)
        {
            letterInput.SetTextWithoutNotify("");
            letterInput.interactable = false;
            letterInput.gameObject.SetActive(false);
        }

        BuildKeyboard();
        StartRound();
    }

    private void Update()
    {
        // Prevent guessing while the round is finished.
        if (roundLocked || wordIndex < 0)
            return;

        HandlePhysicalKeyboard();
    }

    private void HandlePhysicalKeyboard()
    {
#if ENABLE_INPUT_SYSTEM

        // Unity's new Input System.
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        foreach (var key in keyboard.allKeys)
        {
            if (!key.wasPressedThisFrame)
                continue;

            string keyName = key.displayName;

            if (string.IsNullOrEmpty(keyName) || keyName.Length != 1)
                continue;

            char letter = char.ToUpperInvariant(keyName[0]);

            // Only accept letters from A to Z.
            if (letter >= 'A' && letter <= 'Z' && keys.ContainsKey(letter))
            {
                Guess(letter);

                if (roundLocked)
                    return;
            }
        }

#elif ENABLE_LEGACY_INPUT_MANAGER

        // Unity's original Input Manager.
        foreach (char character in Input.inputString)
        {
            char letter = char.ToUpperInvariant(character);

            // Only accept letters from A to Z.
            if (letter >= 'A' && letter <= 'Z' && keys.ContainsKey(letter))
            {
                Guess(letter);

                if (roundLocked)
                    return;
            }
        }

#endif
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

                key.GetComponentInChildren<TMP_Text>().text =
                    letter.ToString();

                RectTransform rect = (RectTransform)key.transform;

                Vector2 center = new Vector2(0.5f, 0.5f);

                rect.anchorMin = center;
                rect.anchorMax = center;
                rect.pivot = center;
                rect.sizeDelta = new Vector2(58f, 48f);

                // Center each row independently.
                float x = (column - (letters.Length - 1) / 2f) * 65f;
                float y = (1 - row) * 57f;

                rect.anchoredPosition = new Vector2(x, y);

                keys.Add(letter, key);
            }
        }

        // Allow players to click the on-screen keyboard.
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

        // Hide all Hangman body parts.
        foreach (GameObject part in bodyParts)
        {
            if (part != null)
                part.SetActive(false);
        }

        // Enable all on-screen keyboard buttons.
        foreach (Button key in keys.Values)
        {
            key.interactable = true;
        }

        wrongLetters.text = "Wrong letters\n?";

        RefreshAnswer();
    }

    private void Guess(char letter)
    {
        if (roundLocked)
            return;

        // Ignore invalid letters.
        if (!keys.ContainsKey(letter))
            return;

        // Prevent repeated guesses from either keyboard.
        if (!guesses.Add(letter))
            return;

        // Disable the corresponding on-screen button.
        keys[letter].interactable = false;

        string word = words[wordIndex];

        bool correctLetter = word.IndexOf(letter) >= 0;

        if (!correctLetter)
        {
            int partIndex = missedLetters.Count;

            missedLetters.Add(letter);

            // Play a click unless this is the final incorrect guess.
            if (missedLetters.Count < MaxMisses)
            {
                audioManager?.PlayClick();
            }

            wrongLetters.text =
                "Wrong letters\n" + string.Join("   ", missedLetters);

            // Reveal the next Hangman body part.
            if (partIndex < bodyParts.Length &&
                bodyParts[partIndex] != null)
            {
                bodyParts[partIndex].SetActive(true);
            }
        }

        bool solved = RefreshAnswer();

        // Play the correct letter sound unless the puzzle is complete.
        if (correctLetter && !solved)
        {
            audioManager?.PlayWordFound();
        }

        // Check whether the player won or lost.
        if (solved || missedLetters.Count == MaxMisses)
        {
            StartCoroutine(FinishRound(solved));
        }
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

    private IEnumerator FinishRound(bool solved)
    {
        roundLocked = true;

        // Disable the on-screen keyboard.
        foreach (Button key in keys.Values)
        {
            key.interactable = false;
        }

        if (solved)
        {
            // Play the puzzle completion sound.
            audioManager?.PlayPuzzleCompleted();

            solvedPopUp.SetActive(true);

            onSolved.Invoke();

            // Let the player read the success message at their own pace.
            yield return null;
            yield return new WaitUntil(() =>
                Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.KeypadEnter));

            solvedPopUp.SetActive(false);

            gameObject.SetActive(false);

            onHudClosed.Invoke();
        }
        else
        {
            // Play the losing sound.
            audioManager?.PlayWrongSound();

            // Display the correct word before restarting.
            answer.text = "The word was " + words[wordIndex] +
                          ".\nTry a new word!";

            yield return new WaitForSecondsRealtime(2f);

            // Restart with a different word.
            StartRound();
        }
    }
}