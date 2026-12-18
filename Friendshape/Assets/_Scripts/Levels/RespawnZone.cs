using Mirror;
using UnityEngine;

//A trigger that puts the player back at a respawn point, e.g. under a pit. Every computer only moves its own player.
[RequireComponent(typeof(Collider2D))]
public class RespawnZone : MonoBehaviour
{
    [SerializeField] private Transform respawnPoint;
    [SerializeField] private float spread = 1.5f; //so three players don't land in the same spot

    private void Reset()
    {
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        Rigidbody2D body = other.attachedRigidbody;
        if (body == null || body.bodyType != RigidbodyType2D.Dynamic || respawnPoint == null) return;

        NetworkIdentity identity = body.GetComponent<NetworkIdentity>();
        if (identity != null && NetworkClient.active && !identity.isOwned) return; //only the player's own computer moves them
        if (body.GetComponent<PlayerImpact>() == null) return; //players only

        Vector3 destination = respawnPoint.position + Vector3.right * Random.Range(-spread, spread);
        body.position = destination;
        body.transform.position = destination;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;

        //without this other players would see the player slide across the whole level
        NetworkTransformBase sync = body.GetComponent<NetworkTransformBase>();
        if (sync != null && NetworkClient.active && identity != null && identity.isOwned) sync.CmdTeleport(destination);

        PlayerCamera camera = FindFirstObjectByType<PlayerCamera>();
        if (camera != null) camera.SetTarget(body.transform);
    }
}
