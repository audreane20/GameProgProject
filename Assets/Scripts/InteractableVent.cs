using System.Collections;
using UnityEngine;

/// <summary>
/// Makes a wall vent interactable with [E] so the player can crawl smoothly
/// to the linked landing point on the opposite side of the wall.
/// </summary>
public class InteractableVent : MonoBehaviour
{
    [Header("Vent Passage")]
    [SerializeField] private Transform arrivalPoint;
    [SerializeField] private string interactPrompt = "Press E to crawl through vent";
    [SerializeField] private float interactDistance = 2.1f;

    [Header("Progression Gate")]
    [SerializeField] private PuzzleSystem requiredPuzzle;

    [Header("Optional Progression Hints")]
    [SerializeField] private string arrivalMessage = "";
    [SerializeField] private string objectiveOnArrive = "";
    [SerializeField] private PuzzleSystem objectiveGatePuzzle;

    [Header("Audio & Timing")]
    [SerializeField] private AudioClip crawlSound;
    [SerializeField, Range(0f, 1f)] private float soundVolume = 0.65f;
    [SerializeField] private float fadeOutSeconds = 0.25f;
    [SerializeField] private float darkHoldSeconds = 0.14f;
    [SerializeField] private float fadeInSeconds = 0.28f;

    private static bool isTraversing;
    private static AudioClip fallbackCrawlClip;

    private void Update()
    {
        if (isTraversing || Time.timeScale == 0f || arrivalPoint == null)
            return;

        if (requiredPuzzle != null && (!requiredPuzzle.IsSolved || requiredPuzzle.IsOpen))
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm == null || gm.Player == null || !gm.CanInteractWithPuzzle || gm.IsOver)
            return;

        Vector3 playerPos = gm.Player.position;
        // Keep floor separation clean so Floor 1 players cannot trigger the Floor 2 vent.
        if (Mathf.Abs(playerPos.y - (transform.position.y - 0.65f)) > 1.75f)
            return;

        Vector3 chestPos = playerPos + Vector3.up * 0.7f;
        Vector3 interactionTarget = transform.position;
        if (Vector3.Distance(chestPos, interactionTarget) > interactDistance)
            return;

        // Ignore triggers so a separating solid wall prevents interacting from the back side.
        if (Physics.Linecast(
            chestPos,
            interactionTarget + transform.forward * 0.12f,
            out RaycastHit hit,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            if (hit.transform != transform &&
                !hit.transform.IsChildOf(transform) &&
                !hit.transform.IsChildOf(gm.Player))
            {
                return;
            }
        }

        gm.ShowPrompt(interactPrompt);

        if (Input.GetKeyDown(KeyCode.E))
            StartCoroutine(TraverseRoutine(gm));
    }

    private IEnumerator TraverseRoutine(EscapeGameManager gm)
    {
        isTraversing = true;
        gm.SetExternalGameplayPaused(true);

        AudioClip clip = crawlSound != null ? crawlSound : GetOrCreateFallbackClip();
        if (clip != null)
            gm.PlayOneShotSfx(clip, soundVolume);

        for (float t = 0f; t < fadeOutSeconds; t += Time.unscaledDeltaTime)
        {
            gm.SetScreenFade(Mathf.Clamp01(t / Mathf.Max(0.01f, fadeOutSeconds)));
            yield return null;
        }
        gm.SetScreenFade(1f);

        TeleportPlayer(gm.Player, arrivalPoint);

        yield return new WaitForSecondsRealtime(darkHoldSeconds);

        for (float t = 0f; t < fadeInSeconds; t += Time.unscaledDeltaTime)
        {
            gm.SetScreenFade(1f - Mathf.Clamp01(t / Mathf.Max(0.01f, fadeInSeconds)));
            yield return null;
        }
        gm.SetScreenFade(0f);

        gm.SetExternalGameplayPaused(false);

        if (!string.IsNullOrEmpty(objectiveOnArrive) &&
            (objectiveGatePuzzle == null || !objectiveGatePuzzle.IsSolved))
        {
            gm.SetObjectiveText(objectiveOnArrive);
        }

        if (!string.IsNullOrEmpty(arrivalMessage) &&
            (objectiveGatePuzzle == null || !objectiveGatePuzzle.IsSolved))
        {
            gm.DisplayHint(arrivalMessage, 3.2f);
        }

        isTraversing = false;
    }

    private static void TeleportPlayer(Transform player, Transform destination)
    {
        if (player == null || destination == null)
            return;

        CharacterController cc = player.GetComponent<CharacterController>();
        bool ccWasEnabled = cc != null && cc.enabled;
        if (ccWasEnabled)
            cc.enabled = false;

        player.SetPositionAndRotation(destination.position, destination.rotation);
        Physics.SyncTransforms();

        if (ccWasEnabled)
            cc.enabled = true;
    }

    private static AudioClip GetOrCreateFallbackClip()
    {
        if (fallbackCrawlClip != null)
            return fallbackCrawlClip;

        const int sampleRate = 22050;
        int totalSamples = (int)(sampleRate * 0.55f);
        float[] data = new float[totalSamples];

        uint rng = 0x51A7F91Du;
        for (int i = 0; i < totalSamples; i++)
        {
            float t = (float)i / totalSamples;
            rng = rng * 1664525u + 1013904223u;
            float white = ((rng >> 16) / 32768f) - 1f;

            // Initial metallic grate clank + muffled duct scrape
            float clank = i < 3200
                ? Mathf.Exp(-i / 750f) * (Mathf.Sin(2f * Mathf.PI * 190f * i / sampleRate) * 0.45f +
                                           Mathf.Sin(2f * Mathf.PI * 330f * i / sampleRate) * 0.25f)
                : 0f;
            float env = Mathf.Sin(t * Mathf.PI);
            data[i] = clank + white * env * 0.16f;
        }

        fallbackCrawlClip = AudioClip.Create("VentCrawlSfx", totalSamples, 1, sampleRate, false);
        fallbackCrawlClip.SetData(data, 0);
        return fallbackCrawlClip;
    }

    private void OnDisable()
    {
        if (isTraversing)
        {
            isTraversing = false;
            EscapeGameManager gm = EscapeGameManager.Instance;
            if (gm != null)
            {
                gm.SetScreenFade(0f);
                gm.SetExternalGameplayPaused(false);
            }
        }
    }
}
