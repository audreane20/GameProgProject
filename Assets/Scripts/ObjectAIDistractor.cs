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

    private float lastNoiseTime = -999f;

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.relativeVelocity.magnitude < minImpactSpeed) return;
        if (Time.time - lastNoiseTime < noiseCooldown) return;
        if (collision.collider.CompareTag("Player")) return;

        lastNoiseTime = Time.time;
        Vector3 point = collision.GetContact(0).point;

        if (impactSound != null)
            AudioSource.PlayClipAtPoint(impactSound, point, impactVolume);

        // Direct hit on the monster: stun it.
        MonsterAI hitMonster = collision.collider.GetComponentInParent<MonsterAI>();
        if (hitMonster != null)
        {
            Debug.Log("Stunned monster for " + stunDuration + " seconds");
            hitMonster.Stunned(stunDuration);
            return;
        }

        // Hit anything else: the noise draws the monster if it's close enough.
        MonsterAI monster = FindAnyObjectByType<MonsterAI>();
        if (monster == null) return;

        if (Vector3.Distance(monster.transform.position, point) <= noiseRadius)
            monster.InvestigateObject(point);
    }
}