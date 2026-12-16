using System.Collections; // For IEnumerator and coroutines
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
        m_LoadingScreenObject.SetActive(true);
        ProgressBar.value = 0f;

        // Start the coroutine so the bar can update while the scene loads
        StartCoroutine(SwitchToSceneAsync(id));
    }

    private IEnumerator SwitchToSceneAsync(int id)
    {
        // Load the scene in the background so the loading screen can stay visible
        AsyncOperation operation = SceneManager.LoadSceneAsync(id);

        while (!operation.isDone)
        {
            // Read Unity's loading progress and update the bar once per frame
            ProgressBar.value = operation.progress;
            yield return null;
        }

        // Fill the bar once Unity finishes loading the scene
        ProgressBar.value = 1f;

        // The opening dialogue pauses game time, so use real time for this wait
        // This lets the loading screen clear while the characters are talking
        yield return new WaitForSecondsRealtime(0.2f);

        m_LoadingScreenObject.SetActive(false);
    }
}