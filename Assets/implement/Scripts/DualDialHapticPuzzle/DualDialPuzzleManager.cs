using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

namespace VR.DualDialHapticPuzzle
{
    /// <summary>
    /// Sustains independent angle-dependent vibration while each handle is held.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DualDialPuzzleManager : MonoBehaviour
    {
        [Header("Dials and targets")]
        [SerializeField] private DialInteraction leftDial;
        [SerializeField] private DialInteraction rightDial;
        [SerializeField, Range(0f, 180f)] private float leftTargetAngle = 70f;
        [SerializeField, Range(0f, 180f)] private float rightTargetAngle = 120f;
        [SerializeField, Range(0.5f, 20f)] private float angleTolerance = 6f;
        [SerializeField, Min(0f)] private float requiredHoldSeconds = 1f;

        [Header("Continuous haptics while held")]
        [FormerlySerializedAs("farPulseIntensity")]
        [SerializeField, Range(0f, 1f)] private float baselineIntensity = 0.16f;
        [FormerlySerializedAs("nearPulseIntensity")]
        [SerializeField, Range(0f, 1f)] private float targetIntensity = 0.8f;
        [SerializeField, Min(1f)] private float intensityFalloffDegrees = 90f;

        [Header("Events")]
        [SerializeField] private UnityEvent puzzleCompleted = new UnityEvent();

        private float alignedTimer;
        private bool isCompleted;

        public bool IsCompleted => isCompleted;
        public float LeftError => leftDial == null ? 180f : Mathf.Abs(leftDial.CurrentAngle - leftTargetAngle);
        public float RightError => rightDial == null ? 180f : Mathf.Abs(rightDial.CurrentAngle - rightTargetAngle);

        public float HoldProgress => isCompleted ? 1f :
            (requiredHoldSeconds <= 0f ? 0f : Mathf.Clamp01(alignedTimer / requiredHoldSeconds));

        private void LateUpdate()
        {
            if (isCompleted || leftDial == null || rightDial == null)
            {
                if (leftDial != null) leftDial.StopHaptics();
                if (rightDial != null) rightDial.StopHaptics();
                return;
            }

            float leftError = LeftError;
            float rightError = RightError;
            leftDial.SetTargetFeedback(leftError, angleTolerance);
            rightDial.SetTargetFeedback(rightError, angleTolerance);

            leftDial.SetContinuousHaptic(DialPuzzleMath.GetHapticIntensity(
                leftError, angleTolerance, intensityFalloffDegrees, baselineIntensity, targetIntensity));
            rightDial.SetContinuousHaptic(DialPuzzleMath.GetHapticIntensity(
                rightError, angleTolerance, intensityFalloffDegrees, baselineIntensity, targetIntensity));

            if (leftDial.isActiveAndEnabled && rightDial.isActiveAndEnabled &&
                leftDial.IsTracked && rightDial.IsTracked &&
                leftError <= angleTolerance && rightError <= angleTolerance)
            {
                alignedTimer += Time.deltaTime;
                if (alignedTimer >= requiredHoldSeconds)
                {
                    CompletePuzzle();
                }
            }
            else
            {
                alignedTimer = 0f;
            }
        }

        public void ResetPuzzle()
        {
            isCompleted = false;
            alignedTimer = 0f;
            if (leftDial != null)
            {
                leftDial.SetInteractionEnabled(true);
                leftDial.ResetAngle();
            }
            if (rightDial != null)
            {
                rightDial.SetInteractionEnabled(true);
                rightDial.ResetAngle();
            }
        }

        private void OnDisable()
        {
            if (leftDial != null) leftDial.StopHaptics();
            if (rightDial != null) rightDial.StopHaptics();
            alignedTimer = 0f;
        }

        private void CompletePuzzle()
        {
            isCompleted = true;
            leftDial.SetInteractionEnabled(false);
            rightDial.SetInteractionEnabled(false);
            puzzleCompleted.Invoke();
            Debug.Log("양손 다이얼 햅틱 퍼즐 완료", this);
        }
    }
}
