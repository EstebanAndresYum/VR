using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Oculus.Interaction.Input;
using Oculus.Interaction.Locomotion;

namespace VR.DualDialHapticPuzzle.Editor
{
    public static class DualDialPuzzleSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/DualDialHapticPuzzle.unity";
        private const string CameraRigPrefabPath =
            "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";
        private const string InteractionRigPrefabPath =
            "Packages/com.meta.xr.sdk.interaction.ovr/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab";
        private const string GeneratedMaterialsPath = "Assets/Generated/DualDialHapticPuzzle/Materials";

        [MenuItem("Tools/VR Puzzle/Build Dual Dial Haptic Scene")]
        public static void Build()
        {
            GameObject cameraRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefabPath);
            GameObject interactionRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InteractionRigPrefabPath);
            if (cameraRigPrefab == null || interactionRigPrefab == null)
            {
                throw new System.InvalidOperationException(
                    "Meta XR camera or interaction rig prefab was not found. " +
                    "Wait for Package Manager to finish importing Meta XR SDK, then try again.");
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateLighting();

            GameObject cameraRig = (GameObject)PrefabUtility.InstantiatePrefab(cameraRigPrefab, scene);
            cameraRig.name = "OVRCameraRig";
            cameraRig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            // Layout heights below are relative to the initial eye-level origin.
            SerializedObject rigManager = new SerializedObject(cameraRig.GetComponent<OVRManager>());
            rigManager.FindProperty("_trackingOriginType").intValue = (int)OVRManager.TrackingOrigin.EyeLevel;
            rigManager.ApplyModifiedPropertiesWithoutUndo();

            GameObject interactionRig =
                (GameObject)PrefabUtility.InstantiatePrefab(interactionRigPrefab, scene);
            interactionRig.name = "OVRComprehensiveInteractionRig";
            interactionRig.transform.SetParent(cameraRig.transform, false);

            Camera hmdCamera = FindHmdCamera(cameraRig);
            if (hmdCamera == null)
            {
                throw new System.InvalidOperationException("No camera was found under OVRCameraRig.");
            }

            hmdCamera.tag = "MainCamera";
            hmdCamera.nearClipPlane = 0.05f;
            ConfigureInteractionRig(cameraRig, interactionRig, hmdCamera);

            Transform trackingSpace = cameraRig.transform.Find("TrackingSpace");
            if (trackingSpace == null)
            {
                throw new System.InvalidOperationException("OVRCameraRig TrackingSpace was not found.");
            }

            Material dialMaterial = CreateMaterial("DialFace.mat", new Color(0.22f, 0.23f, 0.29f));
            Material pointerMaterial = CreateMaterial("DialPointer.mat", new Color(0.83f, 0.82f, 0.78f));
            DialInteraction leftDial = CreateDial(
                "Left Dial", new Vector3(-0.15f, -0.25f, 0.4f),
                trackingSpace, InputDeviceCharacteristics.Left, dialMaterial, pointerMaterial);
            DialInteraction rightDial = CreateDial(
                "Right Dial", new Vector3(0.15f, -0.25f, 0.4f),
                trackingSpace, InputDeviceCharacteristics.Right, dialMaterial, pointerMaterial);

            GameObject managerObject = new GameObject("Dual Dial Puzzle Manager");
            SceneManager.MoveGameObjectToScene(managerObject, scene);
            DualDialPuzzleManager manager = managerObject.AddComponent<DualDialPuzzleManager>();
            SerializedObject serializedManager = new SerializedObject(manager);
            serializedManager.FindProperty("leftDial").objectReferenceValue = leftDial;
            serializedManager.FindProperty("rightDial").objectReferenceValue = rightDial;
            serializedManager.FindProperty("leftTargetAngle").floatValue = 70f;
            serializedManager.FindProperty("rightTargetAngle").floatValue = 120f;
            serializedManager.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            SceneAsset sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Selection.activeObject = sceneAsset;
            EditorGUIUtility.PingObject(sceneAsset);
            Debug.Log($"Dual-dial haptic puzzle scene created at {ScenePath}");
        }

        [MenuItem("Tools/VR Puzzle/Repair Dual Dial XR References")]
        public static void RepairActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorApplication.isPlaying)
                throw new System.InvalidOperationException("Open the DualDialHapticPuzzle scene outside Play mode first.");

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                OVRCameraRig rig = root.GetComponentInChildren<OVRCameraRig>(true);
                if (rig == null) continue;
                OVRCameraRigRef rigReference = rig.GetComponentInChildren<OVRCameraRigRef>(true);
                if (rigReference == null) continue;
                Camera camera = FindHmdCamera(rig.gameObject);
                ConfigureInteractionRig(rig.gameObject, rigReference.gameObject, camera);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("Dual dial XR camera references repaired; stationary locomotion disabled.");
                return;
            }
            throw new System.InvalidOperationException("No camera rig and interaction rig were found in the scene.");
        }

        private static void ConfigureInteractionRig(GameObject cameraRig, GameObject interactionRig, Camera camera)
        {
            OVRCameraRig rig = cameraRig.GetComponent<OVRCameraRig>();
            if (rig == null || camera == null)
                throw new System.InvalidOperationException("Camera rig and HMD camera are required.");

            OVRCameraRigRef[] references = interactionRig.GetComponentsInChildren<OVRCameraRigRef>(true);
            if (references.Length == 0)
                throw new System.InvalidOperationException("Interaction rig has no OVRCameraRigRef.");
            foreach (OVRCameraRigRef reference in references)
            {
                SerializedObject serialized = new SerializedObject(reference);
                serialized.FindProperty("_ovrCameraRig").objectReferenceValue = rig;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(reference);
            }

            foreach (FirstPersonLocomotor locomotor in interactionRig.GetComponentsInChildren<FirstPersonLocomotor>(true))
            {
                SerializedObject serialized = new SerializedObject(locomotor);
                serialized.FindProperty("_playerEyes").objectReferenceValue = camera.transform;
                serialized.FindProperty("_playerOrigin").objectReferenceValue = cameraRig.transform;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(locomotor);
                // This scene is a stationary puzzle with no floor. The prefab's
                // locomotor applies gravity and would move the rig out of reach.
                locomotor.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(locomotor.gameObject);
            }
        }

        private static Camera FindHmdCamera(GameObject cameraRig)
        {
            Camera[] cameras = cameraRig.GetComponentsInChildren<Camera>(true);
            foreach (Camera candidate in cameras)
            {
                if (candidate.name == "CenterEyeAnchor")
                {
                    return candidate;
                }
            }

            return cameras.Length > 0 ? cameras[0] : null;
        }

        private static DialInteraction CreateDial(
            string objectName,
            Vector3 position,
            Transform trackingOrigin,
            InputDeviceCharacteristics hand,
            Material faceMaterial,
            Material pointerMaterial)
        {
            GameObject pivot = new GameObject(objectName);
            pivot.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 180f, 0f));
            pivot.transform.localScale = Vector3.one * 0.65f;

            GameObject face = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            face.name = "Dial Face";
            face.transform.SetParent(pivot.transform, false);
            face.transform.localScale = new Vector3(0.34f, 0.34f, 0.055f);
            face.GetComponent<Renderer>().sharedMaterial = faceMaterial;

            GameObject visual = new GameObject("Rotating Pointer");
            visual.transform.SetParent(pivot.transform, false);

            GameObject pointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pointer.name = "Pointer";
            pointer.transform.SetParent(visual.transform, false);
            pointer.transform.localPosition = new Vector3(0f, 0.06f, 0.045f);
            pointer.transform.localScale = new Vector3(0.035f, 0.12f, 0.025f);
            pointer.GetComponent<Renderer>().sharedMaterial = pointerMaterial;

            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hub.name = "Crank Handle";
            hub.transform.SetParent(visual.transform, false);
            hub.transform.localPosition = new Vector3(0f, 0.12f, 0.11f);
            hub.transform.localScale = new Vector3(0.065f, 0.065f, 0.15f);
            hub.GetComponent<Renderer>().sharedMaterial = pointerMaterial;
            Object.DestroyImmediate(hub.GetComponent<SphereCollider>());
            hub.AddComponent<BoxCollider>();

            DialInteraction dial = pivot.AddComponent<DialInteraction>();
            SerializedObject serializedDial = new SerializedObject(dial);
            serializedDial.FindProperty("trackingOrigin").objectReferenceValue = trackingOrigin;
            serializedDial.FindProperty("hand").intValue = (int)(
                InputDeviceCharacteristics.Controller | hand);
            serializedDial.FindProperty("dialVisual").objectReferenceValue = visual.transform;
            serializedDial.FindProperty("statusRenderer").objectReferenceValue = face.GetComponent<Renderer>();
            serializedDial.FindProperty("rayTargetRenderer").objectReferenceValue = hub.GetComponent<Renderer>();
            serializedDial.FindProperty("initialAngle").floatValue = 0f;
            serializedDial.FindProperty("handleCollider").objectReferenceValue = hub.GetComponent<Collider>();
            serializedDial.FindProperty("directGrabDistance").floatValue = 0.04f;
            serializedDial.FindProperty("maxRayDistance").floatValue = 1.5f;
            serializedDial.ApplyModifiedPropertiesWithoutUndo();
            return dial;
        }

        private static void CreateLighting()
        {
            GameObject lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }

        private static Material CreateMaterial(string fileName, Color color)
        {
            EnsureFolder("Assets/Generated");
            EnsureFolder("Assets/Generated/DualDialHapticPuzzle");
            EnsureFolder(GeneratedMaterialsPath);

            string assetPath = $"{GeneratedMaterialsPath}/{fileName}";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null)
            {
                existing.color = color;
                EditorUtility.SetDirty(existing);
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            Material material = new Material(shader);
            material.color = color;
            AssetDatabase.CreateAsset(material, assetPath);
            return material;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            int separator = folderPath.LastIndexOf('/');
            string parent = folderPath.Substring(0, separator);
            string folderName = folderPath.Substring(separator + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int existingIndex = scenes.FindIndex(existing => existing.path == scenePath);
            if (existingIndex >= 0)
            {
                scenes[existingIndex] = new EditorBuildSettingsScene(scenePath, true);
            }
            else
            {
                scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
