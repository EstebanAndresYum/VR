using UnityEngine;

namespace VR.DualDialHapticPuzzle
{
    internal static class DialPuzzleMath
    {
        public static bool TryGetPlanarAngle(Vector3 offset, Vector3 right, Vector3 up,
            float minimumRadius, out float angle)
        {
            float x = Vector3.Dot(offset, right);
            float y = Vector3.Dot(offset, up);
            angle = 0f;
            if (x * x + y * y < minimumRadius * minimumRadius) return false;
            angle = Mathf.Atan2(y, x) * Mathf.Rad2Deg;
            return true;
        }

        public static float GetHapticIntensity(float error, float tolerance, float falloffDegrees,
            float baseline, float peak)
        {
            float proximity = 1f - Mathf.Clamp01(Mathf.Max(0f, error - tolerance) /
                Mathf.Max(1f, falloffDegrees));
            return Mathf.Lerp(Mathf.Clamp01(baseline), Mathf.Clamp01(Mathf.Max(baseline, peak)), proximity);
        }
    }
}
