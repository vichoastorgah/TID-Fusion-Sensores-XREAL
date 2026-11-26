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
        /// <summary>6DoF tracking is running normally: content is world-locked.</summary>
        Tracking,
        /// <summary>6DoF is initializing, relocalizing or degraded (low light, few features, fast motion).</summary>
        Limited,
        /// <summary>Device or mode only provides rotation (3DoF): world locking while walking is impossible.</summary>
        OrientationOnly,
    }

    /// <summary>
    /// Aggregates tracking information from the XREAL plugin (tracking type),
    /// the XR head device (position tracking flags) and, when AR Foundation is
    /// present, the XREAL session subsystem (state + not-tracking reason).
    /// Changes are debounced to avoid UI flicker.
    /// </summary>
    public class TrackingStatusMonitor : MonoBehaviour
    {
        [SerializeField] float debounceSeconds = 0.35f;

        public TrackingQuality Quality { get; private set; } = TrackingQuality.NoXR;
        /// <summary>Localization key describing why tracking is limited (empty when tracking).</summary>
        public string ReasonKey { get; private set; } = "";
        public bool IsWorldLockReliable => Quality == TrackingQuality.Tracking;
        public event Action<TrackingQuality> Changed;

        TrackingQuality m_Pending;
        string m_PendingReason = "";
        float m_PendingSince;
        readonly List<InputDevice> m_Devices = new List<InputDevice>();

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

#if UNITY_ANDROID && !UNITY_EDITOR
            // XREAL: 6DoF requires glasses with SLAM cameras (e.g. Air 2 Ultra, One Pro + XREAL Eye).
            if (XREALPlugin.GetTrackingType() != TrackingType.MODE_6DOF)
            {
                quality = TrackingQuality.OrientationOnly;
                reason = XREALPlugin.IsHMDFeatureSupported(XREALSupportedFeature.XREAL_FEATURE_PERCEPTION_HEAD_TRACKING_POSITION)
                    ? "reason.not6dof" : "reason.no6dofhw";
                return;
            }
#endif
            bool headTracked = true;
            m_Devices.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.Head, m_Devices);
            if (m_Devices.Count > 0)
            {
                var head = m_Devices[0];
                if (head.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState st))
                    headTracked = (st & InputTrackingState.Position) != 0;
                if (head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked)
                    headTracked = false;
            }

#if RADLAB_ARFOUNDATION
            var state = ARSession.state;
            bool sessionKnown = state != ARSessionState.None && state != ARSessionState.Unsupported && state != ARSessionState.CheckingAvailability;
            if (sessionKnown)
            {
                var why = ARSession.notTrackingReason;
                if (why != NotTrackingReason.None && (state == ARSessionState.SessionInitializing || !headTracked))
                {
                    quality = TrackingQuality.Limited;
                    reason = ReasonFor(why);
                    return;
                }
            }
#endif
            if (!headTracked)
            {
                quality = TrackingQuality.Limited;
                reason = "reason.lost";
                return;
            }
            quality = TrackingQuality.Tracking;
        }

#if RADLAB_ARFOUNDATION
        static string ReasonFor(NotTrackingReason why)
        {
            switch (why)
            {
                case NotTrackingReason.Initializing: return "reason.initializing";
                case NotTrackingReason.Relocalizing: return "reason.relocalizing";
                case NotTrackingReason.InsufficientLight: return "reason.light";
                case NotTrackingReason.InsufficientFeatures: return "reason.features";
                case NotTrackingReason.ExcessiveMotion: return "reason.motion";
                default: return "reason.lost";
            }
        }
#endif
    }
}
