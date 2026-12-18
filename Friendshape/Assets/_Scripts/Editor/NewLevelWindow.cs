using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;


public class NewLevelWindow : EditorWindow
{
    const string DefaultBaseScene = "Assets/_Scenes/NewLevel.unity";
    const string DefaultFolder = "Assets/_Scenes/Levels";

    const string BasePref = "Friendshape.NewLevel.BaseScene";
    const string FolderPref = "Friendshape.NewLevel.Folder";

    string levelName = "";
    SceneAsset baseScene;
    string folder;
    bool addToSelector = true;
    bool openAfter = true;

    [MenuItem("Friendshape/Create New Level...")]
    static void Open()
    {
        var window = GetWindow<NewLevelWindow>(true, "Create New Level");
        window.minSize = new Vector2(420f, 240f);
        window.Show();
    }

    void OnEnable()
    {
        string path = EditorPrefs.GetString(BasePref, DefaultBaseScene);
        baseScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        if (baseScene == null) baseScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(DefaultBaseScene);
        folder = EditorPrefs.GetString(FolderPref, DefaultFolder);
    }

    void OnGUI()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.HelpBox("Makes a copy of the base scene as a new level, adds it to the Build Settings and the level selector, and opens it.", MessageType.Info);
        EditorGUILayout.Space(4f);

        levelName = EditorGUILayout.TextField("Level name", levelName);

        EditorGUI.BeginChangeCheck();
        baseScene = (SceneAsset)EditorGUILayout.ObjectField("Base scene", baseScene, typeof(SceneAsset), false);
        folder = EditorGUILayout.TextField("Save in folder", folder);
        if (EditorGUI.EndChangeCheck())
        {
            EditorPrefs.SetString(BasePref, baseScene != null ? AssetDatabase.GetAssetPath(baseScene) : "");
            EditorPrefs.SetString(FolderPref, folder);
        }

        addToSelector = EditorGUILayout.Toggle("Add to level selector", addToSelector);
        openAfter = EditorGUILayout.Toggle("Open when done", openAfter);

        string problem = Validate(out string target);
        EditorGUILayout.Space(8f);
        if (problem != null && levelName.Length > 0) EditorGUILayout.HelpBox(problem, MessageType.Warning);
        else if (problem == null) EditorGUILayout.LabelField("Will create", target, EditorStyles.miniLabel);

        using (new EditorGUI.DisabledScope(problem != null))
        {
            if (GUILayout.Button("Create Level", GUILayout.Height(28f))) Create(target);
        }
    }

    string Validate(out string target)
    {
        target = null;
        string clean = levelName.Trim();
        if (clean.Length == 0) return "Give the level a name.";
        if (clean.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "The name has characters a file can't have.";
        if (baseScene == null) return "Pick a base scene.";
        if (!folder.StartsWith("Assets")) return "The folder has to be inside Assets.";

        target = folder.TrimEnd('/', '\\').Replace('\\', '/') + "/" + clean.Replace(' ', '_') + ".unity";
        if (File.Exists(target)) return "A scene with that name already exists there.";
        return null;
    }

    void Create(string target)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Directory.CreateDirectory(folder);
        string source = AssetDatabase.GetAssetPath(baseScene);
        if (!AssetDatabase.CopyAsset(source, target))
        {
            EditorUtility.DisplayDialog("Create New Level", "Couldn't copy " + source + " to " + target + ".", "OK");
            return;
        }

        AddToBuildSettings(target);
        if (addToSelector) AddToSelector(levelName.Trim(), target);
        AssetDatabase.SaveAssets();

        if (openAfter) EditorSceneManager.OpenScene(target);
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(target));
        Debug.Log("Friendshape: created level " + target);
        Close();
    }

    public static void AddToBuildSettings(string scenePath)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (scenes.Exists(s => s.path == scenePath)) return;

        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    //the selector prefab, wherever it lives
    static string SelectorPrefab
    {
        get
        {
            string[] found = AssetDatabase.FindAssets("PF_LevelSelector t:Prefab");
            return found.Length > 0 ? AssetDatabase.GUIDToAssetPath(found[0]) : null;
        }
    }

    public static void AddToSelector(string displayName, string scenePath)
    {
        string selectorPath = SelectorPrefab;
        if (selectorPath == null)
        {
            Debug.LogWarning("Friendshape: PF_LevelSelector not found, add the level to the selector by hand.");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(selectorPath);
        try
        {
            var selector = root.GetComponentInChildren<LevelSelector>(true);
            if (selector == null) return;

            var so = new SerializedObject(selector);
            SerializedProperty levels = so.FindProperty("levels");
            for (int i = 0; i < levels.arraySize; i++)
            {
                if (levels.GetArrayElementAtIndex(i).FindPropertyRelative("scenePath").stringValue == scenePath) return;
            }

            levels.arraySize++;
            SerializedProperty entry = levels.GetArrayElementAtIndex(levels.arraySize - 1);
            entry.FindPropertyRelative("displayName").stringValue = displayName;
            entry.FindPropertyRelative("thumbnail").objectReferenceValue = null;
            entry.FindPropertyRelative("scenePath").stringValue = scenePath;
            entry.FindPropertyRelative("scene").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, selectorPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
