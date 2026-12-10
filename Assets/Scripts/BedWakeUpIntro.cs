using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Camera-only wake-up sequence from a hospital bed:
/// starts with closed eyes, blinks open with blurry URP DepthOfField vision,
/// looks around the room (and toward any assigned NPC targets), then finishes.
/// Not linked to game start automatically — attach to a GameObject or Camera when ready.
/// </summary>
public class BedWakeUpIntro : MonoBehaviour
{
    [Header("Trigger")]
    [SerializeField] private bool playOnStart = true;

    [Header("Bed & Camera")]
    [SerializeField] private Camera targetCamera;
    [Tooltip("If true, moves the camera onto bedTransform/fallbackBedPosition. Leave false to use where you placed targetCamera in the scene.")]
    [SerializeField] private bool snapToBed = false;
    [Tooltip("Leave empty to auto-find 'Bed-material (1)' nearest fallbackBedPosition.")]
    [SerializeField] private Transform bedTransform;
    [SerializeField] private string bedObjectName = "Bed-material (1)";
    [SerializeField] private Vector3 fallbackBedPosition = new Vector3(136.9513f, 158.1999f, 48.6543f);
    [Tooltip("Camera offset relative to the bed's bounds center (or transform if no Renderer).")]
    [SerializeField] private Vector3 bedEyeOffset = new Vector3(0f, 0.45f, -0.35f);
    [Tooltip("Keep the player disabled so only the bed camera runs during the intro.")]
    [SerializeField] private bool disablePlayer = true;
    [Tooltip("Re-enable the player right where the camera hopped out of bed once the intro finishes.")]
    [SerializeField] private bool enablePlayerAfterIntro = true;

    [Header("Eyelids & Blur Timing")]
    [SerializeField] private float initialBlackWait = 0.6f;
    [SerializeField] private float firstSquintDuration = 0.9f;
    [SerializeField] private float blinkCloseDuration = 0.35f;
    [SerializeField] private float fullOpenDuration = 1.4f;
    [SerializeField] private float blurClearDuration = 3.5f;
    [SerializeField] private float startBlurEndDistance = 1.5f;
    [SerializeField] private float startBlurMaxRadius = 1.5f;

    public enum Speaker
    {
        You,
        Mom,
        Doctor
    }

    [Serializable]
    public struct DialogueLine
    {
        public Speaker speaker;
        [TextArea(2, 4)]
        public string text;
    }

    [Header("Looking Around & NPCs")]
    [Tooltip("Optional NPCs laying in the room. If empty, the camera pans left/right using default angles.")]
    [SerializeField] private Transform[] npcLookTargets;
    [SerializeField] private float lookAroundSpeed = 1.6f;
    [SerializeField] private float lookHoldTime = 1.2f;
    [SerializeField] private bool allowMouseLook = false;
    [SerializeField] private float mouseSensitivity = 1.5f;

    [Header("Post-Wake Dialogue")]
    [SerializeField] private bool playDialogueAfterLookAround = true;
    [Tooltip("Leave empty to auto-find 'Mom' in the scene (on the right side of the bed).")]
    [SerializeField] private Transform momTarget;
    [Tooltip("Leave empty to auto-find 'Doctor' in the scene (on the left side of the bed).")]
    [SerializeField] private Transform doctorTarget;
    [SerializeField] private float npcFaceHeight = 1.45f;
    [SerializeField] private float speakerTurnDuration = 0.65f;
    [SerializeField] private float typewriterSpeed = 38f;
    [SerializeField] private DialogueLine[] dialogueLines =
    {
        new DialogueLine { speaker = Speaker.Mom, text = "Oh, thank goodness... you're finally awake! You gave us such a scare." },
        new DialogueLine { speaker = Speaker.You, text = "Mom...? Where am I? My head feels so heavy... what happened?" },
        new DialogueLine { speaker = Speaker.Mom, text = "You're in the hospital, sweetheart. You were in a short coma, but you're awake now. I'm right here." },
        new DialogueLine { speaker = Speaker.You, text = "A coma? Why am I even in the hospital? Did something happen to me?" },
        new DialogueLine { speaker = Speaker.Doctor, text = "Take it easy, buddy. You're safe here. I'm glad to see your eyes open." },
        new DialogueLine { speaker = Speaker.Doctor, text = "I know this is a lot to take in, but we ran some tests while you were out... We found out that you have cancer." },
        new DialogueLine { speaker = Speaker.You, text = "...Cancer? What does that mean? Am I going to be okay?" },
        new DialogueLine { speaker = Speaker.Mom, text = "We're going to get through this together, okay? Just get some rest for now." }
    };

    [Header("Power Outage Finale")]
    [SerializeField] private bool playPowerOutageAfterDialogue = true;
    [SerializeField] private float powerOutageDelay = 0.35f;
    [SerializeField] private float powerOutageShakeDuration = 1.1f;
    [SerializeField] private float shakePositionAmount = 0.03f;
    [SerializeField] private float shakeRotationAmount = 1.8f;
    [SerializeField] private float blackoutOverlayAlpha = 0.88f;
    [SerializeField] private AudioClip powerOutSound;
    [SerializeField] private Volume horrorVolume;
    [Tooltip("Where the camera hops out of bed relative to its starting bed rotation.")]
    [SerializeField] private Vector3 jumpOutOffset = new Vector3(0.65f, 0.15f, 0.4f);
    [SerializeField] private float jumpOutDuration = 0.55f;
    [SerializeField] private DialogueLine[] postOutageMonologue =
    {
        new DialogueLine { speaker = Speaker.You, text = "Huh?! What just happened...?" },
        new DialogueLine { speaker = Speaker.You, text = "Mom? ...Doctor? Where did they go?!" },
        new DialogueLine { speaker = Speaker.You, text = "Why is it so dark in here... Maybe the power went out. I should check on the generators." }
    };

    [Header("Audio: Bed Monitor & Dialogue Voices")]
    [SerializeField] private bool playHospitalMonitorBeep = true;
    [SerializeField] private AudioClip monitorBeepClip;
    [SerializeField] private float monitorBeepInterval = 0.95f;
    [SerializeField, Range(0f, 1f)] private float monitorBeepVolume = 0.22f;
    [SerializeField] private bool stopMonitorOnPowerOutage = true;

    [Space(4)]
    [SerializeField] private bool playDialogueVoiceBlips = true;
    [SerializeField] private AudioClip customDialogueBlip;
    [SerializeField, Range(0f, 1f)] private float dialogueVoiceVolume = 0.26f;
    [SerializeField] private float minVoiceBlipInterval = 0.045f;
    [SerializeField] private float youVoicePitch = 1.05f;
    [SerializeField] private float momVoicePitch = 1.28f;
    [SerializeField] private float doctorVoicePitch = 0.72f;

    [Header("Events")]
    [SerializeField] private UnityEvent onIntroComplete;

    public event Action OnPowerOutage;
    public event Action OnIntroFinished;
    public bool IsPlaying { get; private set; }

    private Canvas overlayCanvas;
    private RectTransform topEyelid;
    private RectTransform bottomEyelid;
    private Image fadeOverlay;

    private GameObject dialogueBox;
    private Image speakerPillBg;
    private Image speakerAccentBar;
    private TextMeshProUGUI speakerLabel;
    private TextMeshProUGUI dialogueText;
    private TextMeshProUGUI continueHint;

    private Volume blurVolume;
    private DepthOfField depthOfField;

    private Quaternion baseLookRotation;
    private float yawOffset;
    private float pitchOffset;
    private GameObject disabledPlayerObject;
    private FlickeringLight[] pausedFlickers;

    private Coroutine monitorBeepCoroutine;
    private AudioSource monitorAudioSource;
    private AudioClip generatedMonitorClip;
    private AudioClip generatedMonitorPowerDownClip;

    private readonly AudioSource[] voicePool = new AudioSource[4];
    private int voicePoolIndex;
    private AudioClip[] generatedVoiceBlips;
    private float nextAllowedVoiceTime;
    private Speaker currentDialogueSpeaker = Speaker.You;

    private void Awake()
    {
        if (playOnStart)
        {
            if (horrorVolume == null)
            {
                GameObject hv = GameObject.Find("Global Volume (Horror)");
                if (hv != null) horrorVolume = hv.GetComponent<Volume>();
            }
            if (horrorVolume != null)
                horrorVolume.weight = 0f;

            if (disablePlayer)
                DisablePlayerBeforeStart();
        }
    }

    private void Start()
    {
        if (playOnStart)
            PlayIntro();
    }

    private void DisablePlayerBeforeStart()
    {
        ChildPlayerController playerController = FindFirstObjectByType<ChildPlayerController>(FindObjectsInactive.Include);
        if (playerController != null)
        {
            disabledPlayerObject = playerController.gameObject;
            if (disabledPlayerObject.activeSelf)
                disabledPlayerObject.SetActive(false);
        }
    }

    public void PlayIntro()
    {
        if (IsPlaying)
            return;

        StartCoroutine(WakeUpRoutine());
    }

    public void SkipForRetry()
    {
        StopAllCoroutines();
        IsPlaying = false;
        CleanupEffects();

        if (momTarget == null)
        {
            GameObject momObj = GameObject.Find("Mom");
            if (momObj != null) momTarget = momObj.transform;
        }
        if (doctorTarget == null)
        {
            GameObject doctorObj = GameObject.Find("Doctor");
            if (doctorObj != null) doctorTarget = doctorObj.transform;
        }

        if (momTarget != null) momTarget.gameObject.SetActive(false);
        if (doctorTarget != null) doctorTarget.gameObject.SetActive(false);

        // Apply post-outage lighting state.
        if (horrorVolume == null)
        {
            GameObject hv = GameObject.Find("Global Volume (Horror)");
            if (hv != null) horrorVolume = hv.GetComponent<Volume>();
        }
        if (horrorVolume != null)
            horrorVolume.weight = 1f;

        if (pausedFlickers != null)
        {
            for (int i = 0; i < pausedFlickers.Length; i++)
            {
                if (pausedFlickers[i] != null)
                    pausedFlickers[i].enabled = true;
            }
        }

        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < sceneLights.Length; i++)
        {
            if (sceneLights[i] != null && sceneLights[i].GetComponentInParent<ChildPlayerController>() == null)
                sceneLights[i].intensity = 0f;
        }
        RenderSettings.ambientLight = new Color(0.10f, 0.11f, 0.15f, 1f);
        RenderSettings.ambientIntensity = 0.45f;

        if (disabledPlayerObject == null)
            DisablePlayerBeforeStart();

        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        Vector3 spawnPos = cam != null ? cam.transform.position : fallbackBedPosition;
        Quaternion spawnRot = cam != null ? Quaternion.LookRotation(new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z).normalized, Vector3.up) : Quaternion.identity;

        if (cam != null)
        {
            spawnPos = cam.transform.position + spawnRot * jumpOutOffset;
            if (Physics.Raycast(spawnPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point + Vector3.up * 0.05f;
        }

        if (enablePlayerAfterIntro && disabledPlayerObject != null)
        {
            disabledPlayerObject.transform.position = spawnPos;
            disabledPlayerObject.transform.rotation = spawnRot;
            disabledPlayerObject.SetActive(true);
        }
    }

    private IEnumerator WakeUpRoutine()
    {
        IsPlaying = true;

        // Ensure the camera and black eyelids are in place immediately so nothing flashes before the intro.
        if (disablePlayer && disabledPlayerObject == null)
            DisablePlayerBeforeStart();

        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        if (cam == null)
        {
            // Fallback: find any camera in the scene (even if ChildPlayerController disabled Main Camera).
            Camera[] cams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i].CompareTag("MainCamera") && (disabledPlayerObject == null || !cams[i].transform.IsChildOf(disabledPlayerObject.transform)))
                {
                    cam = cams[i];
                    break;
                }
            }
            if (cam == null)
            {
                GameObject camObj = new GameObject("WakeUpIntroCamera");
                cam = camObj.AddComponent<Camera>();
                camObj.tag = "MainCamera";
            }
        }
        cam.gameObject.SetActive(true);
        cam.enabled = true;

        UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
        if (camData != null)
            camData.renderPostProcessing = true;

        Transform camTransform = cam.transform;
        Vector3 forwardFlat;
        if (snapToBed)
        {
            Transform bed = ResolveBedTransform();
            camTransform.position = GetBedEyePosition(bed);
            forwardFlat = bed != null ? bed.forward : camTransform.forward;
        }
        else
        {
            forwardFlat = camTransform.forward;
        }

        forwardFlat.y = 0f;
        if (forwardFlat.sqrMagnitude < 0.001f)
            forwardFlat = Vector3.forward;
        baseLookRotation = Quaternion.LookRotation(forwardFlat.normalized, Vector3.up);
        camTransform.rotation = baseLookRotation * Quaternion.Euler(-45f, 0f, 0f);

        CreateEyelidUI();
        CreateBlurVolume();

        // Keep the opening plain and calm: disable horror volume and flickering lights until the outage.
        if (horrorVolume == null)
        {
            GameObject hv = GameObject.Find("Global Volume (Horror)");
            if (hv != null) horrorVolume = hv.GetComponent<Volume>();
        }
        if (horrorVolume != null)
            horrorVolume.weight = 0f;

        pausedFlickers = FindObjectsByType<FlickeringLight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pausedFlickers.Length; i++)
        {
            if (pausedFlickers[i] != null)
                pausedFlickers[i].enabled = false;
        }

        SetEyelids(0f); // 0 = closed, 1 = open
        SetBlur(1f);    // 1 = blurry, 0 = sharp

        StartHospitalMonitor();

        // Wait until any active loading screen finishes hiding, plus a couple of frames for scene-load hitches.
        while (LoadingScreenManager.Instance != null
               && (LoadingScreenManager.Instance.IsLoading
                   || (LoadingScreenManager.Instance.m_LoadingScreenObject != null
                       && LoadingScreenManager.Instance.m_LoadingScreenObject.activeInHierarchy)))
        {
            yield return null;
        }
        yield return null;
        yield return null;

        yield return WaitClamped(initialBlackWait);

        // 1. First squint open (eyes half-open, vision very blurry)
        yield return AnimateEyelids(0f, 0.35f, firstSquintDuration);
        yield return WaitClamped(0.25f);

        // 2. Quick blink shut
        yield return AnimateEyelids(0.35f, 0.05f, blinkCloseDuration);

        // 3. Open eyes fully while blur begins clearing
        StartCoroutine(AnimateBlur(1f, 0f, blurClearDuration));
        yield return AnimateEyelids(0.05f, 1f, fullOpenDuration);

        // 4. Slowly lower gaze from ceiling to room level
        yield return RotateCameraTo(camTransform, baseLookRotation * Quaternion.Euler(-5f, 0f, 0f), 1.4f);

        // 5. Look around the room and notice NPCs laying in the room
        if (allowMouseLook)
        {
            float elapsed = 0f;
            float totalLookTime = Mathf.Max(3f, (npcLookTargets != null ? npcLookTargets.Length : 2) * (lookHoldTime + 1f));
            while (elapsed < totalLookTime)
            {
                elapsed += Mathf.Min(Time.deltaTime, 0.05f);
                ApplyMouseLook(camTransform);
                yield return null;
            }
        }
        else if (npcLookTargets != null && npcLookTargets.Length > 0)
        {
            for (int i = 0; i < npcLookTargets.Length; i++)
            {
                Transform target = npcLookTargets[i];
                if (target == null)
                    continue;

                Vector3 dir = (target.position - camTransform.position).normalized;
                if (dir.sqrMagnitude > 0.001f)
                {
                    Quaternion lookRot = Quaternion.LookRotation(dir, Vector3.up);
                    yield return RotateCameraTo(camTransform, lookRot, 1f / Mathf.Max(0.1f, lookAroundSpeed));
                    yield return WaitClamped(lookHoldTime);
                }
            }
        }
        else
        {
            // Default look-around sweep until NPC targets are assigned.
            yield return RotateCameraTo(camTransform, baseLookRotation * Quaternion.Euler(0f, -45f, 0f), 1.2f);
            yield return WaitClamped(lookHoldTime);
            yield return RotateCameraTo(camTransform, baseLookRotation * Quaternion.Euler(0f, 45f, 0f), 1.5f);
            yield return WaitClamped(lookHoldTime);
            yield return RotateCameraTo(camTransform, baseLookRotation, 1.0f);
        }

        if (playDialogueAfterLookAround && dialogueLines != null && dialogueLines.Length > 0)
            yield return RunDialogueSequence(camTransform);

        if (playPowerOutageAfterDialogue)
            yield return TriggerPowerOutage(camTransform);

        CleanupEffects();

        if (enablePlayerAfterIntro && disabledPlayerObject != null)
        {
            Vector3 spawnPos = camTransform.position;
            if (Physics.Raycast(spawnPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point + Vector3.up * 0.05f;

            disabledPlayerObject.transform.position = spawnPos;
            disabledPlayerObject.transform.rotation = baseLookRotation;
            disabledPlayerObject.SetActive(true);
        }

        IsPlaying = false;
        onIntroComplete?.Invoke();
        OnIntroFinished?.Invoke();
    }

    private Transform ResolveBedTransform()
    {
        if (bedTransform != null)
            return bedTransform;

        GameObject[] allObjects = FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Transform best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < allObjects.Length; i++)
        {
            GameObject go = allObjects[i];
            if (!string.Equals(go.name, bedObjectName, StringComparison.Ordinal))
                continue;

            float posDist = Vector3.SqrMagnitude(go.transform.position - fallbackBedPosition);
            Renderer rend = go.GetComponentInChildren<Renderer>();
            float boundsDist = rend != null ? Vector3.SqrMagnitude(rend.bounds.center - fallbackBedPosition) : posDist;
            float dist = Mathf.Min(posDist, boundsDist);

            if (dist < bestDist)
            {
                bestDist = dist;
                best = go.transform;
            }
        }

        return best;
    }

    private Vector3 GetBedEyePosition(Transform bed)
    {
        if (bed == null)
            return fallbackBedPosition + bedEyeOffset;

        Renderer rend = bed.GetComponentInChildren<Renderer>();
        Vector3 anchor = rend != null ? rend.bounds.center : bed.position;
        return anchor + bed.TransformDirection(bedEyeOffset);
    }

    private void ApplyMouseLook(Transform camTransform)
    {
        yawOffset = Mathf.Clamp(yawOffset + Input.GetAxis("Mouse X") * mouseSensitivity, -75f, 75f);
        pitchOffset = Mathf.Clamp(pitchOffset - Input.GetAxis("Mouse Y") * mouseSensitivity, -50f, 35f);
        camTransform.rotation = baseLookRotation * Quaternion.Euler(pitchOffset, yawOffset, 0f);
    }

    private IEnumerator WaitClamped(float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            yield return null;
        }
    }

    private IEnumerator RotateCameraTo(Transform camTransform, Quaternion targetRot, float duration)
    {
        Quaternion startRot = camTransform.rotation;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            camTransform.rotation = Quaternion.Slerp(startRot, targetRot, t);
            yield return null;
        }
        camTransform.rotation = targetRot;
    }

    private IEnumerator RunDialogueSequence(Transform camTransform)
    {
        if (momTarget == null)
        {
            GameObject momObj = GameObject.Find("Mom");
            if (momObj != null) momTarget = momObj.transform;
        }
        if (doctorTarget == null)
        {
            GameObject doctorObj = GameObject.Find("Doctor");
            if (doctorObj != null) doctorTarget = doctorObj.transform;
        }

        CreateDialogueUI();
        dialogueBox.SetActive(true);

        Coroutine turnRoutine = null;
        for (int i = 0; i < dialogueLines.Length; i++)
        {
            DialogueLine line = dialogueLines[i];
            currentDialogueSpeaker = line.speaker;
            UpdateSpeakerLabel(line.speaker);

            if (turnRoutine != null)
                StopCoroutine(turnRoutine);
            Quaternion targetRot = GetSpeakerLookRotation(camTransform, line.speaker);
            turnRoutine = StartCoroutine(RotateCameraTo(camTransform, targetRot, speakerTurnDuration));

            yield return TypeAndWaitForLine(line.text);
        }

        if (turnRoutine != null)
            StopCoroutine(turnRoutine);

        dialogueBox.SetActive(false);
    }

    private IEnumerator TriggerPowerOutage(Transform camTransform)
    {
        yield return WaitClamped(powerOutageDelay);

        if (powerOutSound != null)
            AudioSource.PlayClipAtPoint(powerOutSound, camTransform.position);

        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        float[] originalIntensities = new float[sceneLights.Length];
        for (int i = 0; i < sceneLights.Length; i++)
            originalIntensities[i] = sceneLights[i].intensity;

        // Quick power flicker before cutting out completely.
        SetLightsMultiplier(sceneLights, originalIntensities, 0.15f);
        yield return WaitClamped(0.08f);
        SetLightsMultiplier(sceneLights, originalIntensities, 0.75f);
        yield return WaitClamped(0.07f);
        SetLightsMultiplier(sceneLights, originalIntensities, 0f);

        // Activate horror visuals & sound right as the power cuts out.
        if (horrorVolume != null)
            horrorVolume.weight = 1f;

        if (stopMonitorOnPowerOutage)
            StopHospitalMonitor(playPowerDownCue: true);

        OnPowerOutage?.Invoke();

        if (pausedFlickers != null)
        {
            for (int i = 0; i < pausedFlickers.Length; i++)
            {
                if (pausedFlickers[i] != null)
                    pausedFlickers[i].enabled = true;
            }
        }

        RenderSettings.ambientLight = new Color(0.10f, 0.11f, 0.15f, 1f);
        RenderSettings.ambientIntensity = 0.45f;

        if (fadeOverlay != null)
        {
            Color c = fadeOverlay.color;
            c.a = blackoutOverlayAlpha;
            fadeOverlay.color = c;
        }

        // Startled camera shake as the power cuts out.
        Vector3 basePos = camTransform.position;
        Quaternion baseRot = camTransform.rotation;
        float elapsed = 0f;
        while (elapsed < powerOutageShakeDuration)
        {
            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float progress = Mathf.Clamp01(elapsed / powerOutageShakeDuration);
            float damper = 1f - progress;

            float sx = (Mathf.PerlinNoise(Time.time * 28f, 0f) - 0.5f) * 2f;
            float sy = (Mathf.PerlinNoise(0f, Time.time * 28f) - 0.5f) * 2f;
            float sz = (Mathf.PerlinNoise(Time.time * 24f, 10f) - 0.5f) * 2f;

            camTransform.position = basePos + new Vector3(sx, sy, sz) * (shakePositionAmount * damper);
            camTransform.rotation = baseRot * Quaternion.Euler(
                sy * shakeRotationAmount * damper,
                sx * shakeRotationAmount * damper,
                sz * shakeRotationAmount * 0.8f * damper);

            yield return null;
        }

        camTransform.position = basePos;
        camTransform.rotation = baseRot;

        // Make Mom and the Doctor vanish during the blackout.
        if (momTarget != null)
            momTarget.gameObject.SetActive(false);
        if (doctorTarget != null)
            doctorTarget.gameObject.SetActive(false);

        // Hold briefly in the dark, then ease the overlay back so the dark room is visible.
        yield return WaitClamped(0.75f);
        if (fadeOverlay != null)
        {
            float fadeElapsed = 0f;
            float fadeTime = 0.5f;
            while (fadeElapsed < fadeTime)
            {
                fadeElapsed += Mathf.Min(Time.deltaTime, 0.05f);
                Color c = fadeOverlay.color;
                c.a = Mathf.Lerp(blackoutOverlayAlpha, 0f, Mathf.Clamp01(fadeElapsed / fadeTime));
                fadeOverlay.color = c;
                yield return null;
            }
        }

        // Camera jumps out of bed.
        Vector3 standPos = basePos + baseLookRotation * jumpOutOffset;
        float hopElapsed = 0f;
        while (hopElapsed < jumpOutDuration)
        {
            hopElapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float t = Mathf.Clamp01(hopElapsed / jumpOutDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            Vector3 p = Vector3.Lerp(basePos, standPos, smooth);
            p.y += Mathf.Sin(t * Mathf.PI) * 0.28f;
            camTransform.position = p;
            yield return null;
        }
        camTransform.position = standPos;

        // Look left and right in panic, then talk to himself.
        if (postOutageMonologue != null && postOutageMonologue.Length > 0)
        {
            CreateDialogueUI();
            dialogueBox.SetActive(true);

            for (int i = 0; i < postOutageMonologue.Length; i++)
            {
                DialogueLine line = postOutageMonologue[i];
                currentDialogueSpeaker = line.speaker;
                UpdateSpeakerLabel(line.speaker);

                float yaw = i == 0 ? -35f : (i == 1 ? 38f : 0f);
                Quaternion lookRot = baseLookRotation * Quaternion.Euler(0f, yaw, 0f);
                Coroutine turn = StartCoroutine(RotateCameraTo(camTransform, lookRot, 0.45f));
                yield return TypeAndWaitForLine(line.text);
                if (turn != null) StopCoroutine(turn);
            }

            dialogueBox.SetActive(false);
        }
    }

    private static void SetLightsMultiplier(Light[] lights, float[] originalIntensities, float multiplier)
    {
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null)
                lights[i].intensity = originalIntensities[i] * multiplier;
        }
    }

    private Quaternion GetSpeakerLookRotation(Transform camTransform, Speaker speaker)
    {
        Transform target = null;
        float fallbackYaw = 0f;

        switch (speaker)
        {
            case Speaker.Mom:
                target = momTarget;
                fallbackYaw = 35f; // Mom is on the right side of the bed
                break;
            case Speaker.Doctor:
                target = doctorTarget;
                fallbackYaw = -35f; // Doctor is on the left side of the bed
                break;
            case Speaker.You:
                return baseLookRotation * Quaternion.Euler(-4f, 0f, 0f);
        }

        if (target != null)
        {
            Vector3 lookPoint = target.position + Vector3.up * npcFaceHeight;
            Vector3 dir = lookPoint - camTransform.position;
            if (dir.sqrMagnitude > 0.001f)
                return Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        return baseLookRotation * Quaternion.Euler(-4f, fallbackYaw, 0f);
    }

    private void UpdateSpeakerLabel(Speaker speaker)
    {
        if (speakerLabel == null)
            return;

        Color accent;
        switch (speaker)
        {
            case Speaker.Mom:
                speakerLabel.text = "Mom";
                accent = new Color(0.95f, 0.58f, 0.70f, 1f);
                break;
            case Speaker.Doctor:
                speakerLabel.text = "Doctor";
                accent = new Color(0.48f, 0.80f, 0.98f, 1f);
                break;
            default:
                speakerLabel.text = "You";
                accent = new Color(0.96f, 0.86f, 0.56f, 1f);
                break;
        }

        speakerLabel.color = accent;
        if (speakerAccentBar != null)
            speakerAccentBar.color = accent;
    }

    private IEnumerator TypeAndWaitForLine(string fullText)
    {
        dialogueText.text = "";
        continueHint.enabled = false;

        float charDelay = 1f / Mathf.Max(1f, typewriterSpeed);
        int visibleChars = 0;
        float timer = 0f;

        // Wait one frame so the key press from the previous line doesn't skip this one.
        yield return null;

        while (visibleChars < fullText.Length)
        {
            if (AdvancePressed())
            {
                dialogueText.text = fullText;
                visibleChars = fullText.Length;
                yield return null;
                break;
            }

            timer += Mathf.Min(Time.deltaTime, 0.05f);
            while (timer >= charDelay && visibleChars < fullText.Length)
            {
                timer -= charDelay;
                char nextChar = fullText[visibleChars];
                visibleChars++;
                dialogueText.text = fullText.Substring(0, visibleChars);
                PlayDialogueVoiceBlip(nextChar, currentDialogueSpeaker);
            }

            yield return null;
        }

        continueHint.enabled = true;
        while (!AdvancePressed())
            yield return null;
    }

    private static bool AdvancePressed()
    {
        return Input.GetKeyDown(KeyCode.Space)
            || Input.GetKeyDown(KeyCode.Return)
            || Input.GetKeyDown(KeyCode.KeypadEnter)
            || Input.GetKeyDown(KeyCode.E)
            || Input.GetMouseButtonDown(0);
    }

    private void CreateDialogueUI()
    {
        if (dialogueBox != null || overlayCanvas == null)
            return;

        CanvasScaler scaler = overlayCanvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Sprite roundedPanel = CreateRoundedRectSprite(64, 18);
        Sprite roundedPill = CreateRoundedRectSprite(48, 14);

        // Outer border frame
        dialogueBox = new GameObject("DialogueBox");
        dialogueBox.transform.SetParent(overlayCanvas.transform, false);

        Image borderImg = dialogueBox.AddComponent<Image>();
        borderImg.sprite = roundedPanel;
        borderImg.type = Image.Type.Sliced;
        borderImg.color = new Color(0.42f, 0.50f, 0.65f, 0.50f);
        borderImg.raycastTarget = false;

        RectTransform boxRt = borderImg.rectTransform;
        boxRt.anchorMin = new Vector2(0.5f, 0f);
        boxRt.anchorMax = new Vector2(0.5f, 0f);
        boxRt.pivot = new Vector2(0.5f, 0f);
        boxRt.anchoredPosition = new Vector2(0f, 44f);
        boxRt.sizeDelta = new Vector2(1140f, 185f);

        // Inner dark translucent fill
        GameObject fillObj = new GameObject("DialogueFill");
        fillObj.transform.SetParent(dialogueBox.transform, false);
        Image bg = fillObj.AddComponent<Image>();
        bg.sprite = roundedPanel;
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.05f, 0.06f, 0.09f, 0.92f);
        bg.raycastTarget = false;
        RectTransform fillRt = bg.rectTransform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);

        // Floating speaker name pill perched on the top-left edge
        GameObject pillObj = new GameObject("SpeakerPill");
        pillObj.transform.SetParent(dialogueBox.transform, false);
        speakerPillBg = pillObj.AddComponent<Image>();
        speakerPillBg.sprite = roundedPill;
        speakerPillBg.type = Image.Type.Sliced;
        speakerPillBg.color = new Color(0.10f, 0.12f, 0.18f, 0.98f);
        speakerPillBg.raycastTarget = false;

        RectTransform pillRt = speakerPillBg.rectTransform;
        pillRt.anchorMin = new Vector2(0f, 1f);
        pillRt.anchorMax = new Vector2(0f, 1f);
        pillRt.pivot = new Vector2(0f, 0.5f);
        pillRt.anchoredPosition = new Vector2(28f, 0f);
        pillRt.sizeDelta = new Vector2(190f, 44f);

        // Colored accent bar inside the left side of the speaker pill
        GameObject barObj = new GameObject("SpeakerAccent");
        barObj.transform.SetParent(pillObj.transform, false);
        speakerAccentBar = barObj.AddComponent<Image>();
        speakerAccentBar.color = Color.white;
        speakerAccentBar.raycastTarget = false;
        RectTransform barRt = speakerAccentBar.rectTransform;
        barRt.anchorMin = new Vector2(0f, 0.2f);
        barRt.anchorMax = new Vector2(0f, 0.8f);
        barRt.pivot = new Vector2(0f, 0.5f);
        barRt.anchoredPosition = new Vector2(12f, 0f);
        barRt.sizeDelta = new Vector2(5f, 0f);

        GameObject nameObj = new GameObject("SpeakerName");
        nameObj.transform.SetParent(pillObj.transform, false);
        speakerLabel = nameObj.AddComponent<TextMeshProUGUI>();
        speakerLabel.fontSize = 24f;
        speakerLabel.fontStyle = FontStyles.Bold;
        speakerLabel.alignment = TextAlignmentOptions.Left;
        speakerLabel.raycastTarget = false;

        RectTransform nameRt = speakerLabel.rectTransform;
        nameRt.anchorMin = Vector2.zero;
        nameRt.anchorMax = Vector2.one;
        nameRt.offsetMin = new Vector2(26f, 0f);
        nameRt.offsetMax = new Vector2(-12f, 0f);

        // Main dialogue text
        GameObject textObj = new GameObject("DialogueText");
        textObj.transform.SetParent(dialogueBox.transform, false);
        dialogueText = textObj.AddComponent<TextMeshProUGUI>();
        dialogueText.fontSize = 26f;
        dialogueText.lineSpacing = 6f;
        dialogueText.color = new Color(0.94f, 0.95f, 0.98f, 1f);
        dialogueText.alignment = TextAlignmentOptions.TopLeft;
        dialogueText.textWrappingMode = TextWrappingModes.Normal;
        dialogueText.raycastTarget = false;

        RectTransform textRt = dialogueText.rectTransform;
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(36f, 38f);
        textRt.offsetMax = new Vector2(-36f, -34f);

        // Continue hint at bottom-right
        GameObject hintObj = new GameObject("ContinueHint");
        hintObj.transform.SetParent(dialogueBox.transform, false);
        continueHint = hintObj.AddComponent<TextMeshProUGUI>();
        continueHint.text = "Space / Click to continue";
        continueHint.fontSize = 17f;
        continueHint.fontStyle = FontStyles.Italic;
        continueHint.color = new Color(0.68f, 0.74f, 0.84f, 0.85f);
        continueHint.alignment = TextAlignmentOptions.Right;
        continueHint.raycastTarget = false;

        RectTransform hintRt = continueHint.rectTransform;
        hintRt.anchorMin = new Vector2(1f, 0f);
        hintRt.anchorMax = new Vector2(1f, 0f);
        hintRt.pivot = new Vector2(1f, 0f);
        hintRt.anchoredPosition = new Vector2(-28f, 14f);
        hintRt.sizeDelta = new Vector2(320f, 24f);

        dialogueBox.SetActive(false);
    }

    private static Sprite CreateRoundedRectSprite(int size, int radius)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dx = x < radius ? radius - x : (x >= size - radius ? x - (size - radius - 1) : 0);
                int dy = y < radius ? radius - y : (y >= size - radius ? y - (size - radius - 1) : 0);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = (dx == 0 || dy == 0) ? 1f : Mathf.Clamp01(radius + 0.5f - dist);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        Vector4 border = new Vector4(radius, radius, radius, radius);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    private void CreateEyelidUI()
    {
        GameObject canvasObj = new GameObject("WakeUpEyelidsCanvas");
        overlayCanvas = canvasObj.AddComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 500;

        fadeOverlay = CreatePanel("FadeOverlay", canvasObj.transform, new Color(0f, 0f, 0f, 1f));
        topEyelid = CreatePanel("TopEyelid", canvasObj.transform, Color.black).rectTransform;
        bottomEyelid = CreatePanel("BottomEyelid", canvasObj.transform, Color.black).rectTransform;

        topEyelid.anchorMin = new Vector2(0f, 0.5f);
        topEyelid.anchorMax = new Vector2(1f, 1f);
        topEyelid.pivot = new Vector2(0.5f, 1f);

        bottomEyelid.anchorMin = new Vector2(0f, 0f);
        bottomEyelid.anchorMax = new Vector2(1f, 0.5f);
        bottomEyelid.pivot = new Vector2(0.5f, 0f);
    }

    private Image CreatePanel(string objName, Transform parent, Color color)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        Image img = obj.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;

        RectTransform rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return img;
    }

    private void SetEyelids(float openAmount)
    {
        openAmount = Mathf.Clamp01(openAmount);
        float halfHeight = Screen.height * 0.55f;
        float offset = halfHeight * openAmount;

        if (topEyelid != null)
            topEyelid.anchoredPosition = new Vector2(0f, offset);
        if (bottomEyelid != null)
            bottomEyelid.anchoredPosition = new Vector2(0f, -offset);
        if (fadeOverlay != null)
        {
            Color c = fadeOverlay.color;
            c.a = Mathf.Lerp(0.85f, 0f, openAmount);
            fadeOverlay.color = c;
        }
    }

    private IEnumerator AnimateEyelids(float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            SetEyelids(Mathf.Lerp(from, to, t));
            yield return null;
        }
        SetEyelids(to);
    }

    private void CreateBlurVolume()
    {
        GameObject volObj = new GameObject("WakeUpBlurVolume");
        blurVolume = volObj.AddComponent<Volume>();
        blurVolume.isGlobal = true;
        blurVolume.priority = 100f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        depthOfField = profile.Add<DepthOfField>(true);
        depthOfField.mode.Override(DepthOfFieldMode.Gaussian);
        depthOfField.gaussianStart.Override(0f);
        depthOfField.gaussianEnd.Override(startBlurEndDistance);
        depthOfField.gaussianMaxRadius.Override(startBlurMaxRadius);
        blurVolume.profile = profile;
    }

    private void SetBlur(float blurAmount)
    {
        if (depthOfField == null)
            return;

        blurAmount = Mathf.Clamp01(blurAmount);
        depthOfField.gaussianEnd.value = Mathf.Lerp(40f, startBlurEndDistance, blurAmount);
        depthOfField.gaussianMaxRadius.value = Mathf.Lerp(0f, startBlurMaxRadius, blurAmount);
    }

    private IEnumerator AnimateBlur(float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            SetBlur(Mathf.Lerp(from, to, t));
            yield return null;
        }
        SetBlur(to);
    }

    private void StartHospitalMonitor()
    {
        if (!playHospitalMonitorBeep || monitorBeepCoroutine != null)
            return;

        if (monitorAudioSource == null)
        {
            monitorAudioSource = gameObject.AddComponent<AudioSource>();
            monitorAudioSource.playOnAwake = false;
            monitorAudioSource.loop = false;
            monitorAudioSource.spatialBlend = 0f;
            monitorAudioSource.ignoreListenerPause = false;
        }

        monitorBeepCoroutine = StartCoroutine(HospitalMonitorLoop());
    }

    private void StopHospitalMonitor(bool playPowerDownCue)
    {
        if (monitorBeepCoroutine != null)
        {
            StopCoroutine(monitorBeepCoroutine);
            monitorBeepCoroutine = null;
        }

        if (monitorAudioSource != null)
        {
            monitorAudioSource.Stop();
            if (playPowerDownCue)
            {
                if (generatedMonitorPowerDownClip == null)
                    generatedMonitorPowerDownClip = CreateMonitorPowerDownClip();
                if (generatedMonitorPowerDownClip != null)
                    monitorAudioSource.PlayOneShot(generatedMonitorPowerDownClip, monitorBeepVolume * 0.85f);
            }
        }
    }

    private IEnumerator HospitalMonitorLoop()
    {
        if (monitorBeepClip == null && generatedMonitorClip == null)
            generatedMonitorClip = CreateMonitorBeepClip();

        AudioClip clip = monitorBeepClip != null ? monitorBeepClip : generatedMonitorClip;
        // Brief pause before first steady ECG beep inside dark/waking moment.
        yield return WaitClamped(0.35f);

        while (IsPlaying)
        {
            if (monitorAudioSource != null && clip != null)
                monitorAudioSource.PlayOneShot(clip, monitorBeepVolume);

            yield return WaitClamped(Mathf.Max(0.35f, monitorBeepInterval));
        }
    }

    private void EnsureDialogueVoicePool()
    {
        if (voicePool[0] != null)
            return;

        for (int i = 0; i < voicePool.Length; i++)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.volume = dialogueVoiceVolume;
            voicePool[i] = src;
        }

        if (customDialogueBlip == null && generatedVoiceBlips == null)
            generatedVoiceBlips = CreateVoiceBlipSet();
    }

    private void PlayDialogueVoiceBlip(char character, Speaker speaker)
    {
        if (!playDialogueVoiceBlips || !char.IsLetterOrDigit(character))
            return;

        float now = Time.unscaledTime;
        if (now < nextAllowedVoiceTime)
            return;
        nextAllowedVoiceTime = now + Mathf.Max(0.02f, minVoiceBlipInterval);

        EnsureDialogueVoicePool();

        AudioClip clip;
        if (customDialogueBlip != null)
        {
            clip = customDialogueBlip;
        }
        else if (generatedVoiceBlips != null && generatedVoiceBlips.Length > 0)
        {
            int idx = Mathf.Abs(character) % generatedVoiceBlips.Length;
            clip = generatedVoiceBlips[idx];
        }
        else
        {
            return;
        }

        float basePitch = speaker == Speaker.Mom
            ? momVoicePitch
            : (speaker == Speaker.Doctor ? doctorVoicePitch : youVoicePitch);

        // Animal Crossing-style per-letter inflection based on character index + light organic jitter.
        float letterStep = ((Mathf.Abs(char.ToUpperInvariant(character) - 'A') % 7) - 3) * 0.032f;
        float jitter = UnityEngine.Random.Range(-0.035f, 0.035f);

        AudioSource src = voicePool[voicePoolIndex];
        voicePoolIndex = (voicePoolIndex + 1) % voicePool.Length;

        if (src != null)
        {
            src.Stop();
            src.clip = clip;
            src.volume = dialogueVoiceVolume;
            src.pitch = Mathf.Clamp(basePitch + letterStep + jitter, 0.55f, 1.85f);
            src.Play();
        }
    }

    private static AudioClip CreateMonitorBeepClip()
    {
        const int sampleRate = 44100;
        const float duration = 0.115f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        const float freq = 784f; // Classic hospital ECG G5 tone
        int attackSamples = Mathf.RoundToInt(sampleRate * 0.008f);
        int releaseSamples = Mathf.RoundToInt(sampleRate * 0.028f);

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float env = 1f;
            if (i < attackSamples)
                env = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / attackSamples);
            else if (i > samples - releaseSamples)
                env = 0.5f + 0.5f * Mathf.Cos(Mathf.PI * (i - (samples - releaseSamples)) / releaseSamples);

            float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.92f +
                         Mathf.Sin(4f * Mathf.PI * freq * t) * 0.08f;
            data[i] = wave * env * 0.65f;
        }

        AudioClip clip = AudioClip.Create("HospitalMonitorBeep", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateMonitorPowerDownClip()
    {
        const int sampleRate = 44100;
        const float duration = 0.34f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        float phase = 0f;
        for (int i = 0; i < samples; i++)
        {
            float n = (float)i / samples;
            float freq = Mathf.Lerp(740f, 150f, n * n);
            phase += 2f * Mathf.PI * freq / sampleRate;
            float env = Mathf.Sin(Mathf.Min(1f, n * 16f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - n, 1.4f);
            data[i] = Mathf.Sin(phase) * env * 0.55f;
        }

        AudioClip clip = AudioClip.Create("HospitalMonitorPowerOff", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip[] CreateVoiceBlipSet()
    {
        // Four soft syllabic vowel/consonant contours for warm Animalese-style speech blips.
        float[] startMult = { 0.96f, 1.05f, 1.00f, 0.92f };
        float[] endMult = { 1.08f, 0.95f, 1.03f, 1.06f };
        const int sampleRate = 44100;
        const float duration = 0.048f;
        int samples = Mathf.RoundToInt(sampleRate * duration);

        AudioClip[] clips = new AudioClip[startMult.Length];
        for (int v = 0; v < startMult.Length; v++)
        {
            float[] data = new float[samples];
            float phase = 0f;
            const float baseFreq = 320f;

            for (int i = 0; i < samples; i++)
            {
                float n = (float)i / samples;
                float freq = baseFreq * Mathf.Lerp(startMult[v], endMult[v], n);
                phase += 2f * Mathf.PI * freq / sampleRate;

                // Soft vocal chord + subtle formant harmonics
                float tone = Mathf.Sin(phase) * 0.65f +
                             Mathf.Sin(phase * 2f) * 0.24f +
                             Mathf.Sin(phase * 3f) * 0.11f;

                float attack = Mathf.Clamp01(n / 0.14f);
                float decay = Mathf.Pow(1f - n, 0.75f);
                data[i] = tone * attack * decay * 0.60f;
            }

            AudioClip clip = AudioClip.Create("DialogueVoiceBlip_" + v, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            clips[v] = clip;
        }

        return clips;
    }

    private void CleanupEffects()
    {
        StopHospitalMonitor(playPowerDownCue: false);
        if (overlayCanvas != null)
            Destroy(overlayCanvas.gameObject);
        if (blurVolume != null)
            Destroy(blurVolume.gameObject);
    }

    private void OnDestroy()
    {
        CleanupEffects();
    }
}
