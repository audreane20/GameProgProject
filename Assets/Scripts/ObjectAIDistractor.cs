using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ObjectAIDistractor : MonoBehaviour
{
    [Header("Stun Settings")]
    public float stunDuration = 10f;

    [Header("Noise Settings")]
    [Tooltip("Impacts slower than this are ignored (gentle drops, rolling).")]
    public float minImpactSpeed = 2f;

    [Tooltip("The monster only hears impacts within this distance.")]
    public float noiseRadius = 15f;

    [Tooltip("Seconds before this object can make another noise.")]
    public float noiseCooldown = 1f;

    public AudioClip impactSound;
    [Range(0f, 1f)] public float impactVolume = 0.8f;

    private static AudioClip fallbackImpactClip;
    private float lastNoiseTime = -999f;

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.relativeVelocity.magnitude < minImpactSpeed) return;
        if (collision.collider.CompareTag("Player") ||
            collision.collider.GetComponentInParent<ChildPlayerController>() != null)
        {
            return;
        }

        Vector3 point = collision.GetContact(0).point;

        // Direct hit on the monster stuns immediately even if the object glanced off a wall right before.
        MonsterAI hitMonster = collision.collider.GetComponentInParent<MonsterAI>();
        if (hitMonster != null)
        {
            lastNoiseTime = Time.time;
            AudioClip stunClip = impactSound != null ? impactSound : GetOrCreateFallbackImpactClip();
            if (stunClip != null)
                AudioSource.PlayClipAtPoint(stunClip, point, impactVolume);

            Debug.Log("Stunned monster for " + stunDuration + " seconds");
            hitMonster.Stunned(stunDuration);
            return;
        }

        if (Time.time - lastNoiseTime < noiseCooldown) return;
        lastNoiseTime = Time.time;

        AudioClip clip = impactSound != null ? impactSound : GetOrCreateFallbackImpactClip();
        if (clip != null)
            AudioSource.PlayClipAtPoint(clip, point, impactVolume);

        // Hit anything else: the noise draws the monster if it's close enough.
        MonsterAI monster = FindAnyObjectByType<MonsterAI>();
        if (monster == null) return;

        if (Vector3.Distance(monster.transform.position, point) <= noiseRadius)
            monster.InvestigateObject(point);
    }

    private static AudioClip GetOrCreateFallbackImpactClip()
    {
        if (fallbackImpactClip != null)
            return fallbackImpactClip;

        const int sampleRate = 22050;
        const float duration = 0.22f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[samples];

        uint rng = 0x39A17C2Du;
        for (int i = 0; i < samples; i++)
        {
            float n = (float)i / samples;
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng >> 16) / 32768f) - 1f;
            float thud = Mathf.Sin(2f * Mathf.PI * 115f * i / sampleRate) * Mathf.Exp(-n * 18f);
            float clatter = noise * Mathf.Exp(-n * 12f) * 0.45f;
            data[i] = (thud * 0.65f + clatter) * 0.8f;
        }

        fallbackImpactClip = AudioClip.Create("ThrownObjectImpact", samples, 1, sampleRate, false);
        fallbackImpactClip.SetData(data, 0);
        return fallbackImpactClip;
    }
}