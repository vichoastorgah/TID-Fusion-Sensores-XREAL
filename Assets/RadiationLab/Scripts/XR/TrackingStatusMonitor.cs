using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if RADLAB_ARFOUNDATION
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
using Unity.XR.XREAL;
#endif

namespace RadiationLab
{
    public enum TrackingQuality
    {
        /// <summary>No XR device running (Editor / tests).</summary>
        NoXR,
        /// <summary>Head position and rotation are tracked: content is world-locked while walking.</summary>
        Tracking,
        /// <summary>Tracking temporarily lost (rotation not tracked, or position tracking dropped).</summary>
        Limited,
        /// <summary>Only rotation is provided (3DoF): world locking while walking is impossible on this hardware/mode.</summary>
        OrientationOnly,
    }

    /// <summary>
    /// Classifies tracking from what the device actually delivers at runtime (not from configuration):
    ///  - XREAL plugin: device type, tracking mode, position-tracking feature flag;
    ///  - XR head device: tracking-state flags (Position / Rotation) and isTracked;
    ///  - measured head displacement since start (proof that position really changes when walking);
    ///  - AR Foundation session reason, used only as explanatory text.
    /// Writes a diagnostic line to the Android log every 2 s: filter logcat with "RadLab".
    /// </summary>
    public class TrackingStatusMonitor : MonoBehaviour
    {
        [SerializeField] float debounceSeconds = 0.35f;
        [SerializeField] float logIntervalSeconds = 2f;

        public TrackingQuality Quality { get; private set; } = TrackingQuality.NoXR;
        /// <summary>Localization key describing the limitation (empty when tracking normally).</summary>
        public string ReasonKey { get; private set; } = "";
        public bool IsWorldLockReliable => Quality == TrackingQuality.Tracking;
        public event Action<TrackingQuality> Changed;

        // ---- diagnostics (shown in the panel and logged)
        public string DeviceName { get; private set; } = "-";
        public string TrackingModeName { get; private set; } = "-";
        public bool PositionFeature { get; private set; }
        public bool HasPositionFlag { get; private set; }
        public Vector3 HeadPosition { get; private set; }
        /// <summary>Largest horizontal distance (m) the tracked head has moved from where it started.</summary>
        public float MaxDisplacement { get; private set; }

        TrackingQuality m_Pending;
        string m_PendingReason = "";
        float m_PendingSince;
        float m_NextLog;
        bool m_HasStart;
        Vector3 m_StartPos;
        readonly List<InputDevice> m_Devices = new List<InputDevice>();

        void Start()
        {
            Debug.Log($"[RadLab][Track] XR active={XRSettings.isDeviceActive} device='{XRSettings.loadedDeviceName}' stereo={XRSettings.stereoRenderingMode} " +
                      $"eyeTex={XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight} screen={Screen.width}x{Screen.height}");
        }

        void Update()
        {
            Evaluate(out var q, out var reason);
            if (q != m_Pending || reason != m_PendingReason)
            {
                m_Pending = q;
                m_PendingReason = reason;
                m_PendingSince = Time.unscaledTime;
            }
            bool immediate = q == TrackingQuality.NoXR || Quality == TrackingQuality.NoXR;
            if ((m_Pending != Quality || m_PendingReason != ReasonKey) &&
                (immediate || Time.unscaledTime - m_PendingSince >= debounceSeconds))
            {
                Quality = m_Pending;
                ReasonKey = m_PendingReason;
                Changed?.Invoke(Quality);
                Debug.Log($"[RadLab][Track] quality -> {Quality} ({ReasonKey})");
            }
            if (Time.unscaledTime >= m_NextLog && XRSettings.isDeviceActive)
            {
                m_NextLog = Time.unscaledTime + logIntervalSeconds;
                Debug.Log($"[RadLab][Track] device={DeviceName} mode={TrackingModeName} positionFeature={PositionFeature} " +
                          $"positionFlag={HasPositionFlag} head=({HeadPosition.x:0.000},{HeadPosition.y:0.000},{HeadPosition.z:0.000}) " +
                          $"maxDisplacement={MaxDisplacement:0.00}m quality={Quality} reason={ReasonKey}{SessionText()}");
            }
        }

        void Evaluate(out TrackingQuality quality, out string reason)
        {
            reason = "";
            if (!XRSettings.isDeviceActive)
            {
                quality = TrackingQuality.NoXR;
                reason = "reason.noxr";
                return;
            }

            bool sixDofMode = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            var mode = XREALPlugin.GetTrackingType();
            TrackingModeName = mode.ToString().Replace("MODE_", "");
            DeviceName = XREALPlugin.GetDeviceType().ToString().Replace("XREAL_DEVICE_TYPE_", "");
            PositionFeature = XREALPlugin.IsHMDFeatureSupported(XREALSupportedFeature.XREAL_FEATURE_PERCEPTION_HEAD_TRACKING_POSITION);
            sixDofMode = mode == TrackingType.MODE_6DOF;
#else
            TrackingModeName = "n/a"; DeviceName = XRSettings.loadedDeviceName; PositionFeature = true;
#endif
            // What the head device really reports.
            bool rotation = true, position = true, isTracked = true, hasFlags = false;
            m_Devices.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.Head, m_Devices);
            if (m_Devices.Count > 0)
            {
                var head = m_Devices[0];
                if (head.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState st))
                {
                    hasFlags = true;
                    rotation = (st & InputTrackingState.Rotation) != 0;
                    position = (st & InputTrackingState.Position) != 0;
                }
                if (head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked)) isTracked = tracked;
                if (head.TryGetFeatureValue(CommonUsages.centerEyePosition, out Vector3 p) ||
                    head.TryGetFeatureValue(CommonUsages.devicePosition, out p))
                {
                    HeadPosition = p;
                    if (!m_HasStart) { m_StartPos = p; m_HasStart = true; }
                    Vector2 d = new Vector2(p.x - m_StartPos.x, p.z - m_StartPos.z);
                    MaxDisplacement = Mathf.Max(MaxDisplacement, d.magnitude);
                }
            }
            HasPositionFlag = position && hasFlags;

            if (!sixDofMode || !PositionFeature || (hasFlags && rotation && !position))
            {
                // Rotation-only hardware or mode: not an error, a capability limit.
                quality = TrackingQuality.OrientationOnly;
                reason = !PositionFeature ? "reason.no6dofhw" : (!sixDofMode ? "reason.not6dof" : "reason.noposition");
                return;
            }
            if (hasFlags && !rotation)
            {
                quality = TrackingQuality.Limited;
                reason = "reason.lost";
                return;
            }
            if (!isTracked)
            {
                quality = TrackingQuality.Limited;
                reason = SessionReasonKey("reason.lost");
                return;
            }
            quality = TrackingQuality.Tracking;
        }

        string SessionReasonKey(string fallback)
        {
#if RADLAB_ARFOUNDATION
            switch (ARSession.notTrackingReason)
            {
                case NotTrackingReason.Initializing: return "reason.initializing";
                case NotTrackingReason.Relocalizing: return "reason.relocalizing";
                case NotTrackingReason.InsufficientLight: return "reason.light";
                case NotTrackingReason.InsufficientFeatures: return "reason.features";
                case NotTrackingReason.ExcessiveMotion: return "reason.motion";
            }
#endif
            return fallback;
        }

        string SessionText()
        {
#if RADLAB_ARFOUNDATION
            return $" arSession={ARSession.state}/{ARSession.notTrackingReason}";
#else
            return "";
#endif
        }
    }
}
