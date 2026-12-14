using Mirror;
using UnityEngine;

//The Network object lives in the lobby scene but transfers on scene change (NetworkManager does DontDestroyOnLoad), loading a lobby creates a copy.
//The copy in the scene starts off and will be used if no NetworkManager exists, otherwise it's deleted.
public class NetworkBootstrap : MonoBehaviour
{
    [SerializeField] private GameObject networkObject;

    private void Awake()
    {
        if (networkObject == null) return;

        if (NetworkManager.singleton != null) Destroy(networkObject);
        else networkObject.SetActive(true);
    }
}
