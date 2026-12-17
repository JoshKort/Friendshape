using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

[System.Serializable]
public class LevelData
{
    public string displayName = "New Level";
    public Sprite thumbnail; //empty = white square
    public string scenePath; //filled in automatically from the scene asset below

#if UNITY_EDITOR
    public SceneAsset scene; //drag the level's scene here
#endif
}

//The host's "pick a level" screen. Opened from the lobby's Start button; picking a level loads it for everyone.
//To add a level: select this object, add an entry to Levels, drag its scene in and give it a name. It is added to the Build Settings for you.
public class LevelSelector : MonoBehaviour
{
    [SerializeField] private GameObject panel; //everything that shows and hides
    [SerializeField] private RectTransform buttonParent;
    [SerializeField] private LevelButton buttonPrefab;
    [SerializeField] private Button backButton;
    [SerializeField] private Text statusText;
    [SerializeField] private List<LevelData> levels = new List<LevelData>();

    private readonly List<LevelButton> buttons = new List<LevelButton>();

    public bool IsOpen => panel != null && panel.activeSelf;
    public bool HasLevels => levels.Count > 0;

    private void Awake()
    {
        if (panel != null) panel.SetActive(false);
        if (backButton != null) backButton.onClick.AddListener(Close);

        EnsureEventSystem();
    }

    //the lobby had no UI before, so nothing was there to receive clicks
    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;

        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    public void Open()
    {
        if (!NetworkServer.active) return; //only the host chooses

        Rebuild();
        SetStatus("");
        panel.SetActive(true);

        if (buttons.Count > 0 && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(buttons[0].Button.gameObject); //so a gamepad works straight away
    }

    public void Close()
    {
        if (panel != null) panel.SetActive(false);
    }

    private void Update()
    {
        if (IsOpen && !NetworkServer.active) Close(); //the lobby ended while it was open
    }

    private void Rebuild()
    {
        foreach (LevelButton old in buttons)
        {
            if (old != null) Destroy(old.gameObject);
        }
        buttons.Clear();

        foreach (LevelData level in levels)
        {
            LevelData chosen = level;
            LevelButton button = Instantiate(buttonPrefab, buttonParent);
            button.Setup(chosen, () => Pick(chosen));
            buttons.Add(button);
        }
    }

    private void Pick(LevelData level)
    {
        FriendshapeNetworkManager manager = NetworkManager.singleton as FriendshapeNetworkManager;
        if (manager == null || !NetworkServer.active) return;

        if (string.IsNullOrEmpty(level.scenePath) || SceneUtility.GetBuildIndexByScenePath(level.scenePath) < 0)
        {
            SetStatus("\"" + level.displayName + "\" can't be loaded: its scene is missing or not in the Build Settings.");
            return;
        }

        Close();
        manager.StartGame(level.scenePath);
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

#if UNITY_EDITOR
    //keep the paths in step with the dragged in scenes, and make sure every level is in the Build Settings (a scene that isn't can't be loaded)
    private void OnValidate()
    {
        foreach (LevelData level in levels)
        {
            if (level.scene == null) continue;

            level.scenePath = AssetDatabase.GetAssetPath(level.scene);
            if (string.IsNullOrEmpty(level.displayName) || level.displayName == "New Level") level.displayName = level.scene.name;
        }

        EditorApplication.delayCall += AddScenesToBuild;
    }

    private void AddScenesToBuild()
    {
        if (this == null) return;

        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool changed = false;

        foreach (LevelData level in levels)
        {
            if (string.IsNullOrEmpty(level.scenePath)) continue;

            int found = scenes.FindIndex(s => s.path == level.scenePath);
            if (found < 0) { scenes.Add(new EditorBuildSettingsScene(level.scenePath, true)); changed = true; }
            else if (!scenes[found].enabled) { scenes[found].enabled = true; changed = true; }
        }

        if (changed) EditorBuildSettings.scenes = scenes.ToArray();
    }
#endif
}
