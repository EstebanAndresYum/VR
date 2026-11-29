using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VR.DualDialHapticPuzzle;

namespace VR.CrowbarPuzzle.Editor
{
    public static class VrIntegrationValidation
    {
        private const string CrowbarScene = "Assets/Scenes/CrowbarProjectionVR.unity";
        private const string DialScene = "Assets/Scenes/DualDialHapticPuzzle.unity";
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        // Run in a disposable checkout: scene checks change unsaved editor-world objects.
        public static void Run()
        {
            try
            {
                CheckGuids();
                EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
                string[] enabled = scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
                Require(enabled.Length >= 2 && enabled[0] == CrowbarScene && enabled[1] == DialScene,
                    "Build order must be crowbar followed by dual dial.");

                Scene crowbar = OpenAndCheck(CrowbarScene);
                CrowbarProjectionPuzzle puzzle = Find<CrowbarProjectionPuzzle>(crowbar);
                CrowbarSceneProgression progression = puzzle.GetComponent<CrowbarSceneProgression>();
                Require(progression != null && progression.enabled, "Crowbar scene progression is missing.");
                SerializedObject settings = new SerializedObject(progression);
                Require(settings.FindProperty("nextScene").stringValue == "DualDialHapticPuzzle",
                    "Crowbar completion must target the dual dial scene.");
                settings = new SerializedObject(puzzle);
                Require(settings.FindProperty("hmdCamera").objectReferenceValue != null, "HMD camera is missing.");
                Require(settings.FindProperty("fragmentObjects").arraySize == 3, "Expected three crowbar fragments.");
                Require(settings.FindProperty("completedCrowbar").objectReferenceValue != null,
                    "Completed crowbar is missing.");

                // Exercise completion/reset without starting coroutines or touching XR hardware.
                progression.enabled = false;
                int completions = 0;
                puzzle.Completed.AddListener(() => completions++);
                puzzle.ResetPuzzle();
                puzzle.CompletePuzzle();
                puzzle.CompletePuzzle();
                Require(puzzle.IsCompleted && completions == 1, "Crowbar completion must fire once.");
                puzzle.ResetPuzzle();
                Require(!puzzle.IsCompleted, "Crowbar reset failed.");
                Debug.Log("[VRIntegration] PASS crowbar scene, completion and reset");

                Scene dialScene = OpenAndCheck(DialScene);
                DualDialPuzzleManager manager = Find<DualDialPuzzleManager>(dialScene);
                SerializedObject managerSettings = new SerializedObject(manager);
                DialInteraction left = (DialInteraction)managerSettings.FindProperty("leftDial").objectReferenceValue;
                DialInteraction right = (DialInteraction)managerSettings.FindProperty("rightDial").objectReferenceValue;
                Require(left != null && right != null && left != right, "Two independent dials are required.");
                foreach (DialInteraction dial in new[] { left, right })
                {
                    SerializedObject dialSettings = new SerializedObject(dial);
                    foreach (string field in new[] { "trackingOrigin", "dialVisual", "handleCollider" })
                        Require(dialSettings.FindProperty(field).objectReferenceValue != null,
                            $"{dial.name}: missing {field}.");
                    typeof(DialInteraction).GetMethod("Awake", PrivateInstance).Invoke(dial, null);
                    typeof(DialInteraction).GetProperty("IsTracked").GetSetMethod(true)
                        .Invoke(dial, new object[] { true });
                }

                // Use the real manager's alignment/completion path with a zero hold for an editor-world check.
                Set(manager, "requiredHoldSeconds", 0f);
                Set(left, "currentAngle", managerSettings.FindProperty("leftTargetAngle").floatValue);
                Set(right, "currentAngle", managerSettings.FindProperty("rightTargetAngle").floatValue);
                typeof(DualDialPuzzleManager).GetMethod("LateUpdate", PrivateInstance).Invoke(manager, null);
                Require(manager.IsCompleted, "Aligned dials did not complete.");
                Require(!(bool)Get(left, "interactionEnabled") && !(bool)Get(right, "interactionEnabled"),
                    "Completed dials must lock.");
                manager.ResetPuzzle();
                Require(!manager.IsCompleted && (bool)Get(left, "interactionEnabled") &&
                    (bool)Get(right, "interactionEnabled"), "Dial reset must unlock both dials.");
                Debug.Log("[VRIntegration] PASS dial bindings, alignment, completion and reset");

                MethodInfo addDial = typeof(VR.DualDialHapticPuzzle.Editor.DualDialPuzzleSceneBuilder)
                    .GetMethod("AddSceneToBuildSettings", BindingFlags.NonPublic | BindingFlags.Static);
                addDial.Invoke(null, new object[] { DialScene });
                Require(EditorBuildSettings.scenes.Select(scene => scene.path)
                    .SequenceEqual(scenes.Select(scene => scene.path)), "Dial builder changed scene order.");
                EditorBuildSettings.scenes = scenes;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Debug.Log("[VRIntegration] PASS editor-world checks; test scenes were not saved.");
                if (Application.isBatchMode) VrIntegrationPlaySmoke.Start();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        private static void CheckGuids()
        {
            Dictionary<string, string> seen = new Dictionary<string, string>();
            foreach (string meta in Directory.GetFiles("Assets", "*.meta", SearchOption.AllDirectories))
            {
                Match match = Regex.Match(File.ReadAllText(meta), "^guid: ([a-f0-9]{32})", RegexOptions.Multiline);
                Require(match.Success, $"Missing GUID in {meta}.");
                string guid = match.Groups[1].Value;
                Require(!seen.ContainsKey(guid), $"Duplicate GUID {guid}: {meta}.");
                seen.Add(guid, meta);
            }
            Debug.Log($"[VRIntegration] PASS {seen.Count} unique asset GUIDs");
        }

        private static Scene OpenAndCheck(string path)
        {
            foreach (string guid in Regex.Matches(File.ReadAllText(path), "guid: ([a-f0-9]{32})")
                .Cast<Match>().Select(match => match.Groups[1].Value).Distinct())
                if (!guid.StartsWith("0000000000000000"))
                    Require(!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)),
                        $"Missing asset GUID {guid} in {path}.");
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject) == 0,
                    $"Missing script on {child.name} in {path}.");
            return scene;
        }

        private static T Find<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, PrivateInstance).SetValue(target, value);

        private static object Get(object target, string field) =>
            target.GetType().GetField(field, PrivateInstance).GetValue(target);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    // Domain reloads during Enter/Exit Play Mode; SessionState keeps this opt-in smoke test alive.
    [InitializeOnLoad]
    internal static class VrIntegrationPlaySmoke
    {
        private const string StateKey = "VRIntegration.PlaySmoke";
        private const string StartedKey = "VRIntegration.PlaySmokeStarted";
        private const string XrInitKey = "VRIntegration.XrInit";
        private const string ExceptionsKey = "VRIntegration.Exceptions";
        private const string ScenesKey = "VRIntegration.BuildScenes";
        private const string FolderKey = "VRIntegration.TemporaryScenes";

        [Serializable]
        private sealed class SceneList
        {
            public string[] paths;
            public bool[] enabled;
        }

        static VrIntegrationPlaySmoke()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Application.logMessageReceived += CountExceptions;
        }

        public static void Start()
        {
            EditorBuildSettingsScene[] original = EditorBuildSettings.scenes;
            SessionState.SetString(ScenesKey, JsonUtility.ToJson(new SceneList
            {
                paths = original.Select(scene => scene.path).ToArray(),
                enabled = original.Select(scene => scene.enabled).ToArray()
            }));
            string folder = "Assets/Generated/IntegrationSmoke_" + Guid.NewGuid().ToString("N");
            SessionState.SetString(FolderKey, folder);
            AssetDatabase.CreateFolder("Assets/Generated", Path.GetFileName(folder));
            string[] sceneNames = { "CrowbarProjectionVR", "DualDialHapticPuzzle" };
            foreach (string sceneName in sceneNames)
            {
                Scene scene = EditorSceneManager.OpenScene($"Assets/Scenes/{sceneName}.unity", OpenSceneMode.Single);
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.GetComponentInChildren<OVRManager>(true) != null)
                    {
                        UnityEngine.Object.DestroyImmediate(root);
                        continue;
                    }
                    foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        string typeName = behaviour.GetType().FullName;
                        if (typeName.StartsWith("Oculus.") || typeName.StartsWith("Meta.") || typeName.StartsWith("OVR"))
                            behaviour.enabled = false;
                    }
                }
                if (!EditorSceneManager.SaveScene(scene, $"{folder}/{sceneName}.unity"))
                    throw new InvalidOperationException("Could not save the hardware-free smoke scene.");
            }
            EditorBuildSettings.scenes = sceneNames.Select(name =>
                new EditorBuildSettingsScene($"{folder}/{name}.unity", true)).ToArray();
            EditorSceneManager.OpenScene($"{folder}/CrowbarProjectionVR.unity", OpenSceneMode.Single);

            UnityEngine.XR.Management.XRGeneralSettings xr = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (xr != null)
            {
                SessionState.SetBool(XrInitKey, xr.InitManagerOnStart);
                xr.InitManagerOnStart = false;
            }
            SessionState.SetString(StateKey, "crowbar");
            SessionState.SetFloat(StartedKey, (float)EditorApplication.timeSinceStartup);
            SessionState.SetInt(ExceptionsKey, 0);
            EditorApplication.EnterPlaymode();
        }

        private static void CountExceptions(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Exception && SessionState.GetString(StateKey, "") != "")
                SessionState.SetInt(ExceptionsKey, SessionState.GetInt(ExceptionsKey, 0) + 1);
        }

        private static void Tick()
        {
            string state = SessionState.GetString(StateKey, "");
            if (state == "") return;
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartedKey, 0f) > 90f)
            {
                Debug.LogError("[VRIntegration] Scene progression smoke test timed out.");
                EditorApplication.Exit(1);
                return;
            }
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;

            if (state == "crowbar")
            {
                CrowbarProjectionPuzzle puzzle = UnityEngine.Object.FindFirstObjectByType<CrowbarProjectionPuzzle>();
                if (puzzle == null) return;
                puzzle.CompletePuzzle();
                SessionState.SetString(StateKey, "dial");
            }
            else if (state == "dial" && SceneManager.GetActiveScene().name == "DualDialHapticPuzzle")
            {
                if (UnityEngine.Object.FindFirstObjectByType<DualDialPuzzleManager>() == null)
                {
                    Debug.LogError("[VRIntegration] Dial scene loaded without its puzzle manager.");
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("[VRIntegration] PASS Play Mode: crowbar completion loaded dual dial using hardware-free scene copies.");
                SessionState.SetString(StateKey, "exit");
                EditorApplication.ExitPlaymode();
            }
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode ||
                SessionState.GetString(StateKey, "") != "exit") return;

            SessionState.EraseString(StateKey);
            SceneList original = JsonUtility.FromJson<SceneList>(SessionState.GetString(ScenesKey, ""));
            EditorBuildSettings.scenes = original.paths.Select((path, index) =>
                new EditorBuildSettingsScene(path, original.enabled[index])).ToArray();
            UnityEngine.XR.Management.XRGeneralSettings xr = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (xr != null) xr.InitManagerOnStart = SessionState.GetBool(XrInitKey, true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(SessionState.GetString(FolderKey, ""));
            if (SessionState.GetInt(ExceptionsKey, 0) != 0)
            {
                Debug.LogError("[VRIntegration] Play Mode raised an exception; inspect the validation log.");
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("[VRIntegration] ALL CHECKS PASSED; HMD interaction and motor output remain manual checks.");
            EditorApplication.Exit(0);
        }
    }
}
