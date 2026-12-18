using Mirror;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

//Placeholder lobby screen drawn with IMGUI so it needs no canvas setup. Swap for real UI later, SteamLobbyManager holds all the logic.
public class LobbyMenu : MonoBehaviour
{
    [SerializeField] private SteamLobbyManager lobby;

    private string localAddress = "localhost";
    private Vector2 listScroll, friendScroll;
    private bool showFriends;
    private GUIStyle title, label, wrap;
    private LevelSelector levelSelector;

    private SteamLobbyManager Lobby()
    {
        //after returning to the lobby scene the serialized reference points at a discarded copy, so use the live one
        if (NetworkManager.singleton != null && (lobby == null || lobby.gameObject != NetworkManager.singleton.gameObject)) lobby = NetworkManager.singleton.GetComponent<SteamLobbyManager>();
        return lobby;
    }

    private void Start()
    {
        levelSelector = FindFirstObjectByType<LevelSelector>();
        if (Lobby() != null && lobby.SteamReady) lobby.RefreshLobbies();
    }

    private void OnGUI()
    {
        if (Lobby() == null) return;
        if (levelSelector != null && levelSelector.IsOpen) return; //the level screen has the whole window

        SetupStyles();

        float width = 460f;
        GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, 40f, width, Screen.height - 80f));

        GUILayout.Label("FRIENDSHAPE", title);
        GUILayout.Space(6f);

        if (NetworkServer.active || NetworkClient.active) DrawInLobby();
        else DrawMainMenu();

        GUILayout.Space(10f);
        if (!string.IsNullOrEmpty(lobby.Status)) GUILayout.Label(lobby.Status, wrap);

        GUILayout.EndArea();
    }

    private void DrawMainMenu()
    {
        GUI.enabled = !lobby.Busy;

        GUILayout.Label("Steam", label);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host a lobby", GUILayout.Height(34f))) lobby.HostSteam();
        if (GUILayout.Button("Refresh lobby list", GUILayout.Height(34f))) lobby.RefreshLobbies();
        GUILayout.EndHorizontal();

        listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(150f));
        foreach (Lobby found in lobby.FoundLobbies)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(lobby.LobbyTitle(found) + "   " + found.MemberCount + "/" + found.MaxMembers, label);
            if (GUILayout.Button("Join", GUILayout.Width(70f))) lobby.JoinSteam(found);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();

        GUILayout.Space(8f);
        GUILayout.Label("Local test (no Steam, same PC or LAN)", label);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host local", GUILayout.Height(28f))) lobby.HostLocal();
        localAddress = GUILayout.TextField(localAddress, GUILayout.Width(150f), GUILayout.Height(28f));
        if (GUILayout.Button("Join local", GUILayout.Height(28f))) lobby.JoinLocal(localAddress);
        GUILayout.EndHorizontal();

        GUI.enabled = true;

        GUILayout.Space(14f);
        if (GUILayout.Button("Quit game", GUILayout.Height(30f))) QuitGame();
    }

    private void DrawInLobby()
    {
        FriendshapeNetworkManager manager = lobby.Manager;
        bool isHost = NetworkServer.active;

        GUILayout.Label(isHost ? "You are the host" : (NetworkClient.isConnected ? "Connected to the host" : "Connecting..."), label);
        GUILayout.Space(4f);

        GUILayout.Label("Pick your shape", label);
        if (!manager.HasLobbyState)
        {
            GUILayout.Label("  waiting for the host...", label);
        }
        else
        {
            LobbyStateMessage state = manager.LobbyState;
            for (int i = 0; i < state.owners.Length; i++)
            {
                bool mine = i == state.myShape;
                bool taken = !string.IsNullOrEmpty(state.owners[i]);

                GUILayout.BeginHorizontal();
                GUILayout.Label(manager.ShapeName(i), label, GUILayout.Width(90f));
                GUILayout.Label(taken ? state.owners[i] + (mine ? "  (you)" : "") : "free", label);

                GUI.enabled = !taken && !lobby.Busy; //a shape someone holds is locked until they switch or leave
                if (GUILayout.Button(mine ? "Picked" : (taken ? "Taken" : "Pick"), GUILayout.Width(80f))) manager.RequestShape(i);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        if (lobby.InLobby)
        {
            GUILayout.Space(4f);
            GUILayout.Label("Steam lobby", label);
            foreach (Friend member in lobby.SteamMembers) GUILayout.Label("  " + member.Name, label);
        }

        GUILayout.Space(8f);
        GUILayout.BeginHorizontal();

        if (isHost)
        {
            if (lobby.InLobby && GUILayout.Button(showFriends ? "Hide friends" : "Invite friends", GUILayout.Height(34f)))
            {
                showFriends = !showFriends;
                if (showFriends) lobby.RefreshFriends();
            }
            if (GUILayout.Button("Start game", GUILayout.Height(34f))) StartGame(manager);
        }
        else
        {
            GUILayout.Label("Waiting for the host to start...", label);
        }

        if (GUILayout.Button("Leave", GUILayout.Height(34f)))
        {
            showFriends = false;
            lobby.Leave();
        }
        GUILayout.EndHorizontal();

        if (showFriends && isHost && lobby.InLobby)
        {
            GUILayout.Space(6f);
            GUILayout.Label("Online friends (they need the game running to join)", label);
            friendScroll = GUILayout.BeginScrollView(friendScroll, GUILayout.Height(130f));
            if (lobby.OnlineFriends.Count == 0) GUILayout.Label("  nobody online", label);

            foreach (Friend friend in lobby.OnlineFriends)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(friend.Name + (friend.IsPlayingThisGame ? "  (in game)" : ""), label);
                if (GUILayout.Button("Invite", GUILayout.Width(70f))) lobby.InviteFriend(friend);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
        }
    }

    //the host picks a level first; without a level selector in the scene the default level loads straight away
    private void StartGame(FriendshapeNetworkManager manager)
    {
        if (levelSelector != null && levelSelector.HasLevels) levelSelector.Open();
        else manager.StartGame();
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void SetupStyles()
    {
        if (title != null) return;

        title = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        label = new GUIStyle(GUI.skin.label) { fontSize = 15 };
        wrap = new GUIStyle(label) { wordWrap = true };
    }
}
