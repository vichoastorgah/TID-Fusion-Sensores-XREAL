using System;
using UnityEngine;

namespace RadiationLab
{
    public enum AppState { Placing, Placed }

    /// <summary>
    /// Simple flow designed for "put on the glasses and look":
    ///  1. On launch the exhibit appears immediately ~1.3 m in front of the user on the estimated
    ///     floor, already anchored, with radiation running.
    ///  2. For the first seconds, if XREAL detects the real floor under it, it settles onto that floor.
    ///  3. To move it: point at the jar and tap (or press "Mover") -> it follows the pointer over
    ///     detected surfaces -> tap again to drop it. Feedback: toast + contact-ring pulse + haptic.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class RadLabApp : MonoBehaviour
    {
        [SerializeField] SpecimenExhibit exhibit;
        [SerializeField] SurfacePlacementController placement;
        [SerializeField] WorldAnchorController anchors;
        [SerializeField] TrackingStatusMonitor tracking;
        [SerializeField] LabUI ui;

        [Header("Immediate visualization")]
        [SerializeField] bool autoPlaceOnStart = true;
        [Tooltip("Wait for the first head poses before auto-placing (s).")]
        [SerializeField] float autoPlaceDelay = 0.8f;
        [SerializeField] float autoPlaceDistance = 1.3f;
        [Tooltip("For this long after auto-placement, snap onto the real floor once XREAL detects it (s).")]
        [SerializeField] float floorSnapWindow = 25f;

        [Header("Placement")]
        [Tooltip("Switch to the manual virtual surface if nothing is detected for this long while moving (s).")]
        [SerializeField] float autoManualAfterSeconds = 6f;
        [SerializeField] float confirmGraceSeconds = 0.35f;

        public AppState State { get; private set; } = AppState.Placing;
        public SpecimenExhibit Exhibit => exhibit;
        public SurfacePlacementController Placement => placement;
        public WorldAnchorController Anchors => anchors;
        public TrackingStatusMonitor Tracking => tracking;
        public bool HasBeenPlaced { get; private set; }
        public event Action StateChanged;

        float m_PlacingSince;
        float m_StartTime;
        float m_SnapUntil;
        Pose m_LastPose;
        SurfaceKind m_LastKind;

        void Awake()
        {
            if (exhibit == null) exhibit = FindObjectOfType<SpecimenExhibit>(true);
            if (placement == null) placement = FindObjectOfType<SurfacePlacementController>(true);
            if (anchors == null) anchors = FindObjectOfType<WorldAnchorController>(true);
            if (tracking == null) tracking = FindObjectOfType<TrackingStatusMonitor>(true);
            if (ui == null) ui = FindObjectOfType<LabUI>(true);
            // The exhibit must live in world space, never under the camera or the XR rig.
            if (exhibit != null && exhibit.transform.parent != null) exhibit.transform.SetParent(null, true);
        }

        void OnEnable() => Localization.Changed += RefreshPlacard;
        void OnDisable() => Localization.Changed -= RefreshPlacard;

        void Start()
        {
            m_StartTime = Time.time;
            RefreshPlacard();
            if (autoPlaceOnStart)
            {
                // Hidden for a moment while the first head poses arrive, then placed automatically.
                State = AppState.Placing;
                exhibit.gameObject.SetActive(false);
                placement.EndPlacement();
            }
            else
            {
                EnterPlacing();
            }
        }

        void RefreshPlacard()
        {
            if (exhibit != null) exhibit.SetPlacardText(Localization.T("placard"));
        }

        void Update()
        {
            if (exhibit == null || placement == null) return;
            bool pressed = XrInput.PressedThisFrame(placement.PointingController);

            if (!HasBeenPlaced && autoPlaceOnStart && !placement.Active)
            {
                if (Time.time - m_StartTime >= autoPlaceDelay) AutoPlace();
                return;
            }

            if (State == AppState.Placing) UpdatePlacing(pressed);
            else UpdatePlaced(pressed);
        }

        void UpdatePlacing(bool pressed)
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

            float t = Time.time - m_PlacingSince;
            if (!placement.ManualMode &&
                ((!placement.PlaneDetectionAvailable && t > autoManualAfterSeconds) || placement.SecondsWithoutSurface > autoManualAfterSeconds))
            {
                placement.SetManualMode(true);
                ui?.ShowToast("toast.manual");
                StateChanged?.Invoke();
            }

            if (pressed && t >= confirmGraceSeconds && !placement.PointerOverUI)
            {
                if (placement.Current.valid) ConfirmPlacement();
                else ui?.ShowToast("toast.nosurface");
            }
        }

        void UpdatePlaced(bool pressed)
        {
            // Dim only on head-tracking problems (anchor state alone can be "limited" while the map grows).
            bool degraded = tracking != null && tracking.Quality == TrackingQuality.Limited;
            exhibit.SetTrackingDegraded(degraded);
            // Rotation-only hardware (e.g. XREAL One without XREAL Eye): turn the specimen instead of walking around it.
            exhibit.Turntable = tracking != null && tracking.Quality == TrackingQuality.OrientationOnly;

            // Auto-placement can happen before XREAL's anchor subsystem is running: upgrade to a spatial anchor later.
            if (anchors != null && !anchors.UsingSpatialAnchor && !anchors.AnchorRejected && anchors.AnchorsAvailable &&
                tracking != null && tracking.IsWorldLockReliable)
                anchors.Anchor(exhibit.transform, new Pose(exhibit.transform.position, exhibit.transform.rotation));

            // Settle onto the real floor once it is detected (only shortly after the automatic placement).
            if (Time.time < m_SnapUntil && m_LastKind == SurfaceKind.Floor &&
                placement.TryFindFloorBelow(m_LastPose.position, out float floorY) &&
                Mathf.Abs(floorY - m_LastPose.position.y) > 0.02f)
            {
                var p = m_LastPose;
                p.position.y = floorY;
                m_SnapUntil = 0f;
                PlaceAt(p, SurfaceKind.Floor, silent: true);
                ui?.ShowToast("toast.snapped");
            }

            // Point at the jar and tap to pick it up.
            if (pressed && !placement.PointerOverUI)
            {
                Ray ray = placement.GetPointingRay(out _);
                if (exhibit.RayHits(ray, 6f, out _)) Reposition();
            }
        }

        void AutoPlace()
        {
            var head = placement.Head != null ? placement.Head.transform : Camera.main.transform;
            Vector3 fwd = head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 pos = head.position + fwd * autoPlaceDistance;
            pos.y = placement.TryFindFloorBelow(pos, out float floorY) ? floorY : placement.EstimatedFloorY;
            var rot = Quaternion.LookRotation(-fwd, Vector3.up); // label faces the user
            PlaceAt(new Pose(pos, rot), SurfaceKind.Floor, silent: true);
            m_SnapUntil = Time.time + floorSnapWindow;
            ui?.ShowToast("toast.ready", 9f);
        }

        // ------------------------------------------------------------------ public actions

        public void ConfirmPlacement()
        {
            if (State != AppState.Placing) return;
            if (!placement.Current.valid)
            {
                ui?.ShowToast("toast.nosurface");
                return;
            }
            PlaceAt(placement.Current.pose, placement.Current.kind);
        }

        /// <summary>Places and anchors the exhibit at a world pose (also used by automated tests).</summary>
        public void PlaceAt(Pose pose, SurfaceKind kind, bool silent = false)
        {
            exhibit.gameObject.SetActive(true);
            exhibit.Configure(kind);
            anchors.Anchor(exhibit.transform, pose);
            exhibit.SetPreview(false);
            exhibit.SetTrackingDegraded(false);
            exhibit.PlayPlacedPulse();
            placement.EndPlacement();
            m_LastPose = pose;
            m_LastKind = kind;
            HasBeenPlaced = true;
            State = AppState.Placed;
            if (!silent)
            {
                m_SnapUntil = 0f; // the user chose this spot: never move it automatically
                ui?.ShowToast("toast.placed");
                var ctrl = placement.PointingController;
                if (ctrl != null) ctrl.SendHapticImpulse(0.35f, 0.08f);
            }
            StateChanged?.Invoke();
        }

        /// <summary>Picks the exhibit up: it follows the pointer until the next tap.</summary>
        public void Reposition()
        {
            anchors.Release(exhibit.transform);
            EnterPlacing();
            ui?.ShowToast("toast.moving");
        }

        public void ResetExperience()
        {
            exhibit.ResetSettings();
            placement.ResetManual();
            anchors.Release(exhibit.transform);
            HasBeenPlaced = false;
            m_StartTime = Time.time;
            exhibit.gameObject.SetActive(false);
            placement.EndPlacement();
            State = AppState.Placing;
            StateChanged?.Invoke();
        }

        public void AdjustManualHeight(float delta) => placement.AdjustManualSurface(delta);

        public void ToggleRadiation(RadiationKind kind)
        {
            var e = exhibit.Emitter;
            if (e != null) e.SetKindEnabled(kind, !e.IsKindEnabled(kind));
            StateChanged?.Invoke();
        }

        ComptonDemo m_Compton;

        /// <summary>Compton scattering demonstration inside the jar (null if missing).</summary>
        public ComptonDemo Compton => m_Compton != null ? m_Compton : (m_Compton = exhibit != null ? exhibit.GetComponentInChildren<ComptonDemo>(true) : null);

        public void ToggleCompton()
        {
            var c = Compton;
            if (c == null) return;
            c.SetActive(!c.Active);
            ui?.ShowToast(c.Active ? "toast.compton.on" : "toast.compton.off", 4f);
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
