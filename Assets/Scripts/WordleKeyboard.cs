using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class WordleGame
{
    private readonly Dictionary<char, Button> keyboardKeys =
        new Dictionary<char, Button>();

    private readonly Dictionary<char, Clue> keyboardClues =
        new Dictionary<char, Clue>();

    private void BuildKeyboard()
    {
        string[] rows = { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
        Transform parent = letterButton.transform.parent;

        const float letterWidth = 58f;
        const float keyHeight = 48f;
        const float gap = 7f;
        const float enterWidth = 84f;
        const float backspaceWidth = 112f;

        for (int row = 0; row < rows.Length; row++)
        {
            string rowLetters = rows[row];
            bool bottomRow = row == rows.Length - 1;
            float y = (1 - row) * 57f;

            float rowWidth = rowLetters.Length * (letterWidth + gap) - gap;

            if (bottomRow)
                rowWidth += enterWidth + backspaceWidth + 2f * gap;

            float x = -rowWidth / 2f;

            if (bottomRow)
            {
                Button enter = Instantiate(letterButton, parent);
                PlaceKey(enter, "Enter", x, y, enterWidth, keyHeight);
                enter.onClick.AddListener(SubmitGuess);
                x += enterWidth + gap;
            }

            for (int column = 0; column < rowLetters.Length; column++)
            {
                char letter = rowLetters[column];

                Button key = row == 0 && column == 0
                    ? letterButton
                    : Instantiate(letterButton, parent);

                PlaceKey(key, letter.ToString(), x, y, letterWidth, keyHeight);
                keyboardKeys.Add(letter, key);
                x += letterWidth + gap;
            }

            if (bottomRow)
            {
                Button backspace = Instantiate(letterButton, parent);
                PlaceKey(backspace, "Backspace", x, y, backspaceWidth, keyHeight);
                backspace.onClick.AddListener(EraseLetter);
            }
        }

        // Attach letter actions after cloning the template.
        foreach (KeyValuePair<char, Button> entry in keyboardKeys)
        {
            char letter = entry.Key;
            entry.Value.onClick.AddListener(() => AddLetter(letter));
        }
    }

    private void PlaceKey(Button button, string label, float left,
                          float y, float width, float height)
    {
        button.name = "Key_" + label;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        RectTransform rect = (RectTransform)button.transform;
        Vector2 center = new Vector2(0.5f, 0.5f);

        rect.anchorMin = center;
        rect.anchorMax = center;
        rect.pivot = center;
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(left + width / 2f, y);

        TMP_Text text = button.GetComponentInChildren<TMP_Text>();
        text.text = label;
        text.color = Color.white;
        text.fontSize = label.Length == 1 ? 30 : 20;
        text.alignment = TextAlignmentOptions.Center;

        button.targetGraphic.color = ColorFor(Clue.Unused);
    }

    private void ResetKeyboardColors()
    {
        foreach (KeyValuePair<char, Button> entry in keyboardKeys)
        {
            keyboardClues[entry.Key] = Clue.Unused;
            entry.Value.targetGraphic.color = ColorFor(Clue.Unused);
        }
    }

    private void UpdateKeyColor(char letter, Clue clue)
    {
        // Keep the strongest clue across all guesses: green > yellow > gray.
        if ((int)clue <= (int)keyboardClues[letter])
            return;

        keyboardClues[letter] = clue;
        keyboardKeys[letter].targetGraphic.color = ColorFor(clue);
    }

    private void OnGUI()
    {
        if (!CanType)
            return;

        Event keyEvent = Event.current;

        if (keyEvent.type != EventType.KeyDown ||
            keyEvent.control || keyEvent.command || keyEvent.alt)
            return;

        if (keyEvent.keyCode == KeyCode.Return ||
            keyEvent.keyCode == KeyCode.KeypadEnter)
        {
            SubmitGuess();
            keyEvent.Use();
            return;
        }

        if (keyEvent.keyCode == KeyCode.Backspace)
        {
            EraseLetter();
            keyEvent.Use();
            return;
        }

        char letter = char.ToUpperInvariant(keyEvent.character);

        if (letter >= 'A' && letter <= 'Z')
        {
            AddLetter(letter);
            keyEvent.Use();
        }
    }
}