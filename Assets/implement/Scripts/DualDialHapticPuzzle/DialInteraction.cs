using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Oculus.Interaction.Input;

namespace VR.DualDialHapticPuzzle
{
    /// <summary>
    /// Grabs the protruding crank handle and follows hand or ray movement around the dial.
    /// Put this component on the dial pivot and assign a child as dialVisual.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DialInteraction : MonoBehaviour
    {
        [Header("Tracked hand")]
        [SerializeField] private Transform trackingOrigin;
        [SerializeField] private InputDeviceCharacteristics hand =
            InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.Left;
        [SerializeField] private bool useTriggerInsteadOfGrip;

        [Header("Dial")]
        [SerializeField] private Transform dialVisual;
        [SerializeField, Range(0f, 180f)] private float initialAngle;
        [SerializeField, Range(0f, 180f)] private float minimumAngle;
        [SerializeField, Range(0f, 180f)] private float maximumAngle = 180f;
        [SerializeField] private bool invertRotation;

        [Header("Handle grab")]
        [SerializeField] private ControllerRef controllerSource;
        [SerializeField] private Collider handleCollider;
        [SerializeField, Min(0f)] private float directGrabDistance = 0.04f;
        [SerializeField, Min(0.01f)] private float maxRayDistance = 1.5f;
        [SerializeField, Min(0.1f)] private float rotationSensitivity = 1f;

        [Header("Handle feedback")]
        [SerializeField] private Renderer rayTargetRenderer;
        [SerializeField] private Color idleTargetColor = new Color(0.83f, 0.82f, 0.78f);
        [SerializeField] private Color hoveredTargetColor = new Color(0.1f, 0.8f, 1f);
        [SerializeField] private Color grabbedTargetColor = new Color(1f, 0.6f, 0.1f);

        [Header("Optional visual feedback")]
        [SerializeField] private Renderer statusRenderer;
        [SerializeField] private Color farColor = new Color(0.32f, 0.32f, 0.38f);
        [SerializeField] private Color nearColor = new Color(0.55f, 0.24f, 0.28f);
        [SerializeField] private Color correctColor = new Color(0.35f, 0.72f, 0.62f);

        private readonly List<InputDevice> matchingDevices = new List<InputDevice>(4);
        private InputDevice controller;
        private Quaternion visualStartRotation;
        private float currentAngle;
        private float previousInteractionAngle;
        private bool grabbedDirectly;
        private bool wasGripping;
        private bool hasInteractionAngle;
        private Color appliedColor;
        private bool interactionEnabled = true;
        private bool usingMetaInput;
        private bool metaHapticsActive;
        private bool unityHapticsActive;
        private float nextHapticRefresh;
        private bool hapticWarningLogged;
        private bool gripWasPressed;
        private float missingTrackingSeconds;
        private bool trackingWarningLogged;
        private float nextControllerSourceSearch;
        private MaterialPropertyBlock rayFeedbackProperties;
        private Color appliedTargetColor;
        private bool hasAppliedTargetColor;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Header("Runtime diagnostics")]
        [SerializeField] private string inputStatus = "Waiting for controller";
        [SerializeField] private float controllerDistance;

        private OVRInput.Controller MetaController =>
            (hand & InputDeviceCharacteristics.Left) != 0
                ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;

        public float CurrentAngle => currentAngle;
        public bool IsControllerConnected => usingMetaInput || controller.isValid;
        public string InputStatus => inputStatus;
        public bool IsTracked { get; private set; }
        public bool IsInteracting => wasGripping;
        public bool IsHovered { get; private set; }

        private void Awake()
        {
            currentAngle = Mathf.Clamp(initialAngle, minimumAngle, maximumAngle);
            if (dialVisual != null)
            {
                visualStartRotation = dialVisual.localRotation;
                ApplyVisualAngle();
            }

            SetStatusColor(farColor);
            SetRayFeedback(false);
        }

        private void ResolveControllerSource()
        {
            if (controllerSource != null || trackingOrigin == null ||
                Time.unscaledTime < nextControllerSourceSearch) return;
            nextControllerSourceSearch = Time.unscaledTime + 1f;
            Handedness expected = (hand & InputDeviceCharacteristics.Left) != 0
                ? Handedness.Left : Handedness.Right;
            // Inactive rig branches have not necessarily run Awake yet, so their
            // ControllerRef may not be initialized. Retry if controllers activate later.
            foreach (ControllerRef candidate in trackingOrigin.root.GetComponentsInChildren<ControllerRef>())
            {
                if (candidate.Handedness != expected) continue;
                controllerSource = candidate;
                break;
            }
        }

        private void Update()
        {
            ResolveController();
            ResolveControllerSource();

            bool metaAvailable = OVRManager.instance != null && OVRInput.IsControllerConnected(MetaController);
            if (usingMetaInput != metaAvailable)
            {
                ClearGrab();
                usingMetaInput = metaAvailable;
            }
            bool hasPosition = TryGetWorldHandPosition(out Vector3 handPosition);
            bool hasRotation = TryGetWorldHandRotation(out Quaternion handRotation);
            IsTracked = hasPosition;
            if (!IsTracked)
            {
                missingTrackingSeconds += Time.unscaledDeltaTime;
                if (missingTrackingSeconds >= 5f && !trackingWarningLogged)
                {
                    trackingWarningLogged = true;
                    Debug.LogWarning($"{name}: {inputStatus}. Check controller tracking and XR rig setup.", this);
                }
            }
            else
            {
                missingTrackingSeconds = 0f;
                trackingWarningLogged = false;
            }

            if (!interactionEnabled || !IsTracked)
            {
                if (!interactionEnabled) inputStatus = "Puzzle completed: dial locked";
                ClearGrab();
                return;
            }

            controllerDistance = Vector3.Distance(handPosition, transform.position);
            Ray ray = default;
            bool hasRay = hasRotation && TryGetControllerRay(handPosition, handRotation, out ray);
            bool rayOnTarget = hasRay && RayHitsHandle(ray);
            bool handOnTarget = handleCollider != null && handleCollider.enabled &&
                handleCollider.gameObject.activeInHierarchy &&
                Vector3.Distance(handPosition, handleCollider.ClosestPoint(handPosition)) <= directGrabDistance;
            bool hovering = handOnTarget || rayOnTarget;
            bool gripping = ReadGripState();
            bool gripStarted = gripping && !gripWasPressed;
            gripWasPressed = gripping;
            if (!gripping)
            {
                inputStatus = "Grab the protruding handle, then move around the dial";
                ClearGrab(hovering);
                return;
            }

            if (!wasGripping)
            {
                if (!gripStarted)
                {
                    SetRayFeedback(hovering);
                    return;
                }
                if (!hovering)
                {
                    SetRayFeedback(false);
                    inputStatus = "Grip missed handle: release and grab the protruding handle";
                    return;
                }
                wasGripping = true;
                grabbedDirectly = handOnTarget;
                hasInteractionAngle = false;
            }

            // A direct grab follows controller position. A remote grab follows
            // the ray's intersection with the dial plane, even after leaving the handle.
            Vector3 interactionPoint = handPosition;
            bool hasPoint = grabbedDirectly || (hasRay && TryGetRayPlanePoint(ray, out interactionPoint));
            if (hasPoint && DialPuzzleMath.TryGetPlanarAngle(interactionPoint - transform.position,
                transform.right, transform.up, 0.015f, out float angle))
            {
                if (hasInteractionAngle)
                {
                    float delta = Mathf.DeltaAngle(previousInteractionAngle, angle);
                    currentAngle = Mathf.Clamp(currentAngle +
                        (invertRotation ? -delta : delta) * rotationSensitivity, minimumAngle, maximumAngle);
                    ApplyVisualAngle();
                }
                previousInteractionAngle = angle;
                hasInteractionAngle = true;
            }
            else
            {
                // Do not bridge across a lost ray, a parallel ray, or the pivot center.
                hasInteractionAngle = false;
            }

            inputStatus = usingMetaInput ? "Rotating (Meta XR)" : "Rotating (Unity XR)";
            SetRayFeedback(hovering);
        }

        public void SetTargetFeedback(float absoluteError, float tolerance)
        {
            if (absoluteError <= tolerance)
            {
                SetStatusColor(correctColor);
            }
            else if (absoluteError <= 30f)
            {
                SetStatusColor(nearColor);
            }
            else
            {
                SetStatusColor(farColor);
            }
        }

        public void ResetAngle()
        {
            currentAngle = Mathf.Clamp(initialAngle, minimumAngle, maximumAngle);
            ClearGrab();
            ApplyVisualAngle();
            SetStatusColor(farColor);
        }

        public void SetInteractionEnabled(bool value)
        {
            interactionEnabled = value;
            ClearGrab();
        }

        private void ClearGrab(bool hovered = false)
        {
            wasGripping = false;
            hasInteractionAngle = false;
            StopHaptics();
            SetRayFeedback(hovered);
        }

        private void SetRayFeedback(bool hovered)
        {
            bool available = interactionEnabled && IsTracked && isActiveAndEnabled;
            IsHovered = available && hovered;
            Color color = available && IsInteracting ? grabbedTargetColor :
                (IsHovered ? hoveredTargetColor : idleTargetColor);
            if (rayTargetRenderer == null || (hasAppliedTargetColor && appliedTargetColor == color)) return;

            if (rayFeedbackProperties == null) rayFeedbackProperties = new MaterialPropertyBlock();
            rayTargetRenderer.GetPropertyBlock(rayFeedbackProperties);
            rayFeedbackProperties.SetColor(BaseColorId, color);
            rayFeedbackProperties.SetColor(ColorId, color);
            rayTargetRenderer.SetPropertyBlock(rayFeedbackProperties);
            appliedTargetColor = color;
            hasAppliedTargetColor = true;
        }

        private void OnDisable()
        {
            IsTracked = false;
            ClearGrab();
            gripWasPressed = false;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ClearGrab();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ClearGrab();
        }

        public void StopHaptics()
        {
            if (metaHapticsActive && OVRManager.instance != null)
                OVRInput.SetControllerVibration(0f, 0f, MetaController);
            if (unityHapticsActive && controller.isValid) controller.StopHaptics();
            metaHapticsActive = false;
            unityHapticsActive = false;
            nextHapticRefresh = 0f;
        }

        public void SetContinuousHaptic(float intensity)
        {
            if (!isActiveAndEnabled || !interactionEnabled || !IsTracked || !IsInteracting || intensity <= 0f)
            {
                StopHaptics();
                return;
            }
            // Meta vibration sustains until stopped. Unity impulses are refreshed
            // before their duration expires, with no intentional silent interval.
            if (Time.unscaledTime < nextHapticRefresh) return;
            nextHapticRefresh = Time.unscaledTime + 0.04f;
            intensity = Mathf.Clamp01(intensity);
            if (usingMetaInput)
            {
                OVRInput.SetControllerVibration(1f, intensity, MetaController);
                metaHapticsActive = true;
                return;
            }
            if (controller.isValid && controller.TryGetHapticCapabilities(out HapticCapabilities capabilities) &&
                capabilities.supportsImpulse && controller.SendHapticImpulse(0u, intensity, 0.15f))
            {
                unityHapticsActive = true;
                return;
            }
            if (!hapticWarningLogged)
            {
                hapticWarningLogged = true;
                Debug.LogWarning($"{name}: controller haptic output is unavailable.", this);
            }
        }

        private void ResolveController()
        {
            if (controller.isValid)
            {
                return;
            }

            matchingDevices.Clear();
            InputDevices.GetDevicesWithCharacteristics(hand, matchingDevices);
            if (matchingDevices.Count > 0)
            {
                controller = matchingDevices[0];
            }
            else
            {
                controller = InputDevices.GetDeviceAtXRNode(
                    (hand & InputDeviceCharacteristics.Left) != 0 ? XRNode.LeftHand : XRNode.RightHand);
            }
        }

        private bool ReadGripState()
        {
            if (usingMetaInput)
            {
                return OVRInput.Get(useTriggerInsteadOfGrip
                    ? OVRInput.Axis1D.PrimaryIndexTrigger
                    : OVRInput.Axis1D.PrimaryHandTrigger, MetaController) >= 0.5f;
            }

            bool pressed;
            InputFeatureUsage<bool> usage = useTriggerInsteadOfGrip
                ? CommonUsages.triggerButton
                : CommonUsages.gripButton;
            bool buttonPressed = controller.TryGetFeatureValue(usage, out pressed) && pressed;
            bool analogPressed = controller.TryGetFeatureValue(useTriggerInsteadOfGrip
                ? CommonUsages.trigger : CommonUsages.grip, out float value) && value >= 0.5f;
            return buttonPressed || analogPressed;
        }

        private bool TryGetWorldHandPosition(out Vector3 worldPosition)
        {
            worldPosition = default;
            if (trackingOrigin == null)
            {
                inputStatus = "Tracking origin is not assigned";
                return false;
            }

            if (usingMetaInput)
            {
                if (!OVRInput.GetControllerPositionTracked(MetaController) ||
                    !OVRInput.GetControllerPositionValid(MetaController))
                {
                    inputStatus = "Meta controller connected, position tracking unavailable";
                    return false;
                }

                worldPosition = trackingOrigin.TransformPoint(OVRInput.GetLocalControllerPosition(MetaController));
                return true;
            }

            inputStatus = "Unity XR controller or position tracking unavailable";
            if (!controller.isValid) return false;
            // An explicitly lost pose must be rejected. A provider that omits this
            // optional feature can still supply a valid position and tracking flags.
            if (controller.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked)
                return false;
            if (controller.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state) &&
                (state & InputTrackingState.Position) == 0)
                return false;
            if (controller.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 localPosition))
            {
                worldPosition = trackingOrigin.TransformPoint(localPosition);
                return true;
            }

            worldPosition = default;
            return false;
        }

        private bool TryGetWorldHandRotation(out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (trackingOrigin == null) return false;
            if (usingMetaInput)
            {
                if (!OVRInput.GetControllerOrientationTracked(MetaController) ||
                    !OVRInput.GetControllerOrientationValid(MetaController))
                {
                    inputStatus = "Meta controller orientation tracking unavailable";
                    return false;
                }
                rotation = trackingOrigin.rotation * OVRInput.GetLocalControllerRotation(MetaController);
                return true;
            }

            if (controller.isValid &&
                controller.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion localRotation))
            {
                if (controller.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state) &&
                    (state & InputTrackingState.Rotation) == 0) return false;
                rotation = trackingOrigin.rotation * localRotation;
                return true;
            }
            inputStatus = "Controller orientation tracking unavailable";
            return false;
        }

        private bool TryGetControllerRay(Vector3 position, Quaternion rotation, out Ray ray)
        {
            if (controllerSource != null)
            {
                // Use the same pointer pose as Meta's visible controller ray,
                // rather than assuming the grip pose points in the same direction.
                if (controllerSource.TryGetPointerPose(out Pose pointerPose))
                {
                    ray = new Ray(pointerPose.position, pointerPose.rotation * Vector3.forward);
                    return true;
                }
                ray = default;
                return false;
            }
            ray = new Ray(position, rotation * Vector3.forward);
            return true;
        }

        private bool TryGetRayPlanePoint(Ray ray, out Vector3 point)
        {
            point = default;
            Plane plane = new Plane(transform.forward, transform.position);
            if (!plane.Raycast(ray, out float distance) || distance > maxRayDistance) return false;
            point = ray.GetPoint(distance);
            return true;
        }

        private bool RayHitsHandle(Ray ray)
        {
            if (handleCollider == null || !handleCollider.enabled || !handleCollider.gameObject.activeInHierarchy ||
                Vector3.Dot(ray.direction, transform.forward) >= -0.001f ||
                !handleCollider.Raycast(ray, out RaycastHit handleHit, maxRayDistance)) return false;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, handleHit.distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            if (handleCollider == null) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(handleCollider.bounds.center, handleCollider.bounds.size);
        }

        private void ApplyVisualAngle()
        {
            if (dialVisual != null)
            {
                dialVisual.localRotation = visualStartRotation * Quaternion.AngleAxis(currentAngle, Vector3.forward);
            }
        }

        private void SetStatusColor(Color color)
        {
            if (statusRenderer == null || appliedColor == color)
            {
                return;
            }

            appliedColor = color;
            statusRenderer.material.color = color;
        }
    }
}
