using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class WordSearchBoard : MonoBehaviour
{
    [SerializeField] private Image letterTile;
    [SerializeField] private TMP_Text wordList;

    private const int Size = 8;
    private const int WordCount = 4;

    private readonly string[] wordBank =
    {
        "NURSE", "WARD", "MASK", "GLOVE", "PULSE", "GAUZE",
        "SYRINGE", "BANDAGE", "SCRUBS", "SPLINT", "MEDIC", "CLINIC"
    };

    // Right, down, and diagonally down-right in the grid.
    private readonly Vector2Int[] directions =
    {
        new Vector2Int(1, 0),
        new Vector2Int(0, 1),
        new Vector2Int(1, 1)
    };

    private readonly char[,] board = new char[Size, Size];
    private readonly List<string> targetWords = new List<string>();

    private void Start()
    {
        if (letterTile == null || wordList == null)
        {
            Debug.LogError("Assign Letter Tile and Word List on WordSearchPanel.", this);
            return;
        }

        var availableWords = new List<string>(wordBank);

        while (targetWords.Count < WordCount && availableWords.Count > 0)
        {
            int index = Random.Range(0, availableWords.Count);
            string word = availableWords[index];
            availableWords.RemoveAt(index);

            if (TryPlaceWord(word))
                targetWords.Add(word);
        }

        FillGrid();
        wordList.text = "Words to find\n" + string.Join("\n", targetWords);
    }

    private bool TryPlaceWord(string word)
    {
        var placements = new List<(int x, int y, Vector2Int direction)>();

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                foreach (Vector2Int direction in directions)
                {
                    if (Fits(word, x, y, direction))
                        placements.Add((x, y, direction));
                }
            }
        }

        if (placements.Count == 0)
            return false;

        var placement = placements[Random.Range(0, placements.Count)];

        for (int i = 0; i < word.Length; i++)
        {
            int x = placement.x + i * placement.direction.x;
            int y = placement.y + i * placement.direction.y;
            board[x, y] = word[i];
        }

        return true;
    }

    private bool Fits(string word, int x, int y, Vector2Int direction)
    {
        for (int i = 0; i < word.Length; i++)
        {
            int column = x + i * direction.x;
            int row = y + i * direction.y;

            if (column >= Size || row >= Size)
                return false;

            char existing = board[column, row];
            if (existing != '\0' && existing != word[i])
                return false;
        }

        return true;
    }

    private void FillGrid()
    {
        Transform grid = letterTile.transform.parent;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (board[x, y] == '\0')
                    board[x, y] = (char)('A' + Random.Range(0, 26));

                // Use the original tile for the first cell and copy it for the rest.
                Image tile = x == 0 && y == 0
                    ? letterTile
                    : Instantiate(letterTile, grid);

                tile.GetComponentInChildren<TMP_Text>().text = board[x, y].ToString();
            }
        }
    }
}