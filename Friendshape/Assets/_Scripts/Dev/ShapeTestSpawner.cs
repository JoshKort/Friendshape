using Mirror;
using UnityEngine;

public class ShapeTestSpawner : MonoBehaviour
{
    [SerializeField] private GameObject spawnedShape;

    private void Start()
    {
        if (NetworkClient.active || NetworkServer.active) return; //online, the NetworkManager spawns the players instead

        Instantiate(spawnedShape, transform.position, Quaternion.identity);
    }
}
