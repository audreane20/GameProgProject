using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public partial class WordSearchBoard :
    IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] private GameObject solvedPopUp;
    [SerializeField] private UnityEvent onSolved = new UnityEvent();
    [SerializeField] private UnityEvent onHudClosed = new UnityEvent();

    private readonly List<Image> selection = new List<Image>();
    private readonly HashSet<Image> foundTiles = new HashSet<Image>();
    private readonly HashSet<string> foundWords = new HashSet<string>();

    private Vector2Int startCell;
    private Color normalColor;
    private int? activePointer;

    // Mini-game sound effects.
    private MiniGameAudioManager audioManager;
    private Vector2Int? lastSoundCell;

    private static readonly Color DragColor = new Color32(52, 108, 160, 255);
    private static readonly Color FoundColor = new Color32(38, 116, 74, 255);

    private void Awake()
    {
        // Automatically find the audio manager inside the prefab.
        audioManager = GetComponentInChildren<MiniGameAudioManager>(true);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left ||
            activePointer.HasValue || foundWords.Count == targetWords.Count)
            return;

        if (!TryGetCell(eventData, out startCell))
            return;

        // Capture the template's original color before the first highlight.
        if (foundWords.Count == 0)
            normalColor = letterTile.color;

        activePointer = eventData.pointerId;
        lastSoundCell = null;

        UpdateSelection(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (activePointer == eventData.pointerId)
            UpdateSelection(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (activePointer != eventData.pointerId)
            return;

        activePointer = null;
        UpdateSelection(eventData);

        string word = "";

        foreach (Image tile in selection)
        {
            int index = tile.transform.GetSiblingIndex();
            word += board[index % Size, index / Size];
        }

        // Accept a word dragged from either end.
        if (!targetWords.Contains(word))
        {
            char[] letters = word.ToCharArray();
            System.Array.Reverse(letters);
            word = new string(letters);
        }

        bool foundNewWord = targetWords.Contains(word) && foundWords.Add(word);

        if (foundNewWord)
        {
            // Play the word found sound unless this is the final word.
            if (foundWords.Count < targetWords.Count)
            {
                audioManager?.PlayWordFound();
            }

            foreach (Image tile in selection)
                foundTiles.Add(tile);

            var lines = new List<string> { "Words to find" };

            foreach (string target in targetWords)
                lines.Add(foundWords.Contains(target) ? $"<s>{target}</s>" : target);

            wordList.text = string.Join("\n", lines);
        }

        ClearSelection();
        lastSoundCell = null;

        if (foundNewWord && foundWords.Count == targetWords.Count)
            StartCoroutine(FinishPuzzle());
    }

    private bool TryGetCell(PointerEventData eventData, out Vector2Int cell)
    {
        cell = default;

        GameObject hit = eventData.pointerCurrentRaycast.gameObject;

        if (hit == null || letterTile == null)
            return false;

        Transform grid = letterTile.transform.parent;
        Transform tile = hit.transform;

        // A raycast can hit the letter text or the tile behind it.
        while (tile != null && tile.parent != grid)
            tile = tile.parent;

        if (tile == null)
            return false;

        int index = tile.GetSiblingIndex();

        if (index >= Size * Size)
            return false;

        cell = new Vector2Int(index % Size, index / Size);

        return true;
    }

    private void UpdateSelection(PointerEventData eventData)
    {
        ClearSelection();

        if (!TryGetCell(eventData, out Vector2Int endCell))
            return;

        Vector2Int delta = endCell - startCell;

        int width = Mathf.Abs(delta.x);
        int height = Mathf.Abs(delta.y);

        if (width != 0 && height != 0 && width != height)
            return;

        // Only play a click when selecting a different valid letter.
        if (!lastSoundCell.HasValue || lastSoundCell.Value != endCell)
        {
            audioManager?.PlayClick();
            lastSoundCell = endCell;
        }

        var step = new Vector2Int(
            System.Math.Sign(delta.x),
            System.Math.Sign(delta.y));

        Transform grid = letterTile.transform.parent;

        for (int i = 0; i <= Mathf.Max(width, height); i++)
        {
            Vector2Int cell = startCell + step * i;

            Image tile = grid.GetChild(
                cell.y * Size + cell.x).GetComponent<Image>();

            selection.Add(tile);
            tile.color = DragColor;
        }
    }

    private void ClearSelection()
    {
        foreach (Image tile in selection)
            tile.color = foundTiles.Contains(tile) ? FoundColor : normalColor;

        selection.Clear();
    }

    private IEnumerator FinishPuzzle()
    {
        // Play the completion sound once all words are found.
        audioManager?.PlayPuzzleCompleted();

        if (solvedPopUp != null)
            solvedPopUp.SetActive(true);

        onSolved.Invoke();

        // Let the player read the success message at their own pace.
        yield return null;
        yield return new WaitUntil(() =>
            Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter));

        if (solvedPopUp != null)
            solvedPopUp.SetActive(false);

        gameObject.SetActive(false);
        onHudClosed.Invoke();
    }

    private void OnDisable()
    {
        activePointer = null;
        lastSoundCell = null;
        ClearSelection();
    }
}