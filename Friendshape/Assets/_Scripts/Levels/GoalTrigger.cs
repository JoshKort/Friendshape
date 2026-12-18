using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

//The end of a level (placeholder rules for now): the first player to touch it sends everybody back to the lobby, and the level is unloaded for every player.
//Only the host decides, other players are seen on the host through their synced bodies.
[RequireComponent(typeof(Collider2D))]
public class GoalTrigger : MonoBehaviour
{
    [SerializeField] private string offlineLobbyScene = "Assets/_Scenes/Lobby.unity"; //used when playing the level without a network (pressing Play on it)

    private bool triggered;

    private void Reset()
    {
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (triggered) return;

        Rigidbody2D body = other.attachedRigidbody;
        if (body == null || body.GetComponent<PlayerImpact>() == null) return; //players only

        if (NetworkServer.active)
        {
            if (NetworkManager.singleton is FriendshapeNetworkManager manager)
            {
                triggered = true;
                manager.ReturnToLobby();
            }
        }
        else if (!NetworkClient.active) //clients wait for the host to change the scene
        {
            triggered = true;
            SceneManager.LoadScene(offlineLobbyScene);
        }
    }
}
