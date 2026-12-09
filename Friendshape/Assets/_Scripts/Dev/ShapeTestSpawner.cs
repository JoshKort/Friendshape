using UnityEngine;

public class ShapeTestSpawner : MonoBehaviour
{
    [SerializeField] private GameObject spawnedShape;

    private void Start()
    {
        Instantiate(spawnedShape, transform.position, Quaternion.identity);
    }
}
