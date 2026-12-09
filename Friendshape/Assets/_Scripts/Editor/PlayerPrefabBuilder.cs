using System;
using System.IO;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

//Friendshape > Players menu: generates the placeholder sprites and one prefab per shape.
//Per-shape feel (squish + weight) lives in the presets below, edit them and use "Reset Player Prefabs".
public static class PlayerPrefabBuilder
{
    const string PrefabFolder = "Assets/_Prefabs/Players";
    const string SpriteFolder = "Assets/_Art/Sprites";
    const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";

    const string CirclePrefab = PrefabFolder + "/PF_CirclePlayer.prefab";
    const string SquarePrefab = PrefabFolder + "/PF_SquarePlayer.prefab";
    const string TrianglePrefab = PrefabFolder + "/PF_TrianglePlayer.prefab";

    const string CircleSpritePath = SpriteFolder + "/Sprite_Circle.png";
    const string SquareSpritePath = SpriteFolder + "/Sprite_Square.png";
    const string TriangleSpritePath = SpriteFolder + "/Sprite_Triangle.png";
    public const string BlockSpritePath = SpriteFolder + "/Sprite_Block.png";

    static readonly Color CircleColor = new Color(0.43f, 0.78f, 1f);
    static readonly Color SquareColor = new Color(1f, 0.72f, 0.42f);
    static readonly Color TriangleColor = new Color(0.62f, 0.9f, 0.55f);

    //triangle: inner (sharp) triangle circumradius + rounding radius. Used for both the sprite and the collider so they match exactly
    const float TriInnerRadius = 0.45f;
    const float TriRounding = 0.12f;
    //square: collider is a box of (1 - 2 * rounding) with an edge radius of rounding
    const float SquareRounding = 0.12f;

    [MenuItem("Friendshape/Players/Build Missing Player Prefabs")]
    public static void BuildMissing()
    {
        Build(false);
    }

    [MenuItem("Friendshape/Players/Reset Player Prefabs To Defaults")]
    public static void ResetAll()
    {
        if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Reset player prefabs",
                "Rebuilds the Square and Triangle prefabs from scratch and re-applies the squish presets and sprites to the Circle prefab (its movement values are kept).\n\nAny tweaks you made to those prefabs will be lost.",
                "Reset", "Cancel")) return;

        Build(true);
    }

    //batch mode: Unity.exe -batchmode -quit -executeMethod PlayerPrefabBuilder.BuildAllBatch
    public static void BuildAllBatch()
    {
        Build(true);
    }

    static void Build(bool reset)
    {
        EnsureFolder(PrefabFolder);
        EnsureFolder(SpriteFolder);

        Sprite circleSprite = WriteCircleSprite();
        Sprite squareSprite = WriteSquareSprite();
        Sprite triangleSprite = WriteTriangleSprite();
        WriteBlockSprite();

        if (reset || !File.Exists(CirclePrefab)) PatchCircle(circleSprite);
        if (reset || !File.Exists(SquarePrefab)) BuildSquare(squareSprite);
        if (reset || !File.Exists(TrianglePrefab)) BuildTriangle(triangleSprite);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Friendshape: player prefabs are up to date in " + PrefabFolder);
    }

    // ---------------------------------------------------------------- prefabs

    static void PatchCircle(Sprite sprite)
    {
        if (!File.Exists(CirclePrefab)) { BuildCircle(sprite); return; }

        GameObject root = PrefabUtility.LoadPrefabContents(CirclePrefab);
        try
        {
            SpriteRenderer sr = root.GetComponentInChildren<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = CircleColor;

            Squish2D squish = root.GetComponent<Squish2D>();
            SetSquish(squish, new SquishPreset
            {
                stiffness = 180f, dampingRatio = 0.22f, maxCompression = 0.4f, maxStretch = 0.25f,
                impactThreshold = 3f, kickStrength = 0.05f, takeoffKick = 0.03f,
                colliderShrink = 0.5f, applyRoll = true, matchBodyRotation = false, anchorExtent = 0.5f
            });

            PrefabUtility.SaveAsPrefabAsset(root, CirclePrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void BuildCircle(Sprite sprite)
    {
        GameObject root = NewPlayerRoot("PF_CirclePlayer", out Transform visuals);
        var col = root.AddComponent<CircleCollider2D>();
        col.radius = 0.5f;

        ConfigureBody(root, 5f, 2.5f, 0.02f, 0.05f, false);
        Squish2D squish = AddNetworkAndSquish(root);
        var controller = root.AddComponent<CircleController>();

        SetVisual(visuals, sprite, CircleColor);
        Set(controller, ("inputActions", LoadInput()), ("minJumpSpeed", 3f), ("maxJumpSpeed", 8f), ("friction", 0.25f), ("bounciness", 0.2f));
        SetSquish(squish, new SquishPreset
        {
            stiffness = 180f, dampingRatio = 0.22f, maxCompression = 0.4f, maxStretch = 0.25f,
            impactThreshold = 3f, kickStrength = 0.05f, takeoffKick = 0.03f,
            colliderShrink = 0.5f, applyRoll = true, matchBodyRotation = false, anchorExtent = 0.5f
        });

        Save(root, CirclePrefab);
    }

    static void BuildSquare(Sprite sprite)
    {
        GameObject root = NewPlayerRoot("PF_SquarePlayer", out Transform visuals);
        var col = root.AddComponent<BoxCollider2D>();
        col.size = Vector2.one * (1f - 2f * SquareRounding);
        col.edgeRadius = SquareRounding;

        ConfigureBody(root, 5f, 2.5f, 0f, 0f, false);
        Squish2D squish = AddNetworkAndSquish(root);
        var controller = root.AddComponent<SquareController>();

        SetVisual(visuals, sprite, SquareColor);
        Set(controller, ("inputActions", LoadInput()), ("minJumpSpeed", 3f), ("maxJumpSpeed", 8f));
        //medium: firmer spring than the circle, still visibly squashes
        SetSquish(squish, new SquishPreset
        {
            stiffness = 300f, dampingRatio = 0.35f, maxCompression = 0.35f, maxStretch = 0.2f,
            impactThreshold = 3.5f, kickStrength = 0.045f, takeoffKick = 0.025f,
            colliderShrink = 0.4f, applyRoll = false, matchBodyRotation = true, anchorExtent = 0.5f
        });

        Save(root, SquarePrefab);
    }

    static void BuildTriangle(Sprite sprite)
    {
        GameObject root = NewPlayerRoot("PF_TrianglePlayer", out Transform visuals);
        var col = root.AddComponent<PolygonCollider2D>();
        col.SetPath(0, TriangleOutline());

        ConfigureBody(root, 6f, 3f, 0f, 1f, false);
        Squish2D squish = AddNetworkAndSquish(root);
        var controller = root.AddComponent<TriangleController>();

        SetVisual(visuals, sprite, TriangleColor);
        //heavy and clunky: short hop, slow labored tumble
        Set(controller, ("inputActions", LoadInput()), ("mass", 6f), ("gravityScale", 3f), ("minJumpSpeed", 3f), ("maxJumpSpeed", 7f),
            ("tumbleSpeed", 720f), ("tumbleAcceleration", 5000f), ("friction", 2f));
        SetSquish(squish, new SquishPreset
        {
            stiffness = 420f, dampingRatio = 0.5f, maxCompression = 0.25f, maxStretch = 0.15f,
            impactThreshold = 4f, kickStrength = 0.035f, takeoffKick = 0.02f,
            colliderShrink = 0f, applyRoll = false, matchBodyRotation = true, anchorExtent = 0.35f
        });

        Save(root, TrianglePrefab);
    }

    static GameObject NewPlayerRoot(string name, out Transform visuals)
    {
        var root = new GameObject(name);

        var pivot = new GameObject("SquishPivot");
        pivot.transform.SetParent(root.transform, false);

        var vis = new GameObject("Visuals");
        vis.transform.SetParent(pivot.transform, false);
        var sr = vis.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 10;
        RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
        if (rp != null && rp.default2DMaterial != null) sr.sharedMaterial = rp.default2DMaterial;

        visuals = vis.transform;
        return root;
    }

    //mirrors what the controllers apply in Awake so the prefab reads the same in the inspector
    static void ConfigureBody(GameObject root, float mass, float gravity, float linearDamping, float angularDamping, bool freezeRotation)
    {
        var rb = root.AddComponent<Rigidbody2D>();
        rb.mass = mass;
        rb.gravityScale = gravity;
        rb.linearDamping = linearDamping;
        rb.angularDamping = angularDamping;
        rb.freezeRotation = freezeRotation;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
    }

    static Squish2D AddNetworkAndSquish(GameObject root)
    {
        root.AddComponent<NetworkIdentity>();

        var nt = root.AddComponent<NetworkTransformReliable>();
        nt.target = root.transform;
        nt.syncDirection = SyncDirection.ClientToServer;
        nt.syncPosition = true;
        nt.syncRotation = true;
        nt.syncScale = false;

        var squish = root.AddComponent<Squish2D>();
        Transform pivot = root.transform.GetChild(0);
        Set(squish, ("squishPivot", pivot), ("rollArt", pivot.GetChild(0)));
        return squish;
    }

    static void SetVisual(Transform visuals, Sprite sprite, Color color)
    {
        var sr = visuals.GetComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
    }

    static void Save(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
    }

    static InputActionAsset LoadInput()
    {
        var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputAssetPath);
        if (asset == null) Debug.LogError("Friendshape: input actions asset not found at " + InputAssetPath);
        return asset;
    }

    // ---------------------------------------------------------------- squish presets

    struct SquishPreset
    {
        public float stiffness, dampingRatio, maxCompression, maxStretch;
        public float impactThreshold, kickStrength, takeoffKick, colliderShrink, anchorExtent;
        public bool applyRoll, matchBodyRotation;
    }

    static void SetSquish(Squish2D squish, SquishPreset p)
    {
        Set(squish,
            ("stiffness", p.stiffness), ("dampingRatio", p.dampingRatio),
            ("maxCompression", p.maxCompression), ("maxStretch", p.maxStretch),
            ("impactThreshold", p.impactThreshold), ("kickStrength", p.kickStrength),
            ("takeoffKick", p.takeoffKick), ("colliderShrink", p.colliderShrink),
            ("applyRoll", p.applyRoll), ("matchBodyRotation", p.matchBodyRotation),
            ("anchorExtent", p.anchorExtent), ("anchorToSurface", true), ("detectTakeoff", true));
    }

    //sets private [SerializeField] fields by name
    static void Set(UnityEngine.Object target, params (string name, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (name, value) in values)
        {
            SerializedProperty prop = so.FindProperty(name);
            if (prop == null) { Debug.LogWarning($"Friendshape: {target.GetType().Name} has no serialized field '{name}'"); continue; }

            switch (value)
            {
                case float f: prop.floatValue = f; break;
                case int i: prop.intValue = i; break;
                case bool b: prop.boolValue = b; break;
                case UnityEngine.Object o: prop.objectReferenceValue = o; break;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------------------------------------------------------------- shapes

    static Vector2[] TriangleInnerVertices()
    {
        var v = new Vector2[3];
        for (int i = 0; i < 3; i++)
        {
            float a = (90f + 120f * i) * Mathf.Deg2Rad; //apex up, counter-clockwise, centroid at the origin
            v[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * TriInnerRadius;
        }
        return v;
    }

    //the inner triangle grown by TriRounding: straight edges plus a quarter-ish arc at every corner
    static Vector2[] TriangleOutline()
    {
        Vector2[] inner = TriangleInnerVertices();
        const int arcSegments = 5;
        var points = new Vector2[3 * (arcSegments + 1)];
        int n = 0;

        for (int i = 0; i < 3; i++)
        {
            float start = 30f + 120f * i; //normal of the edge before this corner
            for (int s = 0; s <= arcSegments; s++)
            {
                float a = (start + 120f * s / arcSegments) * Mathf.Deg2Rad;
                points[n++] = inner[i] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * TriRounding;
            }
        }
        return points;
    }

    // ---------------------------------------------------------------- sprites

    static Sprite WriteCircleSprite()
    {
        return WriteSprite(CircleSpritePath, 256, p => p.magnitude - 0.5f, new Vector2(0.15f, 0.07f), 0.075f);
    }

    static Sprite WriteSquareSprite()
    {
        float half = 0.5f - SquareRounding;
        return WriteSprite(SquareSpritePath, 256, p =>
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x) - half, Mathf.Abs(p.y) - half);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - SquareRounding;
        }, new Vector2(0.15f, 0.07f), 0.075f);
    }

    static Sprite WriteTriangleSprite()
    {
        Vector2[] inner = TriangleInnerVertices();
        return WriteSprite(TriangleSpritePath, 320, p => PolygonDistance(p, inner) - TriRounding, new Vector2(0.11f, -0.02f), 0.06f);
    }

    static void WriteBlockSprite()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var pixels = new Color[16];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        tex.SetPixels(pixels);
        SavePng(tex, BlockSpritePath, 4f);
    }

    //body (white), a slightly darker outline and two eyes, so rotation is readable while rolling/tumbling. Tint with the SpriteRenderer color
    static Sprite WriteSprite(string path, int size, Func<Vector2, float> sdf, Vector2 eyeOffset, float eyeRadius)
    {
        const float ppu = 256f;
        const float outlineWidth = 0.035f;

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f - size * 0.5f) / ppu, (y + 0.5f - size * 0.5f) / ppu);
                float d = sdf(p);

                float alpha = Mathf.Clamp01(0.5f - d * ppu);
                float outline = Mathf.Clamp01((d + outlineWidth) * ppu + 0.5f);
                float shade = Mathf.Lerp(1f, 0.72f, outline);

                float eyes = 0f;
                for (int e = -1; e <= 1; e += 2)
                {
                    var center = new Vector2(eyeOffset.x * e, eyeOffset.y);
                    eyes = Mathf.Max(eyes, Mathf.Clamp01(0.5f - ((p - center).magnitude - eyeRadius) * ppu));
                }
                shade = Mathf.Lerp(shade, 0.12f, eyes);

                pixels[y * size + x] = new Color(shade, shade, shade, alpha);
            }
        }

        tex.SetPixels(pixels);
        return SavePng(tex, path, ppu);
    }

    static Sprite SavePng(Texture2D tex, string assetPath, float ppu)
    {
        string full = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
        File.WriteAllBytes(full, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = ppu;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    //signed distance to a polygon (negative inside)
    static float PolygonDistance(Vector2 p, Vector2[] v)
    {
        float d = Vector2.Dot(p - v[0], p - v[0]);
        float sign = 1f;

        for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
        {
            Vector2 e = v[j] - v[i];
            Vector2 w = p - v[i];
            Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
            d = Mathf.Min(d, Vector2.Dot(b, b));

            bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
        }
        return sign * Mathf.Sqrt(d);
    }

    public static void EnsureFolder(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    public static string PrefabPathFor(string shape)
    {
        switch (shape)
        {
            case "Circle": return CirclePrefab;
            case "Square": return SquarePrefab;
            default: return TrianglePrefab;
        }
    }
}
