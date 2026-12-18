using UnityEngine;

public class HeartbeatController : MonoBehaviour
{
    [Header("References")]
    public AudioSource heartbeatSource;
    public PlayerStamina playerStamina;
    public AudioClip breathingClip;

    [Header("Heartbeat Settings")]
    public float restingPitch = 0.8f;
    public float exhaustedPitch = 1.5f;

    [Range(0f, 1f)]
    public float restingVolume = 0.15f;

    [Range(0f, 1f)]
    public float exhaustedVolume = 0.6f;

    public float changeSpeed = 2f;

    [Header("Breathing Settings")]
    [Range(0f, 1f)]
    public float breathingThreshold = 0.25f;

    [Range(0f, 1f)]
    public float breathingRecoveryThreshold = 0.35f;

    [Range(0f, 1f)]
    public float breathingVolume = 0.7f;

    public bool silenceWhenInactive = true;

    private AudioSource breathingSource;
    private bool heavyBreathing;

    private void Start()
    {
        if (heartbeatSource == null)
            heartbeatSource = GetComponent<AudioSource>();

        if (playerStamina == null)
            playerStamina = FindFirstObjectByType<PlayerStamina>();

        if (heartbeatSource != null)
        {
            heartbeatSource.loop = true;
            heartbeatSource.playOnAwake = false;
            heartbeatSource.spatialBlend = 0f;
            heartbeatSource.pitch = restingPitch;
            heartbeatSource.volume = restingVolume;
        }

        // Create a separate audio source for heavy breathing.
        breathingSource = gameObject.AddComponent<AudioSource>();
        breathingSource.clip = breathingClip;
        breathingSource.loop = true;
        breathingSource.playOnAwake = false;
        breathingSource.spatialBlend = 0f;
        breathingSource.volume = 0f;
    }

    private void Update()
    {
        if (playerStamina == null)
            playerStamina = FindFirstObjectByType<PlayerStamina>();

        if (playerStamina == null ||
            !playerStamina.isActiveAndEnabled ||
            (silenceWhenInactive && ShouldBeSilent()))
        {
            StopSounds();
            return;
        }

        float staminaRatio = Mathf.Clamp01(
            playerStamina.CurrentStamina /
            Mathf.Max(playerStamina.MaxStamina, 0.01f)
        );

        float tiredness = 1f - staminaRatio;

        UpdateHeartbeat(tiredness);
        UpdateBreathing(staminaRatio);
    }

    private void UpdateHeartbeat(float tiredness)
    {
        if (heartbeatSource == null ||
            heartbeatSource.clip == null)
            return;

        float targetPitch = Mathf.Lerp(
            restingPitch, exhaustedPitch, tiredness
        );

        float targetVolume = Mathf.Lerp(
            restingVolume, exhaustedVolume, tiredness
        );

        heartbeatSource.pitch = Mathf.MoveTowards(
            heartbeatSource.pitch,
            targetPitch,
            changeSpeed * Time.deltaTime
        );

        heartbeatSource.volume = Mathf.MoveTowards(
            heartbeatSource.volume,
            targetVolume,
            changeSpeed * Time.deltaTime
        );

        // Start or restart the heartbeat once gameplay begins.
        if (!heartbeatSource.isPlaying)
            heartbeatSource.Play();
    }

    private void UpdateBreathing(float staminaRatio)
    {
        if (breathingSource == null ||
            breathingSource.clip == null)
            return;

        if (staminaRatio <= breathingThreshold)
            heavyBreathing = true;

        if (staminaRatio >= breathingRecoveryThreshold)
            heavyBreathing = false;

        float targetVolume = heavyBreathing
            ? breathingVolume
            : 0f;

        if (heavyBreathing && !breathingSource.isPlaying)
            breathingSource.Play();

        breathingSource.volume = Mathf.MoveTowards(
            breathingSource.volume,
            targetVolume,
            changeSpeed * Time.deltaTime
        );

        if (!heavyBreathing && breathingSource.volume <= 0f)
            breathingSource.Stop();
    }

    private bool ShouldBeSilent()
    {
        if (Time.timeScale == 0f)
            return true;

        if (HospitalConversation.IsTalking)
            return true;

        var gm = EscapeGameManager.Instance;

        return gm != null &&
               (gm.IsOver || !gm.CanInteractWithPuzzle);
    }

    private void StopSounds()
    {
        if (heartbeatSource != null)
            heartbeatSource.Stop();

        if (breathingSource != null)
        {
            breathingSource.Stop();
            breathingSource.volume = 0f;
        }
    }

    private void OnDisable()
    {
        StopSounds();
    }
}