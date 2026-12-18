using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;

public class ConnectTheDots : MonoBehaviour,
    IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [SerializeField] private Color lineColor = Color.white;
    [SerializeField] private float lineWidth = 5f;
    [SerializeField] private UnityEvent onSolved = new UnityEvent();
    [SerializeField] private GameObject solvedPopup;
    [SerializeField] private float popupDuration = 2f;
    [SerializeField] private UnityEvent onHudClosed = new UnityEvent();

    private readonly List<RectTransform> dots = new List<RectTransform>();
    private readonly List<Image> dotImages = new List<Image>();
    private readonly List<Color> initialDotColors = new List<Color>();
    private readonly List<RectTransform> lines = new List<RectTransform>();
    private readonly Color connectedDotTint = new Color(0.66f, 0.80f, 0.68f, 1f);

    private RectTransform panel;
    private int nextDot;
    private bool drawing;
    private bool solved;

    // Mini-game sound effects.
    private MiniGameAudioManager audioManager;

    private void Awake()
    {
        panel = (RectTransform)transform;

        // Automatically find the audio manager inside the prefab.
        audioManager = GetComponentInChildren<MiniGameAudioManager>(true);

        // Look up the dots by number, regardless of their Hierarchy order.
        for (int number = 1; number <= 17; number++)
        {
            RectTransform dot = transform.Find("Dot" + number) as RectTransform;

            if (dot == null)
            {
                Debug.LogError($"Could not find Dot{number} under {name}.", this);
                return;
            }

            dots.Add(dot);
            Image dotImg = dot.GetComponent<Image>();
            dotImages.Add(dotImg);
            initialDotColors.Add(dotImg != null ? dotImg.color : Color.white);
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (solved || drawing || dots.Count != 17 ||
            eventData.button != PointerEventData.InputButton.Left)
            return;

        if (!IsOverDot(dots[0], eventData))
            return;

        drawing = true;

        // Play a click when selecting the first dot.
        audioManager?.PlayClick();
        HighlightDot(0, true);

        nextDot = 1; // List index 1 is Dot2.
        CreateLine();
        UpdateLine(DotCenter(dots[0]), DotCenter(dots[0]));
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!drawing || eventData.button != PointerEventData.InputButton.Left)
            return;

        Vector2 start = DotCenter(dots[nextDot - 1]);

        if (!IsOverDot(dots[nextDot], eventData))
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                panel, eventData.position, eventData.pressEventCamera,
                out Vector2 cursor);

            UpdateLine(start, cursor);
            return;
        }

        // Snap this segment to the center of the correct dot.
        Vector2 end = DotCenter(dots[nextDot]);
        UpdateLine(start, end);
        HighlightDot(nextDot, true);
        nextDot++;

        // Play a click for every correctly connected dot.
        audioManager?.PlayClick();

        if (nextDot == dots.Count)
        {
            solved = true;
            drawing = false;

            // Play the puzzle completion sound.
            audioManager?.PlayPuzzleCompleted();

            StartCoroutine(ShowSolvedPopup());
            return;
        }

        // The previous segment stays in place. Start a new one here.
        CreateLine();
        UpdateLine(end, end);
    }

    private IEnumerator ShowSolvedPopup()
    {
        solvedPopup.SetActive(true);
        onSolved.Invoke();

        // Let the player read the success message at their own pace.
        yield return null;
        yield return new WaitUntil(() =>
            Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter));

        solvedPopup.SetActive(false);
        gameObject.SetActive(false);
        onHudClosed.Invoke();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            ClearUnfinishedAttempt();
    }

    private void OnDisable()
    {
        ClearUnfinishedAttempt();
    }

    private void ClearUnfinishedAttempt()
    {
        if (!drawing)
            return;

        drawing = false;

        foreach (RectTransform line in lines)
            Destroy(line.gameObject);

        lines.Clear();

        for (int i = 0; i < dotImages.Count; i++)
            HighlightDot(i, false);
    }

    private void HighlightDot(int index, bool connected)
    {
        if (index < 0 || index >= dotImages.Count)
            return;

        Image img = dotImages[index];
        if (img != null)
            img.color = connected ? connectedDotTint : initialDotColors[index];
    }

    private bool IsOverDot(RectTransform dot, PointerEventData eventData)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            dot, eventData.position, eventData.pressEventCamera, out Vector2 point);

        float radius = dot.rect.width * 0.5f;
        return Vector2.Distance(point, dot.rect.center) <= radius;
    }

    private Vector2 DotCenter(RectTransform dot)
    {
        return panel.InverseTransformPoint(dot.TransformPoint(dot.rect.center));
    }

    private void CreateLine()
    {
        GameObject lineObject = new GameObject(
            "Puzzle Line", typeof(RectTransform), typeof(Image));

        RectTransform line = (RectTransform)lineObject.transform;
        line.SetParent(panel, false);
        line.anchorMin = line.anchorMax = panel.pivot;
        line.pivot = new Vector2(0f, 0.5f);

        // Draw above the background and behind the numbered dots.
        line.SetSiblingIndex(dots[0].GetSiblingIndex());

        Image image = lineObject.GetComponent<Image>();
        image.color = lineColor;
        image.raycastTarget = false;

        lines.Add(line);
    }

    private void UpdateLine(Vector2 start, Vector2 end)
    {
        RectTransform line = lines[lines.Count - 1];
        Vector2 direction = end - start;

        line.anchoredPosition = start;
        line.sizeDelta = new Vector2(direction.magnitude, lineWidth);
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        line.localRotation = Quaternion.Euler(0f, 0f, angle);
    }
}