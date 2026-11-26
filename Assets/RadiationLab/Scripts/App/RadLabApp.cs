using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace RadiationLab
{
    public enum AppState { Placing, Placed }

    /// <summary>
    /// Top-level flow: Placing (reticle + preview on detected surfaces) -> Placed
    /// (anchored, radiation running, user walks around) -> Reposition/Reset.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class RadLabApp : MonoBehaviour
    {
        [SerializeField] SpecimenExhibit exhibit;
        [SerializeField] SurfacePlacementController placement;
        [SerializeField] WorldAnchorController anchors;
        [SerializeField] TrackingStatusMonitor tracking;
        [Tooltip("If plane detection is not running at all, switch to manual placement after this many seconds.")]
        [SerializeField] float autoManualAfterSeconds = 5f;
        [Tooltip("Ignore confirm presses this long after entering placement (avoids accidental placement).")]
        [SerializeField] float confirmGraceSeconds = 0.4f;

        public AppState State { get; private set; } = AppState.Placing;
        public SpecimenExhibit Exhibit => exhibit;
        public SurfacePlacementController Placement => placement;
        public WorldAnchorController Anchors => anchors;
        public TrackingStatusMonitor Tracking => tracking;
        public event Action StateChanged;

        float m_PlacingSince;

        void Awake()
        {
            if (exhibit == null) exhibit = FindObjectOfType<SpecimenExhibit>(true);
            if (placement == null) placement = FindObjectOfType<SurfacePlacementController>(true);
            if (anchors == null) anchors = FindObjectOfType<WorldAnchorController>(true);
            if (tracking == null) tracking = FindObjectOfType<TrackingStatusMonitor>(true);
            // The exhibit must live in world space, never under the camera or the XR rig.
            if (exhibit != null && exhibit.transform.parent != null) exhibit.transform.SetParent(null, true);
        }

        void OnEnable() => Localization.Changed += RefreshPlacard;
        void OnDisable() => Localization.Changed -= RefreshPlacard;

        void Start()
        {
            RefreshPlacard();
            EnterPlacing();
        }

        void RefreshPlacard()
        {
            if (exhibit != null) exhibit.SetPlacardText(Localization.T("placard"));
        }

        void Update()
        {
            if (exhibit == null || placement == null) return;

            if (State == AppState.Placing)
            {
                var c = placement.Current;
                if (c.valid)
                {
                    if (!exhibit.gameObject.activeSelf) exhibit.gameObject.SetActive(true);
                    exhibit.Configure(c.kind);
                    exhibit.transform.SetPositionAndRotation(c.pose.position, c.pose.rotation);
                }
                else if (exhibit.gameObject.activeSelf)
                {
                    exhibit.gameObject.SetActive(false);
                }

                if (!placement.ManualMode && !placement.PlaneDetectionAvailable && Time.time - m_PlacingSince > autoManualAfterSeconds)
                    placement.SetManualMode(true);

                if (ConfirmPressed()) ConfirmPlacement();
            }
            else
            {
                bool degraded = tracking != null &&
                    (tracking.Quality == TrackingQuality.Limited ||
                     (tracking.Quality == TrackingQuality.Tracking && anchors != null && !anchors.AnchorTracked));
                exhibit.SetTrackingDegraded(degraded);
            }
        }

        bool ConfirmPressed()
        {
            if (Time.time - m_PlacingSince < confirmGraceSeconds) return false;
            if (placement.PointerOverUI) return false;
            bool pressed = false;
            var ctrl = placement.PointingController;
            if (ctrl != null && ctrl.isActiveAndEnabled)
            {
                pressed = ctrl.selectInteractionState.activatedThisFrame ||
                          ctrl.activateInteractionState.activatedThisFrame ||
                          ctrl.uiPressInteractionState.activatedThisFrame;
            }
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) pressed = true;
#endif
            return pressed;
        }

        // ------------------------------------------------------------------ public actions (UI)

        public void ConfirmPlacement()
        {
            if (State != AppState.Placing || !placement.Current.valid) return;
            PlaceAt(placement.Current.pose, placement.Current.kind);
            var ctrl = placement.PointingController;
            if (ctrl != null) ctrl.SendHapticImpulse(0.3f, 0.08f);
        }

        /// <summary>Places and anchors the exhibit at a world pose (also used by automated tests).</summary>
        public void PlaceAt(Pose pose, SurfaceKind kind)
        {
            exhibit.gameObject.SetActive(true);
            exhibit.Configure(kind);
            anchors.Anchor(exhibit.transform, pose);
            exhibit.SetPreview(false);
            exhibit.SetTrackingDegraded(false);
            placement.EndPlacement();
            State = AppState.Placed;
            StateChanged?.Invoke();
        }

        public void Reposition()
        {
            anchors.Release(exhibit.transform);
            EnterPlacing();
        }

        public void ResetExperience()
        {
            exhibit.ResetSettings();
            placement.ResetManual();
            anchors.Release(exhibit.transform);
            EnterPlacing();
        }

        public void ToggleManualMode()
        {
            placement.SetManualMode(!placement.ManualMode);
            StateChanged?.Invoke();
        }

        public void AdjustManualHeight(float delta) => placement.AdjustManualSurface(delta);

        public void ToggleRadiation(RadiationKind kind)
        {
            var e = exhibit.Emitter;
            if (e != null) e.SetKindEnabled(kind, !e.IsKindEnabled(kind));
            StateChanged?.Invoke();
        }

        public void CycleScale()
        {
            exhibit.CycleScale();
            StateChanged?.Invoke();
        }

        void EnterPlacing()
        {
            State = AppState.Placing;
            m_PlacingSince = Time.time;
            exhibit.SetPreview(true);
            exhibit.SetTrackingDegraded(false);
            placement.BeginPlacement();
            StateChanged?.Invoke();
        }

        public void EditorConfigure(SpecimenExhibit e, SurfacePlacementController p, WorldAnchorController a, TrackingStatusMonitor t)
        {
            exhibit = e; placement = p; anchors = a; tracking = t;
        }
    }
}
