using Mirror;
using UnityEngine;

//The Network object lives in the lobby scene but survives scene changes (NetworkManager does DontDestroyOnLoad), so loading the lobby again would create a second copy.
//The copy in the scene starts disabled: this only switches it on if no NetworkManager exists yet, otherwise it throws the copy away.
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
