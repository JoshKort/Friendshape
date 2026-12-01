#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Performs a quick integration check of the FriendShape prototype before a demo or build.
/// This editor-only tool does not change the scene or ship with the final game.
/// </summary>
public static class FriendShapePrototypeValidator
{
    private const string PrototypeScenePath = "Assets/Scenes/TestRun.unity";

    [MenuItem("Tools/FriendShape/Validate Prototype")]
    public static void ValidatePrototype()
    {
        ValidationReport report = new ValidationReport();
        ValidateBuildSettings(report);

        if (!File.Exists(PrototypeScenePath))
        {
            report.Fail($"Prototype scene was not found at {PrototypeScenePath}.");
            report.Print();
            return;
        }

        Scene scene = SceneManager.GetSceneByPath(PrototypeScenePath);
        bool openedByValidator = false;

        try
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(PrototypeScenePath, OpenSceneMode.Additive);
                openedByValidator = true;
            }

            ValidateScene(scene, report);
        }
        finally
        {
            // Close only the scene opened by this tool. This also works when the
            // developer currently has an unsaved Untitled scene open.
            if (openedByValidator && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
        }

        report.Print();
    }

    private static void ValidateBuildSettings(ValidationReport report)
    {
        EditorBuildSettingsScene prototypeScene = EditorBuildSettings.scenes
            .FirstOrDefault(scene => scene.path == PrototypeScenePath);

        if (prototypeScene == null)
            report.Fail("TestRun is missing from Build Settings.");
        else if (!prototypeScene.enabled)
            report.Fail("TestRun exists in Build Settings but is disabled.");
        else
            report.Pass("TestRun is enabled in Build Settings.");
    }

    private static void ValidateScene(Scene scene, ValidationReport report)
    {
        List<GameObject> objects = GetAllObjects(scene);
        ValidateMissingScripts(objects, report);

        PlayerShapeShift[] shapeShifters = FindComponents<PlayerShapeShift>(objects);
        PlayerController[] controllers = FindComponents<PlayerController>(objects);
        PressurePlate[] plates = FindComponents<PressurePlate>(objects);
        MovingWall[] walls = FindComponents<MovingWall>(objects);
        Traps[] traps = FindComponents<Traps>(objects);
        LevelExit[] exits = FindComponents<LevelExit>(objects);

        ValidateCount("PlayerShapeShift", shapeShifters.Length, 1, report);
        ValidateCount("PlayerController", controllers.Length, 1, report);
        ValidateCount("PressurePlate", plates.Length, 1, report);
        ValidateCount("MovingWall", walls.Length, 1, report);
        ValidateCount("Traps", traps.Length, 1, report);
        ValidateCount("LevelExit", exits.Length, 1, report);

        if (shapeShifters.Length > 0)
            ValidatePlayer(shapeShifters[0], report);

        foreach (PressurePlate plate in plates)
        {
            if (plate.wall == null)
                report.Fail($"Pressure plate '{plate.name}' has no MovingWall assigned.");
            else
                report.Pass($"Pressure plate '{plate.name}' is connected to '{plate.wall.name}'.");
        }

        foreach (MovingWall wall in walls)
        {
            if (wall.GetComponent<Rigidbody2D>() == null || wall.GetComponent<Collider2D>() == null)
                report.Fail($"Moving wall '{wall.name}' needs both Rigidbody2D and Collider2D.");
        }

        if (exits.Length > 0 && string.IsNullOrWhiteSpace(exits[0].nextLevelName))
            report.Warn("ExitDoor has no nextLevelName. This is acceptable for the current one-level prototype.");
    }

    private static void ValidatePlayer(PlayerShapeShift player, ValidationReport report)
    {
        if (player.GetComponent<PlayerController>() == null)
            report.Fail("PlayerShapeShift and PlayerController are not on the same player object.");

        if (player.GetComponent<Rigidbody2D>() == null)
            report.Fail("The player is missing Rigidbody2D.");

        if (player.shapes == null || player.shapes.Length == 0)
        {
            report.Fail("The player has no shape data configured.");
            return;
        }

        HashSet<PlayerShapeShift.Shape> configuredShapes = new HashSet<PlayerShapeShift.Shape>();

        foreach (PlayerShapeShift.ShapeData data in player.shapes)
        {
            if (!configuredShapes.Add(data.shape))
                report.Fail($"Shape '{data.shape}' is configured more than once.");

            if (data.visual == null)
                report.Fail($"Shape '{data.shape}' has no visual object assigned.");

            if (data.moveSpeed <= 0f || data.jumpForce <= 0f)
                report.Fail($"Shape '{data.shape}' must have positive movement values.");
        }

        foreach (PlayerShapeShift.Shape shape in System.Enum.GetValues(typeof(PlayerShapeShift.Shape)))
        {
            if (!configuredShapes.Contains(shape))
                report.Fail($"Shape '{shape}' is missing from the player configuration.");
        }

        if (configuredShapes.Count == 3)
            report.Pass("Square, Circle, and Triangle are configured on the player.");
    }

    private static void ValidateMissingScripts(IEnumerable<GameObject> objects, ValidationReport report)
    {
        int missingCount = objects.Sum(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount);

        if (missingCount == 0)
            report.Pass("No missing MonoBehaviour scripts were found in TestRun.");
        else
            report.Fail($"TestRun contains {missingCount} missing script reference(s).");
    }

    private static List<GameObject> GetAllObjects(Scene scene)
    {
        List<GameObject> objects = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            objects.AddRange(root.GetComponentsInChildren<Transform>(true).Select(item => item.gameObject));
        return objects;
    }

    private static T[] FindComponents<T>(IEnumerable<GameObject> objects) where T : Component
    {
        return objects.Select(item => item.GetComponent<T>())
            .Where(component => component != null)
            .ToArray();
    }

    private static void ValidateCount(string componentName, int actual, int minimum, ValidationReport report)
    {
        if (actual >= minimum)
            report.Pass($"Found {actual} {componentName} component(s).");
        else
            report.Fail($"Expected at least {minimum} {componentName} component(s), but found {actual}.");
    }

    private sealed class ValidationReport
    {
        private readonly List<string> messages = new List<string>();
        private int passed;
        private int warnings;
        private int failures;

        public void Pass(string message)
        {
            passed++;
            messages.Add($"PASS: {message}");
        }

        public void Warn(string message)
        {
            warnings++;
            messages.Add($"WARN: {message}");
        }

        public void Fail(string message)
        {
            failures++;
            messages.Add($"FAIL: {message}");
        }

        public void Print()
        {
            string details = string.Join("\n", messages);
            string summary = $"FriendShape validation finished: {passed} passed, {warnings} warning(s), {failures} failure(s).";

            if (failures > 0)
                Debug.LogError($"[FriendShape QA] {summary}\n{details}");
            else if (warnings > 0)
                Debug.LogWarning($"[FriendShape QA] {summary}\n{details}");
            else
                Debug.Log($"[FriendShape QA] {summary}\n{details}");
        }
    }
}
#endif
