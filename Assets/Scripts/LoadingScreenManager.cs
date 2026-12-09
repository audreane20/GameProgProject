using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LoadingScreenManager : MonoBehaviour
{
    public static LoadingScreenManager Instance;
    public GameObject m_LoadingScreenObject;
    public Slider ProgressBar;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void SwitchToScene(int id)
    {
        m_LoadingScreenObject.SetActive(true);
        ProgressBar.value = 0f;
        StartCoroutine(SwitchToSceneAsync(id));
    }

    private IEnumerator SwitchToSceneAsync(int id)
    {
        AsyncOperation operation = SceneManager.LoadSceneAsync(id);

        while (!operation.isDone)
        {
            ProgressBar.value = operation.progress;
            yield return null;
        }

        ProgressBar.value = 1f;

        // The opening dialogue can pause game time as soon as the scene loads.
        yield return new WaitForSecondsRealtime(0.2f);

        m_LoadingScreenObject.SetActive(false);
    }
}