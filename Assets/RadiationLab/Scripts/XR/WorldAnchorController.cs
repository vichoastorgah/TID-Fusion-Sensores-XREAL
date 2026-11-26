using UnityEngine;
#if RADLAB_ARFOUNDATION
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif

namespace RadiationLab
{
    /// <summary>
    /// Keeps the exhibit fixed in the real world.
    ///
    /// The exhibit is always a world-space object (never a child of the camera or of the
    /// XR rig), so with XREAL 6DoF head tracking it already stays put while the head moves.
    /// When the XREAL anchor subsystem is running (AR Foundation), the exhibit is also
    /// parented to an ARAnchor created at the placement pose: the SLAM system then corrects
    /// the anchor pose as its map is refined or relocalized, which reduces drift during
    /// long demonstrations. Without anchors it falls back to a plain world-space pose.
    /// </summary>
    public class WorldAnchorController : MonoBehaviour
    {
#if RADLAB_ARFOUNDATION
        [SerializeField] ARAnchorManager anchorManager;
        ARAnchor m_Anchor;
#endif
        GameObject m_AnchorObject;
        Transform m_Content;
        Pose m_PlacedPose;

        /// <summary>
        /// Set if the anchor ever reported an implausible pose (a jump of more than 0.75 m): the exhibit
        /// then falls back to a plain world-space pose for the rest of the session (safety net).
        /// </summary>
        public bool AnchorRejected { get; private set; }

        void LateUpdate()
        {
            if (m_AnchorObject == null || m_Content == null) return;
            if (Vector3.Distance(m_Content.position, m_PlacedPose.position) > 0.75f)
            {
                Debug.LogWarning("[RadLab] Anchor pose jumped > 0.75 m; keeping the world-space placement instead.");
                AnchorRejected = true;
                var content = m_Content;
                Release(content);
                content.SetPositionAndRotation(m_PlacedPose.position, m_PlacedPose.rotation);
            }
        }

        public bool UsingSpatialAnchor
        {
            get
            {
#if RADLAB_ARFOUNDATION
                return m_Anchor != null;
#else
                return false;
#endif
            }
        }

        /// <summary>True if an anchor exists and the SLAM system currently reports it as tracked.</summary>
        public bool AnchorTracked
        {
            get
            {
#if RADLAB_ARFOUNDATION
                return m_Anchor == null || m_Anchor.trackingState == TrackingState.Tracking || m_Anchor.pending;
#else
                return true;
#endif
            }
        }

        void Awake()
        {
#if RADLAB_ARFOUNDATION
            if (anchorManager == null) anchorManager = FindObjectOfType<ARAnchorManager>();
#endif
        }

        /// <summary>True when the XREAL anchor subsystem is running (it may start a little after the app).</summary>
        public bool AnchorsAvailable
        {
            get
            {
#if RADLAB_ARFOUNDATION
                return anchorManager != null && anchorManager.enabled && anchorManager.subsystem != null && anchorManager.subsystem.running;
#else
                return false;
#endif
            }
        }

        /// <summary>Places the content at a world pose and anchors it to the real environment.</summary>
        public void Anchor(Transform content, Pose worldPose)
        {
            Release(content);
            m_Content = content;
            m_PlacedPose = worldPose;
            if (AnchorsAvailable && !AnchorRejected)
            {
#if RADLAB_ARFOUNDATION
                m_AnchorObject = new GameObject("RadLab Spatial Anchor");
                m_AnchorObject.transform.SetPositionAndRotation(worldPose.position, worldPose.rotation);
                m_Anchor = m_AnchorObject.AddComponent<ARAnchor>();
                content.SetParent(m_AnchorObject.transform, false);
                content.localPosition = Vector3.zero;
                content.localRotation = Quaternion.identity;
                content.localScale = Vector3.one;
                Debug.Log($"[RadLab] Exhibit anchored with ARAnchor at {worldPose.position}");
                return;
#endif
            }
            content.SetParent(null, false);
            content.SetPositionAndRotation(worldPose.position, worldPose.rotation);
            content.localScale = Vector3.one;
            Debug.Log($"[RadLab] Exhibit placed in world space (no anchor subsystem) at {worldPose.position}");
        }

        /// <summary>Detaches the content (keeping its current world pose) and removes the anchor.</summary>
        public void Release(Transform content)
        {
            if (content != null && content.parent != null)
                content.SetParent(null, true);
#if RADLAB_ARFOUNDATION
            m_Anchor = null;
#endif
            if (m_AnchorObject != null)
            {
                Destroy(m_AnchorObject);
                m_AnchorObject = null;
            }
        }
    }
}
