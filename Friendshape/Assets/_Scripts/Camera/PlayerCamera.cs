using Mirror;
using UnityEngine;

[RequireComponent(typeof(Camera))]
public class PlayerCamera : MonoBehaviour
{
    [Header("Follow")]
    [SerializeField] private Vector2 offset = new Vector2(0f, 1f);
    [SerializeField] private float smoothTime = 0.15f;
    [SerializeField] private Vector2 maxDelay = new Vector2(3f, 2f);

    [Header("Look Ahead")]
    [SerializeField] private float lookAhead = 0.15f;
    [SerializeField] private float maxLookAhead = 4f;

    private Transform target;
    private Vector3 lastTargetPosition;
    private Vector2 targetVelocity;
    private Vector3 followVelocity;
    private float nextSearchTime;

    //public set for potential changes in future such as spectating

    private void Awake()
    {
        transform.position = new Vector3(0f, 8f, -10f);
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        if (target == null) return;

        lastTargetPosition = target.position;
        targetVelocity = Vector2.zero;
        followVelocity = Vector3.zero;

        Vector3 start = target.position + (Vector3)offset;
        start.z = transform.position.z;
        transform.position = start;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            FindTarget();
            return;
        }

        if (Time.deltaTime <= 0f) return;

        //smooth movement
        Vector2 velocity = (target.position - lastTargetPosition) / Time.deltaTime;
        lastTargetPosition = target.position;
        targetVelocity = Vector2.Lerp(targetVelocity, velocity, 1f - Mathf.Exp(-10f * Time.deltaTime));

        Vector3 middle = target.position + (Vector3)offset;
        Vector3 wanted = middle;
        wanted.x += Mathf.Clamp(targetVelocity.x * lookAhead, -maxLookAhead, maxLookAhead);
        wanted.z = transform.position.z;

        Vector3 next = Vector3.SmoothDamp(transform.position, wanted, ref followVelocity, smoothTime);
        float sideLimit = Mathf.Max(maxDelay.x, maxLookAhead);
        next.x = Mathf.Clamp(next.x, middle.x - sideLimit, middle.x + sideLimit);
        next.y = Mathf.Clamp(next.y, middle.y - maxDelay.y, middle.y + maxDelay.y);
        transform.position = next;
    }

    private void FindTarget()
    {
        if (NetworkClient.active) //online: client player detection
        {
            if (NetworkClient.localPlayer != null) 
                SetTarget(NetworkClient.localPlayer.transform);

            return;
        }

        //offline testing: local shape detection
        if (Time.time < nextSearchTime) return;
        nextSearchTime = Time.time + 0.25f;

        MonoBehaviour player = FindAnyObjectByType<CircleController>();
        if (player == null) player = FindAnyObjectByType<SquareController>();
        if (player == null) player = FindAnyObjectByType<TriangleController>();
        if (player != null) SetTarget(player.transform);
    }
}
