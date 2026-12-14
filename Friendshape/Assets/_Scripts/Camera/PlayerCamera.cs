using Mirror;
using UnityEngine;

//Put on the Main Camera of a level. Every computer runs its own copy of the level, so this simply follows whoever is played on this one.
//It never changes the camera's size, set that on the Camera itself.
[RequireComponent(typeof(Camera))]
public class PlayerCamera : MonoBehaviour
{
    [Header("Follow")]
    [SerializeField] private Vector2 offset = new Vector2(0f, 1f); //where the player sits relative to the middle of the screen
    [SerializeField] private float smoothTime = 0.15f; //0 = locked on, higher = lazier
    [SerializeField] private Vector2 maxLag = new Vector2(3f, 2f); //the player never gets further than this from the middle, however fast

    [Header("Look Ahead")]
    [SerializeField] private float lookAhead = 0.15f; //seconds of travel to peek ahead horizontally
    [SerializeField] private float maxLookAhead = 4f;

    private Transform target;
    private Vector3 lastTargetPosition;
    private Vector2 targetVelocity;
    private Vector3 followVelocity;
    private float nextSearchTime;

    //for later: cutscenes, spectating a friend...
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        if (target == null) return;

        lastTargetPosition = target.position;
        targetVelocity = Vector2.zero;
        followVelocity = Vector3.zero;

        Vector3 start = target.position + (Vector3)offset;
        start.z = transform.position.z;
        transform.position = start; //snap, don't swoop in from across the level
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            FindTarget();
            return;
        }

        if (Time.deltaTime <= 0f) return;

        //measured from movement so it works for any kind of player body
        Vector2 velocity = (target.position - lastTargetPosition) / Time.deltaTime;
        lastTargetPosition = target.position;
        targetVelocity = Vector2.Lerp(targetVelocity, velocity, 1f - Mathf.Exp(-10f * Time.deltaTime));

        Vector3 middle = target.position + (Vector3)offset;
        Vector3 wanted = middle;
        wanted.x += Mathf.Clamp(targetVelocity.x * lookAhead, -maxLookAhead, maxLookAhead);
        wanted.z = transform.position.z;

        Vector3 next = Vector3.SmoothDamp(transform.position, wanted, ref followVelocity, smoothTime);
        float sideLimit = Mathf.Max(maxLag.x, maxLookAhead);
        next.x = Mathf.Clamp(next.x, middle.x - sideLimit, middle.x + sideLimit);
        next.y = Mathf.Clamp(next.y, middle.y - maxLag.y, middle.y + maxLag.y);
        transform.position = next;
    }

    private void FindTarget()
    {
        if (NetworkClient.active)
        {
            //online: only ever our own player, which appears a moment after the scene loads
            if (NetworkClient.localPlayer != null) SetTarget(NetworkClient.localPlayer.transform);
            return;
        }

        //offline test scenes: whichever shape was spawned
        if (Time.time < nextSearchTime) return;
        nextSearchTime = Time.time + 0.25f;

        MonoBehaviour player = FindAnyObjectByType<CircleController>();
        if (player == null) player = FindAnyObjectByType<SquareController>();
        if (player == null) player = FindAnyObjectByType<TriangleController>();
        if (player != null) SetTarget(player.transform);
    }
}
