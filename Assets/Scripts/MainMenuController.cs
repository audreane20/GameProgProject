using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuController : MonoBehaviour
{
    public GameObject instructionsPanel;
    public GameObject playButton;
    public GameObject vers2Button;
    public GameObject instructionsButton;
    public GameObject quitButton;
    public GameObject TitleText;
    public string vers2SceneName = "Hospital";

    public void PlayGame()
    {
        // SceneManager.LoadScene("SampleScene");
        // Use the LoadingScreenManager to switch to the game scene with a loading screen
        LoadingScreenManager.Instance.SwitchToScene(1);
    }

    public void PlayVers2()
    {
        if (LoadingScreenManager.Instance != null)
            LoadingScreenManager.Instance.SwitchToScene(vers2SceneName);
        else
            SceneManager.LoadScene(vers2SceneName);
    }

    public void QuitGame()
    {
        Debug.Log("Quit button clicked.");
        Application.Quit();
    }

    public void OpenInstructions()
    {
        playButton.SetActive(false);
        if (vers2Button != null) vers2Button.SetActive(false);
        instructionsButton.SetActive(false);
        quitButton.SetActive(false);
        TitleText.SetActive(false);

        instructionsPanel.SetActive(true);
    }

    public void CloseInstructions()
    {
        instructionsPanel.SetActive(false);

        playButton.SetActive(true);
        if (vers2Button != null) vers2Button.SetActive(true);
        instructionsButton.SetActive(true);
        quitButton.SetActive(true);
        TitleText.SetActive(true);
    }

}