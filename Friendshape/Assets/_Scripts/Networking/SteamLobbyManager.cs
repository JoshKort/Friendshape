using System;
using System.Collections.Generic;
using Mirror;
using Mirror.FizzySteam;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

//Steam lobby + transport switching. Host creates a lobby holding the host's SteamID, friends find it in the lobby list or through the Steam overlay, then Mirror connects over FizzyFacepunch.
//Local mode skips Steam and uses KCP, so two copies of the game on one PC can test together.
public class SteamLobbyManager : MonoBehaviour
{
    const string KeyGame = "friendshape_game";
    const string GameId = "friendshape-v1"; //the shared Spacewar app id is full of other people's lobbies, so lobbies are filtered by this
    const string KeyHost = "host_steam_id";
    const string KeyName = "lobby_name";
    const float ConnectTimeout = 15f;

    [SerializeField] private FizzyFacepunch steamTransport;
    [SerializeField] private Transport localTransport; //KCP

    private FriendshapeNetworkManager manager;
    private Lobby lobby;
    private bool inLobby;
    private bool hostingLobby; //we created the Steam lobby
    private float connectDeadline; //client gives up if the host never answers
    private bool wasConnected;

    public bool SteamReady => SteamClient.IsValid;
    public bool InLobby => inLobby;
    public bool IsLocalMode { get; private set; }
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "";
    public List<Lobby> FoundLobbies { get; } = new List<Lobby>();

    public FriendshapeNetworkManager Manager => manager;
    public IEnumerable<Friend> SteamMembers => inLobby ? lobby.Members : Array.Empty<Friend>();

    private void Awake()
    {
        manager = GetComponent<FriendshapeNetworkManager>();
    }

    private void OnEnable()
    {
        if (!SteamClient.IsValid) return; //transport initialises Steam in its own Awake, which runs before this

        SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
    }

    private void Start()
    {
        //the transport's Awake may have run after our OnEnable, so hook up here as well
        if (SteamClient.IsValid)
        {
            SteamFriends.OnGameLobbyJoinRequested -= OnJoinRequested;
            SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
        }
        else
        {
            Status = "Steam isn't running or couldn't start. Start Steam, or use Local mode.";
        }
    }

    private void OnDisable()
    {
        if (SteamClient.IsValid) SteamFriends.OnGameLobbyJoinRequested -= OnJoinRequested;
    }

    // ---------------------------------------------------------------- steam

    public async void HostSteam()
    {
        if (Busy || !CheckSteam()) return;
        Busy = true;
        Status = "Creating lobby...";

        try
        {
            UseTransport(steamTransport);

            Lobby? created = await SteamMatchmaking.CreateLobbyAsync(manager.MaxPlayers);
            if (!created.HasValue) { Status = "Couldn't create a Steam lobby."; return; }

            lobby = created.Value;
            lobby.SetPublic();
            lobby.SetJoinable(true);
            lobby.SetData(KeyGame, GameId);
            lobby.SetData(KeyHost, SteamClient.SteamId.ToString());
            lobby.SetData(KeyName, SteamClient.Name + "'s lobby");
            inLobby = true;
            hostingLobby = true;

            manager.StartHost();
            Status = "Lobby is open. Friends can join from the lobby list, or use Invite.";
        }
        catch (Exception e)
        {
            Status = "Hosting failed: " + e.Message;
            Debug.LogException(e);
        }
        finally { Busy = false; }
    }

    public async void RefreshLobbies()
    {
        if (Busy || !CheckSteam()) return;
        Busy = true;
        Status = "Looking for lobbies...";

        try
        {
            Lobby[] found = await SteamMatchmaking.LobbyList
                .WithKeyValue(KeyGame, GameId)
                .FilterDistanceWorldwide()
                .WithSlotsAvailable(1)
                .RequestAsync();

            FoundLobbies.Clear();
            if (found != null) FoundLobbies.AddRange(found);
            Status = FoundLobbies.Count == 0 ? "No lobbies found." : FoundLobbies.Count + " lobby(s) found.";
        }
        catch (Exception e)
        {
            Status = "Lobby search failed: " + e.Message;
            Debug.LogException(e);
        }
        finally { Busy = false; }
    }

    public async void JoinSteam(Lobby target)
    {
        if (Busy || !CheckSteam()) return;
        Busy = true;
        Status = "Joining...";

        try
        {
            UseTransport(steamTransport);

            RoomEnter result = await target.Join();
            if (result != RoomEnter.Success) { Status = "Couldn't join the lobby: " + result; return; }

            lobby = target;
            inLobby = true;

            string hostId = lobby.GetData(KeyHost);
            if (string.IsNullOrEmpty(hostId) || !HostIsInLobby(hostId))
            {
                //a lobby can stay listed for a moment after its host leaves
                Status = "That lobby is gone, the host has left.";
                FoundLobbies.RemoveAll(l => l.Id == target.Id);
                LeaveSteamLobby();
                return;
            }

            manager.networkAddress = hostId;
            manager.StartClient();
            connectDeadline = Time.time + ConnectTimeout;
            Status = "Connecting to the host...";
        }
        catch (Exception e)
        {
            Status = "Joining failed: " + e.Message;
            Debug.LogException(e);
        }
        finally { Busy = false; }
    }

    public string LobbyTitle(Lobby target)
    {
        string title = target.GetData(KeyName);
        return string.IsNullOrEmpty(title) ? "Lobby" : title;
    }

    public List<Friend> OnlineFriends { get; } = new List<Friend>();

    //online Steam friends, playing this game first. Refreshed when the invite panel opens, not every frame
    public void RefreshFriends()
    {
        OnlineFriends.Clear();
        if (!SteamReady) return;

        foreach (Friend friend in SteamFriends.GetFriends())
        {
            if (friend.IsOnline) OnlineFriends.Add(friend);
        }

        OnlineFriends.Sort((a, b) => b.IsPlayingThisGame.CompareTo(a.IsPlayingThisGame));
    }

    //sends a Steam invite straight to the friend's Steam client (no overlay needed); accepting it while the game is running joins this lobby
    public void InviteFriend(Friend friend)
    {
        if (!inLobby || !SteamReady) return;

        bool sent = lobby.InviteFriend(friend.Id);
        Status = sent ? "Invited " + friend.Name + ". They need the game running to join from the invite." : "Couldn't send the invite.";
    }

    //friend clicked "Join Game" in the Steam overlay / friends list
    private void OnJoinRequested(Lobby requested, SteamId friend)
    {
        if (inLobby || NetworkClient.active || NetworkServer.active) return;
        JoinSteam(requested);
    }

    // ---------------------------------------------------------------- local

    public void HostLocal()
    {
        if (Busy) return;
        UseTransport(localTransport);
        IsLocalMode = true;
        manager.StartHost();
        Status = "Local host running.";
    }

    public void JoinLocal(string address)
    {
        if (Busy) return;
        UseTransport(localTransport);
        IsLocalMode = true;
        manager.networkAddress = string.IsNullOrWhiteSpace(address) ? "localhost" : address.Trim();
        manager.StartClient();
        connectDeadline = Time.time + ConnectTimeout;
        Status = "Connecting to " + manager.networkAddress + "...";
    }

    // ---------------------------------------------------------------- leaving

    public void Leave()
    {
        LeaveSteamLobby();
        IsLocalMode = false;
        connectDeadline = 0f;
        wasConnected = false;

        if (NetworkServer.active && NetworkClient.isConnected) manager.StopHost();
        else if (NetworkClient.isConnected || NetworkClient.active) manager.StopClient();
        else if (NetworkServer.active) manager.StopServer();

        Status = "";
    }

    private void LeaveSteamLobby()
    {
        if (!inLobby) return;

        try
        {
            if (hostingLobby)
            {
                //Steam keeps a lobby listed while anyone is still in it, so take it off the list and close it before leaving
                lobby.SetJoinable(false);
                lobby.DeleteData(KeyGame);
                lobby.DeleteData(KeyHost);
                lobby.DeleteData(KeyName);
            }

            lobby.Leave();
        }
        catch (Exception e) { Debug.LogException(e); }

        inLobby = false;
        hostingLobby = false;
    }

    //is the host still one of the lobby's members (a lobby can linger on the list after its host left)
    private bool HostIsInLobby(string hostId)
    {
        foreach (Friend member in lobby.Members)
        {
            if (member.Id.ToString() == hostId) return true;
        }
        return false;
    }

    //the host going away or the connection dropping ends the lobby for us too
    private void Update()
    {
        bool connected = NetworkServer.active || NetworkClient.active;

        if (NetworkClient.isConnected)
        {
            connectDeadline = 0f;
            wasConnected = true;
        }
        else if (connectDeadline > 0f && NetworkClient.active && !NetworkServer.active && Time.time > connectDeadline)
        {
            Leave();
            Status = "Couldn't reach the host. The lobby may have closed.";
            return;
        }

        if (!connected && inLobby) LeaveSteamLobby();
        if (!connected && IsLocalMode) IsLocalMode = false;

        if (!connected && wasConnected)
        {
            wasConnected = false;
            connectDeadline = 0f;
            Status = "Disconnected: the host left or the connection was lost.";
        }
    }

    //closing the game while hosting must still close the lobby
    private void OnApplicationQuit()
    {
        LeaveSteamLobby();
    }

    // ---------------------------------------------------------------- helpers

    private bool CheckSteam()
    {
        if (SteamClient.IsValid) return true;

        Status = "Steam isn't running or couldn't start. Start Steam first (or use Local mode).";
        return false;
    }

    private void UseTransport(Transport transport)
    {
        manager.transport = transport;
        Transport.active = transport;
    }

    //small leave button while playing, the lobby scene draws its own UI
    private void OnGUI()
    {
        if (SceneManager.GetActiveScene().path == manager.LobbyScene) return;
        if (!NetworkClient.active && !NetworkServer.active) return;

        if (GUI.Button(new Rect(10f, 10f, 110f, 30f), "Leave game")) Leave();
    }
}
