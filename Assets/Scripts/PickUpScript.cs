using System.Collections.Generic;
using UnityEngine;

public class PickUpScript : MonoBehaviour
{
    public GameObject player;
    public Transform holdPos;
    public float throwForce = 500f;
    public float pickUpRange = 5f;
    [SerializeField] private float rotationSensitivity = 1f;
    [SerializeField] private bool showPrompts = true;
    [SerializeField] private bool autoAddDistractorIfMissing = true;

    private GameObject heldObj;
    private Rigidbody heldObjRb;
    private Collider[] heldColliders = System.Array.Empty<Collider>();
    private Collider[] playerColliders = System.Array.Empty<Collider>();
    private readonly List<(Transform tf, int layer)> savedLayers = new List<(Transform, int)>();
    private CollisionDetectionMode savedCollisionMode = CollisionDetectionMode.Discrete;

    private bool canDrop = true;
    private int holdLayerIndex = -1;

    private void Start()
    {
        holdLayerIndex = LayerMask.NameToLayer("HoldLayer");
        if (holdLayerIndex < 0)
            holdLayerIndex = 0;

        if (player == null)
        {
            ChildPlayerController controller = GetComponentInParent<ChildPlayerController>();
            if (controller != null)
                player = controller.gameObject;
        }

        if (player != null)
            playerColliders = player.GetComponentsInChildren<Collider>(true);
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        EscapeGameManager gm = EscapeGameManager.Instance;
        if (gm != null && (!gm.CanInteractWithPuzzle || gm.IsOver))
            return;

        if (heldObj == null)
        {
            GameObject target = RaycastPickUpTarget();
            if (target != null && showPrompts && gm != null)
                gm.ShowPrompt("Press E to pick up");

            if (Input.GetKeyDown(KeyCode.E) && target != null)
                PickUpObject(target);
        }
        else
        {
            MoveObject();
            RotateObject();

            if (showPrompts && gm != null)
                gm.ShowPrompt("[Left Click] Throw  |  [E] Drop  |  [R] Rotate");

            if (canDrop && Input.GetKeyDown(KeyCode.Mouse0))
            {
                StopClipping();
                ThrowObject();
            }
            else if (canDrop && Input.GetKeyDown(KeyCode.E))
            {
                StopClipping();
                DropObject();
            }
        }
    }

    private GameObject RaycastPickUpTarget()
    {
        RaycastHit[] hits = Physics.RaycastAll(
            transform.position,
            transform.forward,
            pickUpRange,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        if (hits == null || hits.Length == 0)
            return null;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsPlayerCollider(col))
                continue;

            GameObject candidate = ResolvePickUpRoot(col);
            // Stop at the first non-player solid collider so we cannot grab items through walls.
            return candidate;
        }

        return null;
    }

    private static GameObject ResolvePickUpRoot(Collider col)
    {
        Rigidbody rb = col.attachedRigidbody;
        if (rb != null)
        {
            if (rb.gameObject.CompareTag("canPickUp") ||
                col.gameObject.CompareTag("canPickUp") ||
                rb.GetComponent<ObjectAIDistractor>() != null)
            {
                return rb.gameObject;
            }
        }

        Transform cur = col.transform;
        while (cur != null)
        {
            if (cur.CompareTag("canPickUp") || cur.GetComponent<ObjectAIDistractor>() != null)
            {
                if (cur.GetComponent<Rigidbody>() != null)
                    return cur.gameObject;
                break;
            }
            cur = cur.parent;
        }

        return null;
    }

    private bool IsPlayerCollider(Collider col)
    {
        if (player != null && col.transform.IsChildOf(player.transform))
            return true;

        for (int i = 0; i < playerColliders.Length; i++)
        {
            if (playerColliders[i] == col)
                return true;
        }

        return false;
    }

    private bool IsHeldCollider(Collider col)
    {
        for (int i = 0; i < heldColliders.Length; i++)
        {
            if (heldColliders[i] == col)
                return true;
        }
        return false;
    }

    private void PickUpObject(GameObject pickUpObj)
    {
        if (pickUpObj == null || holdPos == null)
            return;

        Rigidbody rb = pickUpObj.GetComponent<Rigidbody>();
        if (rb == null)
            return;

        heldObj = pickUpObj;
        heldObjRb = rb;
        savedCollisionMode = rb.collisionDetectionMode;

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        heldObj.transform.SetParent(holdPos, true);
        heldObj.transform.position = holdPos.position;

        SaveAndSetLayers(heldObj.transform, holdLayerIndex);

        heldColliders = heldObj.GetComponentsInChildren<Collider>(true);
        SetIgnorePlayerCollisions(true);
    }

    private void DropObject()
    {
        if (heldObj == null)
            return;

        ReleaseHeldObject();
        heldObj = null;
        heldObjRb = null;
        heldColliders = System.Array.Empty<Collider>();
    }

    private void MoveObject()
    {
        if (heldObj != null && holdPos != null)
            heldObj.transform.position = holdPos.position;
    }

    private void RotateObject()
    {
        if (Input.GetKey(KeyCode.R))
        {
            canDrop = false;
            float xAxisRotation = Input.GetAxis("Mouse X") * rotationSensitivity * 4f;
            float yAxisRotation = Input.GetAxis("Mouse Y") * rotationSensitivity * 4f;
            heldObj.transform.Rotate(Vector3.down, xAxisRotation, Space.World);
            heldObj.transform.Rotate(transform.right, yAxisRotation, Space.World);
        }
        else
        {
            canDrop = true;
        }
    }

    private void ThrowObject()
    {
        if (heldObj == null || heldObjRb == null)
            return;

        GameObject thrownObj = heldObj;
        Rigidbody thrownRb = heldObjRb;

        if (autoAddDistractorIfMissing && thrownObj.GetComponent<ObjectAIDistractor>() == null)
            thrownObj.AddComponent<ObjectAIDistractor>();

        ReleaseHeldObject();

        // Launch cleanly regardless of prop mass so light & heavy props throw consistently.
        float launchSpeed = Mathf.Clamp(throwForce / 42f, 6f, 20f);
        Vector3 launchDir = (transform.forward + Vector3.up * 0.14f).normalized;
        thrownRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        thrownRb.linearVelocity = launchDir * launchSpeed;
        thrownRb.angularVelocity = Random.insideUnitSphere * 3.5f;

        heldObj = null;
        heldObjRb = null;
        heldColliders = System.Array.Empty<Collider>();
    }

    private void ReleaseHeldObject()
    {
        SetIgnorePlayerCollisions(false);
        RestoreSavedLayers();

        if (heldObjRb != null)
        {
            heldObjRb.isKinematic = false;
            heldObjRb.collisionDetectionMode = savedCollisionMode;
        }

        if (heldObj != null)
            heldObj.transform.SetParent(null, true);
    }

    private void StopClipping()
    {
        if (heldObj == null)
            return;

        float clipRange = Vector3.Distance(heldObj.transform.position, transform.position);
        RaycastHit[] hits = Physics.RaycastAll(
            transform.position,
            transform.forward,
            clipRange,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        float nearestWall = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsPlayerCollider(col) || IsHeldCollider(col))
                continue;

            if (hits[i].distance < nearestWall)
                nearestWall = hits[i].distance;
        }

        if (nearestWall < float.MaxValue)
        {
            float safeDist = Mathf.Max(0.25f, nearestWall - 0.25f);
            heldObj.transform.position = transform.position + transform.forward * safeDist;
        }
    }

    private void SaveAndSetLayers(Transform root, int targetLayer)
    {
        savedLayers.Clear();
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            savedLayers.Add((all[i], all[i].gameObject.layer));
            all[i].gameObject.layer = targetLayer;
        }
    }

    private void RestoreSavedLayers()
    {
        for (int i = 0; i < savedLayers.Count; i++)
        {
            if (savedLayers[i].tf != null)
                savedLayers[i].tf.gameObject.layer = savedLayers[i].layer;
        }
        savedLayers.Clear();
    }

    private void SetIgnorePlayerCollisions(bool ignore)
    {
        for (int i = 0; i < heldColliders.Length; i++)
        {
            Collider hc = heldColliders[i];
            if (hc == null)
                continue;

            for (int j = 0; j < playerColliders.Length; j++)
            {
                Collider pc = playerColliders[j];
                if (pc != null)
                    Physics.IgnoreCollision(hc, pc, ignore);
            }
        }
    }

    private void OnDisable()
    {
        if (heldObj != null)
            DropObject();
    }
}