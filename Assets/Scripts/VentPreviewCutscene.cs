using System.Collections;
using UnityEngine;

/// <summary>
/// Plays a brief guided camera preview after the first puzzle is closed,
/// showing Room 204, the bottom-left wall vent, and the Cafeteria side beyond it.
/// </summary>
public class VentPreviewCutscene : MonoBehaviour
{
    [Header("Camera & Lighting")]
    [SerializeField] private Camera previewCamera;
    [SerializeField] private Light previewFillLight;

    [Header("Shot 1: Room 204 Corridor Sign")]
    [SerializeField] private Transform shot1Start;
    [SerializeField] private Transform shot1End;
    [SerializeField] private Transform shot1LookTarget;
    [SerializeField] private float shot1Duration = 2.3f;

    [Header("Shot 2: Room 204 Bottom-Left Vent")]
    [SerializeField] private Transform shot2Start;
    [SerializeField] private Transform shot2End;
    [SerializeField] private Transform shot2LookTarget;
    [SerializeField] private float shot2Duration = 2.8f;

    [Header("Shot 3: Cafeteria Side Beyond the Vent")]
    [SerializeField] private Transform shot3Start;
    [SerializeField] private Transform shot3End;
    [SerializeField] private Transform shot3LookTarget;
    [SerializeField] private float shot3Duration = 2.4f;

    [Header("Progression")]
    [SerializeField] private PuzzleSystem paperPuzzle;
    [SerializeField] private PuzzleSystem cafeteriaPuzzle;
    [SerializeField] private string nextObjective = "Check Room 204 for the vent to the Cafeteria";
    [SerializeField] private float fadeDuration = 0.28f;
    [SerializeField] private bool allowSkip = true;

    private bool isPlaying;
    private bool hasPlayed;
    private bool skipRequested;
    private Camera suspendedPlayerCamera;

    private void Awake()
    {
        if (previewCamera != null)
            previewCamera.gameObject.SetActive(false);
        if (previewFillLight != null)
            previewFillLight.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!hasPlayed && !isPlaying && paperPuzzle != null && paperPuzzle.IsSolved && !paperPuzzle.IsOpen)
            PlayPreview();
    }

    public void PlayPreview()
    {
        if (isPlaying || hasPlayed)
            return;

        if (previewCamera == null || shot1Start == null || shot2Start == null || shot3Start == null)
        {
            Debug.LogWarning("VentPreviewCutscene is missing camera or shot markers.", this);
            return;
        }

        hasPlayed = true;
        StartCoroutine(CutsceneRoutine());
    }

    private IEnumerator CutsceneRoutine()
    {
        isPlaying = true;
        skipRequested = false;

        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm == null)
        {
            isPlaying = false;
            yield break;
        }

        gm.SetExternalGameplayPaused(true);

        yield return FadeScreen(gm, 0f, 1f);
        ActivatePreviewCamera(gm);
        UpdateShotPose(shot1Start, shot1End, shot1LookTarget, 0f);
        yield return FadeScreen(gm, 1f, 0f);

        gm.DisplayHint("Find Room 204 on Floor 2...", shot1Duration + 0.2f);
        yield return RunShot(shot1Start, shot1End, shot1LookTarget, shot1Duration, false);

        if (!skipRequested)
        {
            yield return FadeScreen(gm, 0f, 0.7f, 0.16f);
            UpdateShotPose(shot2Start, shot2End, shot2LookTarget, 0f);
            yield return FadeScreen(gm, 0.7f, 0f, 0.18f);
            gm.DisplayHint("Look at the vent in Room 204...", shot2Duration + 0.2f);
            yield return RunShot(shot2Start, shot2End, shot2LookTarget, shot2Duration, true);
        }

        if (!skipRequested)
        {
            yield return FadeScreen(gm, 0f, 0.7f, 0.16f);
            UpdateShotPose(shot3Start, shot3End, shot3LookTarget, 0f);
            yield return FadeScreen(gm, 0.7f, 0f, 0.18f);
            gm.DisplayHint("It leads straight into the Cafeteria!", shot3Duration + 0.2f);
            yield return RunShot(shot3Start, shot3End, shot3LookTarget, shot3Duration, true);
        }

        yield return FadeScreen(gm, 0f, 1f);
        RestorePlayerCamera();
        gm.SetExternalGameplayPaused(false);
        yield return FadeScreen(gm, 1f, 0f);

        if (cafeteriaPuzzle == null || !cafeteriaPuzzle.IsSolved)
        {
            gm.SetObjectiveText(nextObjective);
            gm.DisplayHint("Go to Room 204 and use the vent to enter the Cafeteria.", 4f);
        }

        isPlaying = false;
    }

    private IEnumerator FadeScreen(EscapeGameManager gm, float fromAlpha, float toAlpha, float overrideDuration = -1f)
    {
        float dur = Mathf.Max(0.01f, overrideDuration > 0f ? overrideDuration : fadeDuration);
        for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
        {
            gm.SetScreenFade(Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(t / dur)));
            yield return null;
        }
        gm.SetScreenFade(toAlpha);
    }

    private IEnumerator RunShot(Transform start, Transform end, Transform lookTarget, float duration, bool allowSkipInput)
    {
        float dur = Mathf.Max(0.1f, duration);
        float elapsed = 0f;

        while (elapsed < dur)
        {
            if (allowSkip && allowSkipInput &&
                (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Escape)))
            {
                skipRequested = true;
                yield break;
            }

            float normalized = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
            UpdateShotPose(start, end, lookTarget, normalized);

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        UpdateShotPose(start, end, lookTarget, 1f);
    }

    private void UpdateShotPose(Transform start, Transform end, Transform lookTarget, float t)
    {
        if (previewCamera == null || start == null)
            return;

        Transform effectiveEnd = end != null ? end : start;
        Vector3 camPos = Vector3.Lerp(start.position, effectiveEnd.position, t);
        Quaternion camRot = lookTarget != null
            ? Quaternion.LookRotation((lookTarget.position - camPos).normalized, Vector3.up)
            : Quaternion.Slerp(start.rotation, effectiveEnd.rotation, t);

        previewCamera.transform.SetPositionAndRotation(camPos, camRot);

        if (previewFillLight != null)
        {
            Vector3 lightTarget = lookTarget != null ? lookTarget.position : camPos + camRot * Vector3.forward * 2f;
            Vector3 lightPos = Vector3.Lerp(camPos, lightTarget, 0.42f) + Vector3.up * 0.25f;
            previewFillLight.transform.SetPositionAndRotation(
                lightPos,
                Quaternion.LookRotation((lightTarget - lightPos).normalized, Vector3.up));
        }
    }

    private void ActivatePreviewCamera(EscapeGameManager gm)
    {
        Camera playerCam = gm != null && gm.Player != null
            ? gm.Player.GetComponentInChildren<Camera>()
            : Camera.main;

        if (playerCam != null && playerCam != previewCamera && playerCam.enabled)
        {
            suspendedPlayerCamera = playerCam;
            suspendedPlayerCamera.enabled = false;
        }

        if (previewCamera != null)
        {
            previewCamera.depth = 50f;
            previewCamera.gameObject.SetActive(true);
            previewCamera.enabled = true;
        }

        if (previewFillLight != null)
        {
            previewFillLight.gameObject.SetActive(true);
            previewFillLight.enabled = true;
        }
    }

    private void RestorePlayerCamera()
    {
        if (previewCamera != null)
        {
            previewCamera.enabled = false;
            previewCamera.gameObject.SetActive(false);
        }

        if (previewFillLight != null)
        {
            previewFillLight.enabled = false;
            previewFillLight.gameObject.SetActive(false);
        }

        if (suspendedPlayerCamera != null)
        {
            suspendedPlayerCamera.enabled = true;
            suspendedPlayerCamera = null;
        }
    }

    private void OnDisable()
    {
        if (isPlaying)
        {
            isPlaying = false;
            RestorePlayerCamera();
            EscapeGameManager gm = EscapeGameManager.Instance;
            if (gm != null)
            {
                gm.SetScreenFade(0f);
                gm.SetExternalGameplayPaused(false);
            }
        }
    }
}
