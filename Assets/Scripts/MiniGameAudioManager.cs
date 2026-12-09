using UnityEngine;

public class MiniGameAudioManager : MonoBehaviour
{
    [Header("Sound Effects")]
    [SerializeField] private AudioSource soundEffectsSource;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip buttonClick;
    [SerializeField] private AudioClip puzzleCompletedSound;

    [Header("Correct and Incorrect Sounds")]
    [SerializeField] private AudioClip wordFound;
    [SerializeField] private AudioClip wrongSound;

    public void PlayClick()
    {
        if (soundEffectsSource != null && buttonClick != null)
        {
            soundEffectsSource.PlayOneShot(buttonClick);
        }
    }

    public void PlayPuzzleCompleted()
    {
        if (soundEffectsSource != null && puzzleCompletedSound != null)
        {
            soundEffectsSource.PlayOneShot(puzzleCompletedSound);
        }
    }

    public void PlayWordFound()
    {
        if (soundEffectsSource != null && wordFound != null)
        {
            soundEffectsSource.PlayOneShot(wordFound);
        }
    }

    public void PlayWrongSound()
    {
        if (soundEffectsSource != null && wrongSound != null)
        {
            soundEffectsSource.PlayOneShot(wrongSound);
        }
    }
}