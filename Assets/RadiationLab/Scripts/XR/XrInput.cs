using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.XR.Interaction.Toolkit;
using Unity.XR.XREAL;

namespace RadiationLab
{
    /// <summary>
    /// "Click" detection for XREAL Beam Pro + glasses.
    ///
    /// Sources accepted as a click (press edge only):
    ///  1. Beam Pro virtual controller touchpad tap -> XREALController.TriggerButton
    ///     (the XRI starter actions bind by usage and do not match the XREAL layout, so it is read directly);
    ///  2. any physical button Android forwards to Unity (keyboard-type keys, gamepad buttons) — this covers
    ///     the Beam Pro's physical button(s) if the system delivers them to the app; Back/Escape is excluded;
    ///  3. XRI controller select/activate/UI press (if those bindings ever resolve);
    ///  4. Editor: Space / left mouse.
    /// The Beam Pro touchscreen itself is excluded (its virtual buttons Home/App are not clicks).
    /// A 0.3 s refractory period turns simultaneous or bouncing presses into a single click.
    /// The last button seen is exposed for the diagnostics panel / logcat.
    /// </summary>
    public static class XrInput
    {
        const float k_Refractory = 0.3f;

        static int s_Frame = -1;
        static bool s_Pressed;
        static bool s_Forced;
        static bool s_PhysicalPending;
        static float s_LastAccepted = -10f;
        static bool s_Hooked;

        /// <summary>Path of the last button press seen from any device (diagnostics).</summary>
        public static string LastButtonPath { get; private set; } = "-";
        public static float LastButtonTime { get; private set; } = -1f;
        /// <summary>Number of accepted clicks (diagnostics / tests).</summary>
        public static int AcceptedClicks { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (s_Hooked) return;
            s_Hooked = true;
            InputSystem.onAnyButtonPress.Call(OnAnyButton);
        }

        static void OnAnyButton(InputControl control)
        {
            if (control == null || control.device == null) return;
            LastButtonPath = control.path;
            LastButtonTime = Time.unscaledTime;
            Debug.Log($"[RadLab][Input] button {control.path} ({control.device.layout})");
            if (IsPhysicalConfirm(control)) s_PhysicalPending = true;
        }

        static bool IsPhysicalConfirm(InputControl control)
        {
            var device = control.device;
            if (device is Touchscreen || device is Pointer) return false;          // Beam Pro screen / mouse
            if (device is XREALController) return false;                           // handled via TriggerButton below
            if (device is Keyboard)
                return !(control == Keyboard.current?.escapeKey || control.name == "escape"); // Android Back
            return true;                                                            // gamepad / joystick / other buttons
        }

        /// <summary>A physical button reported by the Android key bridge (e.g. the Beam Pro's red side button).</summary>
        public static void NotifyPhysicalPress(string source)
        {
            LastButtonPath = source;
            LastButtonTime = Time.unscaledTime;
            s_PhysicalPending = true;
        }

        /// <summary>Simulates one press on the next query (automated tests).</summary>
        public static void ForcePress() => s_Forced = true;

        /// <summary>True on the frame a click is accepted (cached per frame, safe to call from several scripts).</summary>
        public static bool PressedThisFrame(ActionBasedController controller)
        {
            if (Time.frameCount == s_Frame) return s_Pressed;
            s_Frame = Time.frameCount;
            Hook();

            bool pressed = s_Forced | s_PhysicalPending;
            s_Forced = false;
            s_PhysicalPending = false;

            if (controller != null && controller.isActiveAndEnabled)
            {
                pressed |= controller.selectInteractionState.activatedThisFrame ||
                           controller.activateInteractionState.activatedThisFrame ||
                           controller.uiPressInteractionState.activatedThisFrame;
            }

            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i] is XREALController xc && xc.TriggerButton != null && xc.TriggerButton.wasPressedThisFrame)
                    pressed = true;
            }
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) pressed = true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) pressed = true;
#endif
            // Debounce: one physical press = one click, even if several sources report it.
            if (pressed && Time.unscaledTime - s_LastAccepted < k_Refractory) pressed = false;
            if (pressed)
            {
                s_LastAccepted = Time.unscaledTime;
                AcceptedClicks++;
            }
            s_Pressed = pressed;
            return pressed;
        }

        /// <summary>Pose of the XREAL controller in tracking space (relative to the XR Origin camera offset), if tracked.</summary>
        public static bool TryGetXrealControllerPose(out Pose pose)
        {
            pose = default;
            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                if (!(devices[i] is XREALController xc)) continue;
                bool tracked = (xc.isTracked != null && xc.isTracked.isPressed) ||
                               (xc.trackingState != null && xc.trackingState.ReadValue() != 0);
                if (!tracked || xc.deviceRotation == null) continue;
                Quaternion rot = xc.deviceRotation.ReadValue();
                if (Mathf.Abs(rot.x) + Mathf.Abs(rot.y) + Mathf.Abs(rot.z) + Mathf.Abs(rot.w) < 1e-4f) continue;
                Vector3 pos = xc.devicePosition != null ? xc.devicePosition.ReadValue() : Vector3.zero;
                pose = new Pose(pos, rot);
                return true;
            }
            // Same source XREAL's own legacy input sample uses: the right-hand XR node.
            var node = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
            if (node.isValid &&
                node.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion r) &&
                Mathf.Abs(r.x) + Mathf.Abs(r.y) + Mathf.Abs(r.z) + Mathf.Abs(r.w) > 1e-4f)
            {
                node.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 p);
                pose = new Pose(p, r);
                return true;
            }
            return false;
        }
    }
}
