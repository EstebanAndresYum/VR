# Dual-dial haptic puzzle

## Controls

- Each dial now has an off-center, protruding **Crank Handle**, attached to the rotating pointer. The center of the dial is not the selection target.
- Direct interaction: bring the assigned controller within **4 cm of the handle collider surface**, press the side grip, and move the hand in an arc around the dial center. The pointer and handle follow the change in planar angle. Rotating only the wrist does not drive the crank.
- Remote interaction: aim the controller ray at the actual handle collider and press grip. While held, sweep the ray around the dial center. The intersection with the dial plane determines the rotation; the ray need not keep hitting the handle after acquisition. Max ray distance is 1.5 m.
- Acquisition requires a fresh grip press. If pressed off-target, release and press again on the handle. Once held, release grip to let go and re-grab for more range.
- Each dial accepts only its assigned hand. Handle hover is cyan and grabbed state is orange. Both direct proximity and valid ray hits highlight the handle. Property blocks isolate handle colors from pointer materials and face proximity feedback.
- The dial is clamped to 0–180 degrees. Invalid ray-plane samples or moving through the pivot clear the angle baseline, preventing a catch-up jump on the next usable sample.

## Continuous haptics

- While a handle is held, vibration remains on even when the controller stops moving. Baseline intensity is **0.16**. It rises continuously toward **0.8** as the dial approaches its target, reaching full intensity inside the angular tolerance. The falloff range outside tolerance is **90 degrees**.
- There are no proximity pulse intervals or silent gaps by design. Meta output is sustained vibration with amplitude refreshed every 0.04 seconds. Unity XR fallback refreshes 0.15-second impulses every 0.04 seconds so their requested durations overlap. Actual motor output depends on the XR provider and device.
- Each hand receives its own angle-dependent intensity. Releasing grip, tracking loss, reset, component disable, application pause/focus loss, and completion stop vibration. Manager disable also stops both outputs. Completion locks the dials and stops the motors rather than adding an extra pulse.
- Tune **Baseline Intensity**, **Target Intensity**, and **Intensity Falloff Degrees** on `DualDialPuzzleManager`. bHaptics wearables are not connected.

## Layout and rig

- Eye Level origin, dial pivots `(±0.15, -0.25, 0.4)` m, uniform scale `0.65`: 25 cm below the initial eye-level origin and 40 cm forward. Faces are approximately 22 cm across. This is a fixed placement relative to the initial tracking origin, not the live head pose.
- Handles are at rotating local `(0, 0.12, 0.11)`, with local scale `(0.065, 0.065, 0.15)`: approximately 4.2 cm wide and 9.8 cm long in the scene. A box collider follows this visible shape and rotates with the pointer. Direct-grab distance is in world meters.
- Meta `OVRInput` supplies controller grip and tracked pose; Unity XR is a fallback. Unity grip accepts either the digital button or analog value >= 0.5. Direct interaction needs tracked position. Remote interaction additionally needs tracked orientation and a valid pointer ray.
- The matching rig `ControllerRef.TryGetPointerPose` supplies Meta's pointer pose. When no ControllerRef is available, controller position and forward are used.
- `OVRCameraRigRef` must reference the actual camera rig. The builder configures this and disables the stationary puzzle's locomotor. The existing scene preserves its manually connected camera reference and disabled locomotor. Floor remains disabled.
- **Tools > VR Puzzle > Build Dual Dial Haptic Scene** recreates the test scene with the same handle geometry, bindings, layout, and interaction. The existing scene is already updated; recreating it is unnecessary.

## Completion and diagnosis

- Targets: left 70°, right 120°, tolerance ±6°, hold 1 second. Dials can be aligned sequentially. Both controllers must remain position-tracked and both dial components enabled for the hold timer to advance.
- Completion invokes `puzzleCompleted` once and locks the dials. `ResetPuzzle()` restores the initial angles and permits a fresh grab. `HoldProgress` exposes normalized hold progress.
- Runtime diagnostics show Input Status and Controller Distance. Missing tracking for five seconds emits a warning; unavailable Unity XR haptic output warns once.

## Quest verification

1. Rebuild the app. Confirm the handle protrudes from the upper part of each pointer, not from the pivot center.
2. Aim at the pivot or face and press grip: no remote grab. Aim at the handle: cyan; press grip: orange. Release while aimed: cyan; aim away: neutral.
3. Directly grab a handle and move the controller clockwise/counterclockwise around the pivot. Confirm the pointer turns in both directions and re-grabs do not jump. Repeat using a remote ray, sweeping around the pivot while held.
4. Hold still after grabbing: vibration must remain continuous. Move toward the target: intensity rises. Move away: it falls, never intentionally dropping below baseline while held. Test both hands independently and together.
5. Release grip, interrupt tracking, pause, disable the manager, reset, or complete: vibration must stop. Resume and re-grab to restart.
6. Test the 0°/180° limits, angular wrap, passing the controller through the center, and temporarily losing the ray-plane intersection. No catch-up jump should occur.
7. Align both dials for one second: completion fires once and both dials lock. Reset and solve again.

Validation: runtime scripts and builder compile against installed Unity/Meta SDK references. The actual `DialPuzzleMath` code is exercised for hand-orbit angles, depth-only movement, pivot rejection, angle wrap, and continuous monotonic intensity. Motor continuity and interaction feel still require a Quest build and device testing.
