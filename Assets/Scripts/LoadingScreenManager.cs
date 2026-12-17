using System.Collections; // For IEnumerator and coroutines
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement; // For loading scenes
using UnityEngine.UI; // For the progress bar slider

// Shows the loading screen while Unity loads the next scene
public class LoadingScreenManager : MonoBehaviour
{
    // Lets other scripts use the same loading screen manager
    public static LoadingScreenManager Instance;

    // Assign the loading screen object and slider in the Inspector
    public GameObject m_LoadingScreenObject;
    public Slider ProgressBar;

    public bool IsLoading { get; private set; }

    private Canvas customOverlayCanvas;
    private TextMeshProUGUI customStatusText;
    private TextMeshProUGUI customPercentText;
    private Image customProgressFill;
    private RectTransform customSpinner;

    private void Awake()
    {
        // Remove the extra copy if a scene already has a loading screen manager
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        // Keep this manager available when Unity switches scenes
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void SwitchToScene(int id)
    {
        // The id is the scene's index in the build scene list
        // Show the loading screen and reset the bar before loading starts
        if (m_LoadingScreenObject != null)
            m_LoadingScreenObject.SetActive(true);
        if (ProgressBar != null)
            ProgressBar.value = 0f;

        IsLoading = true;
        // Start the coroutine so the bar can update while the scene loads
        StartCoroutine(SwitchToSceneAsync(id));
    }

    public void SwitchToScene(string sceneName)
    {
        IsLoading = true;
        EnsureCustomOverlay();
        customOverlayCanvas.gameObject.SetActive(true);
        if (m_LoadingScreenObject != null)
            m_LoadingScreenObject.SetActive(false);

        StartCoroutine(SwitchToSceneWithCustomOverlay(sceneName));
    }

    private IEnumerator SwitchToSceneAsync(int id)
    {
        // Load the scene in the background so the loading screen can stay visible
        AsyncOperation operation = SceneManager.LoadSceneAsync(id);
        while (!operation.isDone)
        {
            // Read Unity's loading progress and update the bar once per frame
            if (ProgressBar != null)
                ProgressBar.value = operation.progress;
            yield return null;
        }

        // Fill the bar once Unity finishes loading the scene
        if (ProgressBar != null)
            ProgressBar.value = 1f;

        // The opening dialogue pauses game time, so use real time for this wait
        // This lets the loading screen clear while the characters are talking
        yield return new WaitForSecondsRealtime(0.2f);

        if (m_LoadingScreenObject != null)
            m_LoadingScreenObject.SetActive(false);
        IsLoading = false;
    }

    private IEnumerator SwitchToSceneWithCustomOverlay(string sceneName)
    {
        float displayedProgress = 0f;
        float dotTimer = 0f;
        int dotCount = 1;

        UpdateOverlayVisuals(0f, dotCount);
        yield return null;

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
        operation.allowSceneActivation = false;

        while (!operation.isDone)
        {
            float rawProgress = Mathf.Clamp01(operation.progress / 0.9f);
            displayedProgress = Mathf.MoveTowards(displayedProgress, rawProgress, Time.unscaledDeltaTime * 1.8f);

            dotTimer += Time.unscaledDeltaTime;
            if (dotTimer >= 0.4f)
            {
                dotTimer = 0f;
                dotCount = (dotCount % 3) + 1;
            }

            if (customSpinner != null)
                customSpinner.Rotate(0f, 0f, -260f * Time.unscaledDeltaTime);

            UpdateOverlayVisuals(displayedProgress, dotCount);

            if (operation.progress >= 0.9f && displayedProgress >= 0.98f)
            {
                UpdateOverlayVisuals(1f, 3);
                operation.allowSceneActivation = true;
            }

            yield return null;
        }

        // Let the newly loaded scene settle for a couple of frames while still covered.
        for (int i = 0; i < 3; i++)
        {
            if (customSpinner != null)
                customSpinner.Rotate(0f, 0f, -260f * Time.unscaledDeltaTime);
            UpdateOverlayVisuals(1f, 3);
            yield return null;
        }

        customOverlayCanvas.gameObject.SetActive(false);
        IsLoading = false;
    }

    private void UpdateOverlayVisuals(float progress, int dotCount)
    {
        if (customStatusText != null)
            customStatusText.text = "Loading the game" + new string('.', dotCount);

        if (customPercentText != null)
            customPercentText.text = Mathf.RoundToInt(progress * 100f) + "%";

        if (customProgressFill != null)
            customProgressFill.fillAmount = progress;
    }

    private void EnsureCustomOverlay()
    {
        if (customOverlayCanvas != null)
            return;

        GameObject canvasObj = new GameObject("CustomLoadingOverlay");
        canvasObj.transform.SetParent(transform, false);

        customOverlayCanvas = canvasObj.AddComponent<Canvas>();
        customOverlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        customOverlayCanvas.sortingOrder = 1000;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Full-screen dark background
        GameObject bgObj = new GameObject("Background");
        bgObj.transform.SetParent(canvasObj.transform, false);
        Image bg = bgObj.AddComponent<Image>();
        bg.color = new Color(0.03f, 0.04f, 0.06f, 1f);
        StretchFull(bg.rectTransform);

        // Spinning ring icon
        GameObject spinObj = new GameObject("Spinner");
        spinObj.transform.SetParent(canvasObj.transform, false);
        Image spinImg = spinObj.AddComponent<Image>();
        spinImg.sprite = CreateRingSprite(128, 12);
        spinImg.color = new Color(0.75f, 0.85f, 0.98f, 1f);
        customSpinner = spinImg.rectTransform;
        customSpinner.anchorMin = new Vector2(0.5f, 0.5f);
        customSpinner.anchorMax = new Vector2(0.5f, 0.5f);
        customSpinner.anchoredPosition = new Vector2(0f, 80f);
        customSpinner.sizeDelta = new Vector2(84f, 84f);

        // "Loading the game..." text
        GameObject textObj = new GameObject("StatusText");
        textObj.transform.SetParent(canvasObj.transform, false);
        customStatusText = textObj.AddComponent<TextMeshProUGUI>();
        customStatusText.text = "Loading the game...";
        customStatusText.fontSize = 36f;
        customStatusText.fontStyle = FontStyles.Bold;
        customStatusText.color = new Color(0.94f, 0.95f, 0.98f, 1f);
        customStatusText.alignment = TextAlignmentOptions.Center;
        RectTransform textRt = customStatusText.rectTransform;
        textRt.anchorMin = new Vector2(0.5f, 0.5f);
        textRt.anchorMax = new Vector2(0.5f, 0.5f);
        textRt.anchoredPosition = new Vector2(0f, -10f);
        textRt.sizeDelta = new Vector2(700f, 60f);

        // Progress bar track
        GameObject barBgObj = new GameObject("ProgressBarBg");
        barBgObj.transform.SetParent(canvasObj.transform, false);
        Image barBg = barBgObj.AddComponent<Image>();
        barBg.color = new Color(0.16f, 0.18f, 0.24f, 1f);
        RectTransform barBgRt = barBg.rectTransform;
        barBgRt.anchorMin = new Vector2(0.5f, 0.5f);
        barBgRt.anchorMax = new Vector2(0.5f, 0.5f);
        barBgRt.anchoredPosition = new Vector2(0f, -72f);
        barBgRt.sizeDelta = new Vector2(560f, 18f);

        // Progress bar fill (Filled Horizontal)
        GameObject fillObj = new GameObject("ProgressBarFill");
        fillObj.transform.SetParent(barBgObj.transform, false);
        customProgressFill = fillObj.AddComponent<Image>();
        customProgressFill.sprite = CreateSolidSprite();
        customProgressFill.type = Image.Type.Filled;
        customProgressFill.fillMethod = Image.FillMethod.Horizontal;
        customProgressFill.fillAmount = 0f;
        customProgressFill.color = new Color(0.55f, 0.80f, 0.98f, 1f);
        StretchFull(customProgressFill.rectTransform);

        // Percentage label
        GameObject pctObj = new GameObject("PercentText");
        pctObj.transform.SetParent(canvasObj.transform, false);
        customPercentText = pctObj.AddComponent<TextMeshProUGUI>();
        customPercentText.text = "0%";
        customPercentText.fontSize = 22f;
        customPercentText.color = new Color(0.75f, 0.80f, 0.88f, 1f);
        customPercentText.alignment = TextAlignmentOptions.Center;
        RectTransform pctRt = customPercentText.rectTransform;
        pctRt.anchorMin = new Vector2(0.5f, 0.5f);
        pctRt.anchorMax = new Vector2(0.5f, 0.5f);
        pctRt.anchoredPosition = new Vector2(0f, -108f);
        pctRt.sizeDelta = new Vector2(200f, 36f);
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Sprite CreateSolidSprite()
    {
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
    }

    private static Sprite CreateRingSprite(int size, int thickness)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float center = (size - 1) * 0.5f;
        float outerR = center - 2f;
        float innerR = outerR - thickness;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx); // -PI..PI

                bool inRing = dist >= innerR && dist <= outerR;
                // Leave a ~90-degree gap so rotation is clearly visible.
                bool inArc = angle > -Mathf.PI * 0.5f;
                float alpha = (inRing && inArc) ? 1f : 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
