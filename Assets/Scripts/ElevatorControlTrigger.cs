using UnityEngine;

/// <summary>
/// Exterior call button zone for a specific floor of a <see cref="HospitalElevator"/>.
/// </summary>
public class ElevatorControlTrigger : MonoBehaviour
{
    [SerializeField] private HospitalElevator elevator;
    [SerializeField, Range(1, 2)] private int floorNumber = 1;
    [SerializeField] private float interactDistance = 2.1f;
    [SerializeField] private float floorHeightTolerance = 1.25f;

    public int FloorNumber => floorNumber;

    private void OnEnable()
    {
        if (elevator == null)
            elevator = GetComponentInParent<HospitalElevator>();

        if (elevator != null)
            elevator.RegisterTrigger(this);
    }

    private void OnDisable()
    {
        if (elevator != null)
            elevator.UnregisterTrigger(this);
    }

    /// <summary>
    /// Returns horizontal distance to the button if the player is on the matching floor,
    /// within range, and has unobstructed line-of-sight; otherwise <see cref="float.MaxValue"/>.
    /// </summary>
    public float GetDistanceIfUsable(Transform player)
    {
        if (player == null)
            return float.MaxValue;

        if (Mathf.Abs(player.position.y + 0.5f - transform.position.y) > floorHeightTolerance)
            return float.MaxValue;

        // Player must be on the front landing side of the call panel, not behind the shaft.
        Vector3 localPlayer = transform.InverseTransformPoint(player.position);
        if (localPlayer.z > 0.25f)
            return float.MaxValue;

        Vector3 flatDelta = transform.position - player.position;
        flatDelta.y = 0f;
        float dist = flatDelta.magnitude;
        if (dist > interactDistance)
            return float.MaxValue;

        int mask = ~(1 << player.gameObject.layer);
        Vector3 eyeOrigin = player.position + Vector3.up * 0.75f;
        if (Physics.Linecast(eyeOrigin, transform.position, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
        {
            Transform ht = hit.transform;
            if (ht != transform && !ht.IsChildOf(transform) && !ht.IsChildOf(player) && ht != player)
                return float.MaxValue;
        }

        return dist;
    }
}
