using System.Collections.Generic;
using System.Linq;
using Mirror;
using Steamworks;
using UnityEngine;

//client -> server: "I'd like this shape" (-1 = no change) plus my display name
public struct PlayerInfoMessage : NetworkMessage
{
    public int wantedShape;
    public string name;
}

//server -> each client: who holds each shape slot (empty name = free) and which one is yours
public struct LobbyStateMessage : NetworkMessage
{
    public string[] owners;
    public int myShape;
}

//Lobby first, then the host starts the game. Everyone gets the lowest free shape on joining and can swap to any shape nobody else holds; they're spawned as that shape once the level has loaded.
public class FriendshapeNetworkManager : NetworkManager
{
    [Header("Friendshape")]
    [SerializeField] private string lobbyScene = "Assets/_Scenes/Lobby.unity";
    [SerializeField] private string gameScene = "Assets/_Scenes/ShapeTest.unity";
    [SerializeField] private GameObject[] shapePrefabs; //slot 0 = Circle, 1 = Square, 2 = Triangle
    [SerializeField] private string[] shapeNames = { "Circle", "Square", "Triangle" };

    //server only: connection id -> shape slot, and display names
    private readonly Dictionary<int, int> slots = new Dictionary<int, int>();
    private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();

    public bool GameStarted { get; private set; }

    //client side copy of the latest lobby state from the server
    public LobbyStateMessage LobbyState { get; private set; }
    public bool HasLobbyState { get; private set; }

    public string LobbyScene => lobbyScene;
    public int MaxPlayers => shapePrefabs != null ? shapePrefabs.Length : 3;

    public string ShapeName(int slot) => slot >= 0 && slot < shapeNames.Length ? shapeNames[slot] : "?";

    //slot for a connection, -1 if unknown (server only)
    public int SlotOf(int connectionId) => slots.TryGetValue(connectionId, out int slot) ? slot : -1;



    public override void OnStartServer()
    {
        base.OnStartServer();
        slots.Clear();
        playerNames.Clear();
        GameStarted = false;

        NetworkServer.RegisterHandler<PlayerInfoMessage>(OnPlayerInfo);
    }

    public override void OnServerConnect(NetworkConnectionToClient conn)
    {
        base.OnServerConnect(conn);

        //lowest free slot, so someone leaving and rejoining gets their shape back
        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            if (slots.ContainsValue(slot)) continue;

            slots[conn.connectionId] = slot;
            playerNames[conn.connectionId] = "";
            BroadcastState();
            return;
        }

        conn.Disconnect(); //lobby full
    }

    public override void OnServerDisconnect(NetworkConnectionToClient conn)
    {
        slots.Remove(conn.connectionId);
        playerNames.Remove(conn.connectionId);
        base.OnServerDisconnect(conn);

        if (NetworkServer.active) BroadcastState();
    }

    private void OnPlayerInfo(NetworkConnectionToClient conn, PlayerInfoMessage msg)
    {
        if (GameStarted || !slots.ContainsKey(conn.connectionId)) return;

        string cleaned = string.IsNullOrWhiteSpace(msg.name) ? "" : msg.name.Trim();
        if (cleaned.Length > 24) cleaned = cleaned.Substring(0, 24);
        playerNames[conn.connectionId] = cleaned;


        bool inRange = msg.wantedShape >= 0 && msg.wantedShape < MaxPlayers;
        bool takenByOther = slots.Any(pair => pair.Value == msg.wantedShape && pair.Key != conn.connectionId);
        if (inRange && !takenByOther) slots[conn.connectionId] = msg.wantedShape;

        BroadcastState();
    }

    private void BroadcastState()
    {
        var owners = new string[MaxPlayers];
        for (int i = 0; i < owners.Length; i++) owners[i] = "";

        foreach (var pair in slots)
        {
            string shown = playerNames.TryGetValue(pair.Key, out string n) && n.Length > 0 ? n : "Player " + (pair.Value + 1);
            owners[pair.Value] = shown;
        }

        foreach (var pair in NetworkServer.connections)
        {
            if (!slots.TryGetValue(pair.Key, out int mine)) continue;

            pair.Value.Send(new LobbyStateMessage { owners = owners, myShape = mine });
        }
    }

    //clients ask for a player as soon as they connect; during the lobby nobody gets one, they are spawned after the level loads
    public override void OnServerAddPlayer(NetworkConnectionToClient conn)
    {
        if (!GameStarted) return;
        if (!slots.TryGetValue(conn.connectionId, out int slot)) return;

        GameObject prefab = shapePrefabs[slot];
        //the level's spawn marker for this shape, else any Mirror start position, else a spot above the origin
        PlayerSpawn spawn = PlayerSpawn.Find(slot);
        Transform start = spawn != null ? spawn.transform : GetStartPosition();
        GameObject player = start != null ? Instantiate(prefab, start.position, start.rotation) : Instantiate(prefab, new Vector3(-8f + 2f * slot, 3f, 0f), Quaternion.identity);

        player.name = $"{prefab.name} [connId={conn.connectionId}]";
        NetworkServer.AddPlayerForConnection(conn, player);
    }

    //host only: unloads the level for everyone and goes back to the lobby (used by the goal)
    public void ReturnToLobby()
    {
        if (!NetworkServer.active || !GameStarted) return;

        GameStarted = false;
        ServerChangeScene(lobbyScene);
    }

    //host only: loads the default level
    public void StartGame() => StartGame(gameScene);

    //host only: loads the chosen level (a scene path from the Build Settings) for everyone
    public void StartGame(string scenePath)
    {
        if (!NetworkServer.active || GameStarted) return;

        GameStarted = true;
        ServerChangeScene(scenePath);
    }

    //the lobby scene is the offline scene, so stopping always ends up back there
    public override void OnStopServer()
    {
        base.OnStopServer();
        GameStarted = false;
        slots.Clear();
        playerNames.Clear();
    }



    public override void OnStartClient()
    {
        base.OnStartClient();
        HasLobbyState = false;

        NetworkClient.RegisterHandler<LobbyStateMessage>(state =>
        {
            LobbyState = state;
            HasLobbyState = true;
        });
    }

    public override void OnClientConnect()
    {
        base.OnClientConnect();
        RequestShape(-1);
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        HasLobbyState = false;
    }

    //pass -1 to send your name
    public void RequestShape(int shape)
    {
        if (!NetworkClient.isConnected) return;

        string playerName = SteamClient.IsValid ? SteamClient.Name : "";
        NetworkClient.Send(new PlayerInfoMessage { wantedShape = shape, name = playerName });
    }
}
