using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

//Friendshape > Scenes > Create Shape Test Scene: a flat test level with a ramp, a step and a high ledge, with all 3 shapes dropped in.
//Without a NetworkManager every shape reads the same input, so they can be compared side by side.
//Players are spawned at runtime by ShapeTestSpawner (Mirror deactivates NetworkIdentity objects placed in a scene).
public static class ShapeTestSceneBuilder
{
    const string ScenePath = "Assets/_Scenes/ShapeTest.unity";

    [MenuItem("Friendshape/Scenes/Create Shape Test Scene")]
    public static void Create()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlayerPrefabBuilder.BlockSpritePath);
        if (sprite == null)
        {
            Debug.LogError("Friendshape: run Friendshape > Players > Build Missing Player Prefabs first.");
            return;
        }

        CreateCamera();

        var terrain = new GameObject("Terrain").transform;
        Color ground = new Color(0.32f, 0.34f, 0.4f);
        Block(terrain, sprite, ground, "Floor", new Vector2(0f, -0.5f), new Vector2(40f, 1f), 0f);
        Block(terrain, sprite, ground, "WallLeft", new Vector2(-20.5f, 6f), new Vector2(1f, 14f), 0f);
        Block(terrain, sprite, ground, "WallRight", new Vector2(20.5f, 6f), new Vector2(1f, 14f), 0f);
        Block(terrain, sprite, ground, "Ramp", new Vector2(4f, 0.9f), new Vector2(9f, 0.6f), 18f);
        Block(terrain, sprite, ground, "Step", new Vector2(13f, 0.75f), new Vector2(4f, 1.5f), 0f);
        Block(terrain, sprite, ground, "Ledge", new Vector2(-12f, 4f), new Vector2(7f, 0.6f), 0f);
        Block(terrain, sprite, ground, "Ceiling", new Vector2(0f, 13.5f), new Vector2(40f, 1f), 0f);

        //players start in the air so the first thing you see is the landing squish
        var spawner = new GameObject("ShapeTestSpawner").AddComponent<ShapeTestSpawner>();
        var so = new SerializedObject(spawner);
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("Friendshape: created " + ScenePath);
    }

    //batch mode: Unity.exe -batchmode -quit -executeMethod ShapeTestSceneBuilder.CreateBatch
    public static void CreateBatch()
    {
        Create();
    }

    static void CreateCamera()
    {
        var go = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 8f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.11f, 0.16f);
        go.transform.position = new Vector3(0f, 6f, -10f);
        go.AddComponent<AudioListener>();
    }

    static void Block(Transform parent, Sprite sprite, Color color, string name, Vector2 position, Vector2 size, float angle)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        go.transform.localScale = new Vector3(size.x, size.y, 1f);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
        if (rp != null && rp.default2DMaterial != null) sr.sharedMaterial = rp.default2DMaterial;

        go.AddComponent<BoxCollider2D>(); //1x1 sprite, so the collider follows the scale
    }

    static GameObject LoadPrefab(string shape)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabBuilder.PrefabPathFor(shape));
        if (prefab == null) Debug.LogError("Friendshape: missing prefab for " + shape);
        return prefab;
    }
}
