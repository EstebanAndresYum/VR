using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VR.CrowbarPuzzle
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CrowbarProjectionPuzzle))]
    public sealed class CrowbarSceneProgression : MonoBehaviour
    {
        [SerializeField] private string nextScene = "DualDialHapticPuzzle";
        [SerializeField, Min(0f)] private float completionDelay = 3f;

        private CrowbarProjectionPuzzle puzzle;
        private Coroutine transition;

        private void OnEnable()
        {
            puzzle = GetComponent<CrowbarProjectionPuzzle>();
            puzzle.Completed.AddListener(ScheduleTransition);
        }

        private void OnDisable()
        {
            if (puzzle != null) puzzle.Completed.RemoveListener(ScheduleTransition);
            if (transition != null) StopCoroutine(transition);
            transition = null;
        }

        private void ScheduleTransition()
        {
            if (transition != null) StopCoroutine(transition);
            transition = StartCoroutine(LoadAfterCompletion());
        }

        private IEnumerator LoadAfterCompletion()
        {
            // Leave the assembled crowbar visible before advancing to the next puzzle.
            yield return new WaitForSecondsRealtime(completionDelay);
            transition = null;
            if (!puzzle.IsCompleted) yield break;

            if (!Application.CanStreamedLevelBeLoaded(nextScene))
            {
                Debug.LogError($"Next puzzle scene '{nextScene}' is missing from Build Settings.", this);
                yield break;
            }

            SceneManager.LoadSceneAsync(nextScene, LoadSceneMode.Single);
        }
    }
}
