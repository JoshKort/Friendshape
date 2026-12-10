using System.Collections.Generic;
using Mirror;
using Mirror.FizzySteam;
using kcp2k;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

//Friendshape > Scenes > Create Lobby Scene: the multiplayer entry scene (NetworkManager + Steam/local transports + lobby UI) and the build settings the lobby needs.
public static class LobbySceneBuilder
{
    const string LobbyPath = "Assets/_Scenes/Lobby.unity";
    const string GamePath = "Assets/_Scenes/ShapeTest.unity";

    [MenuItem("Friendshape/Scenes/Create Lobby Scene")]
    public static void Create()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        GameObject circle = LoadPrefab("Circle");
        GameObject square = LoadPrefab("Square");
        GameObject triangle = LoadPrefab("Triangle");
        if (circle == null || square == null || triangle == null) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cam = new GameObject("Main Camera") { tag = "MainCamera" };
        var camera = cam.AddComponent<Camera>();
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.1f, 0.11f, 0.16f);
        cam.transform.position = new Vector3(0f, 0f, -10f);
        cam.AddComponent<AudioListener>();

        //this object survives the scene change into the game (NetworkManager does DontDestroyOnLoad)
        var net = new GameObject("Network");
        net.SetActive(false); //NetworkBootstrap switches it on only if no NetworkManager exists yet, so returning to this scene never makes a second one
        var kcp = net.AddComponent<KcpTransport>();
        var steam = net.AddComponent<FizzyFacepunch>();
        steam.SteamAppID = 480; //Spacewar, for development only
        var manager = net.AddComponent<FriendshapeNetworkManager>();
        var lobby = net.AddComponent<SteamLobbyManager>();

        manager.transport = steam;
        manager.playerPrefab = circle; //placeholder: FriendshapeNetworkManager picks the shape per player
        manager.spawnPrefabs = new List<GameObject> { square, triangle };
        manager.maxConnections = 3;
        manager.autoCreatePlayer = true;
        manager.offlineScene = LobbyPath;
        manager.onlineScene = "";
        manager.networkAddress = "localhost";

        var managerSO = new SerializedObject(manager);
        var shapes = managerSO.FindProperty("shapePrefabs");
        shapes.arraySize = 3;
        shapes.GetArrayElementAtIndex(0).objectReferenceValue = circle;
        shapes.GetArrayElementAtIndex(1).objectReferenceValue = square;
        shapes.GetArrayElementAtIndex(2).objectReferenceValue = triangle;
        managerSO.FindProperty("lobbyScene").stringValue = LobbyPath;
        managerSO.FindProperty("gameScene").stringValue = GamePath;
        managerSO.ApplyModifiedPropertiesWithoutUndo();

        var lobbySO = new SerializedObject(lobby);
        lobbySO.FindProperty("steamTransport").objectReferenceValue = steam;
        lobbySO.FindProperty("localTransport").objectReferenceValue = kcp;
        lobbySO.ApplyModifiedPropertiesWithoutUndo();

        var bootstrap = new GameObject("NetworkBootstrap").AddComponent<NetworkBootstrap>();
        var bootstrapSO = new SerializedObject(bootstrap);
        bootstrapSO.FindProperty("networkObject").objectReferenceValue = net;
        bootstrapSO.ApplyModifiedPropertiesWithoutUndo();

        var menu = new GameObject("LobbyMenu").AddComponent<LobbyMenu>();
        var menuSO = new SerializedObject(menu);
        menuSO.FindProperty("lobby").objectReferenceValue = lobby;
        menuSO.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, LobbyPath);
        SetBuildScenes();
        Debug.Log("Friendshape: created " + LobbyPath + " and set the build scene list (Lobby first).");
    }

    //batch mode: Unity.exe -batchmode -quit -executeMethod LobbySceneBuilder.CreateBatch
    public static void CreateBatch()
    {
        Create();
    }

    //Lobby must be scene 0, and every scene the server can switch to has to be in the list
    static void SetBuildScenes()
    {
        var scenes = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(LobbyPath, true),
            new EditorBuildSettingsScene(GamePath, true),
        };

        foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
        {
            if (existing.path != LobbyPath && existing.path != GamePath) scenes.Add(new EditorBuildSettingsScene(existing.path, false));
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static GameObject LoadPrefab(string shape)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabBuilder.PrefabPathFor(shape));
        if (prefab == null) Debug.LogError("Friendshape: missing prefab for " + shape);
        return prefab;
    }
}
