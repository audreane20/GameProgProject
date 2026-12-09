using UnityEngine;

public class ObjectAIDistractor : MonoBehaviour
{
    private MonsterAI monsterAI;
    [Header("Stun Settings")]
    public float stunDuration = 10f;

    private void OnCollisionEnter(Collision collision)
    {
        monsterAI = FindAnyObjectByType<MonsterAI>();

        if (collision.gameObject.CompareTag("Wall") || collision.gameObject.CompareTag("Floor")) {
            monsterAI.InvestigateObject(collision.GetContact(0).point);
        } else if (collision.gameObject.CompareTag("Enemy")) {
            Debug.Log("Stunned monster for " + stunDuration + " seconds");
            monsterAI.Stunned(stunDuration);
        }
    }
}