using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using Unity.XR.XREAL;

namespace RadiationLab
{
    /// <summary>
    /// Robust "tap / select" detection for XREAL.
    ///
    /// The XR Interaction Toolkit starter actions bind by usage (e.g. &lt;XRController&gt;{RightHand}/{TriggerButton}),
    /// but the XREAL controller layout (Unity.XR.XREAL.XREALController) declares its controls without
    /// usages, so those bindings may never fire. Here the XREAL controller device is read directly
    /// (a tap on the phone / Beam Pro touchpad = TriggerButton, the same control XREAL's own
    /// "XREAL Actions" asset uses), in addition to the XRI controller states and editor keys.
    /// </summary>
    public static class XrInput
    {
        static int s_Frame = -1;
        static bool s_Pressed;
        static bool s_Forced;

        /// <summary>Simulates one press on the next query (automated tests).</summary>
        public static void ForcePress() => s_Forced = true;

        /// <summary>True on the frame the user taps / clicks (cached per frame, safe to call from several scripts).</summary>
        public static bool PressedThisFrame(ActionBasedController controller)
        {
            if (Time.frameCount == s_Frame) return s_Pressed;
            s_Frame = Time.frameCount;
            bool pressed = s_Forced;
            s_Forced = false;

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
