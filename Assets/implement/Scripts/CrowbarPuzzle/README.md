# Crowbar projection puzzle

`CrowbarProjectionPuzzle` compares two cut joints from the active viewpoint. Each side of a joint owns three anchors: center, horizontal and vertical. The anchors are projected with `Camera.WorldToViewportPoint`, and the average screen-space distance becomes the joint score.

The puzzle completes only when both joints are at least 97% aligned for 1.5 seconds. Using the lower joint score prevents one perfect joint from hiding a badly aligned joint.

Use **Tools > Crowbar Puzzle > Build Demo Scene** to generate:

- three non-destructive mesh segments from `Assets/Art/Crowbar/Models/crowbar_1.fbx`;
- paired projection anchors on both cuts;
- an assembled crowbar that replaces the fragments on completion;
- `Assets/Scenes/CrowbarProjectionDemo.unity`.

The demo camera uses WASD to move, Q/E for vertical movement, arrow keys to rotate and Shift to move faster. For VR, assign the HMD camera to the puzzle component and remove the desktop camera controller.

## Integrated VR flow

Build Settings starts with `CrowbarProjectionVR`, followed by `DualDialHapticPuzzle`.
The saved VR crowbar puzzle has a `CrowbarSceneProgression` component: after completion,
the assembled crowbar remains visible for three seconds before the dial scene loads.
Resetting the puzzle or disabling the progression component cancels a pending transition.
The dial puzzle is the final scene and retains its existing completion and reset behavior.
Zombie animation assets remain available as imported assets and their example scene.

Both VR scene builders preserve other Build Settings entries. The crowbar builder keeps
the crowbar scene first; the dial builder updates or appends its scene without changing
the startup scene. Original weapon-pack assets have separate GUIDs from the puzzle's
`Assets/Art/Crowbar` copies, including remapped internal material and prefab references.

In a disposable checkout, validate with Unity 6000.3.11f1:

```text
Unity.exe -batchmode -nographics -projectPath <checkout> -executeMethod VR.CrowbarPuzzle.Editor.VrIntegrationValidation.Run -logFile integration-validation.log
```

This checks GUID uniqueness, scene scripts and bindings, completion/reset behavior,
builder scene order, and crowbar-to-dial progression in Play Mode using temporary
copies with XR rigs removed. Original scenes are not saved. Quest tracking, grab behavior, rendering,
and vibration output still require device testing.
