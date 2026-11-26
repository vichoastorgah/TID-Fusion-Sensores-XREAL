using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
#if RADLAB_ARFOUNDATION
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif

namespace RadiationLab
{
    /// <summary>A candidate placement on a real (or manually defined) horizontal surface.</summary>
    public struct PlacementCandidate
    {
        public bool valid;
        public Pose pose;            // position on the surface, yaw facing the user
        public SurfaceKind kind;
        public bool onDetectedPlane; // false = manual virtual surface
    }

    /// <summary>
    /// Finds where the exhibit can stand. Primary path: XREAL plane detection through
    /// AR Foundation (horizontal, upward-facing planes, ray vs. plane polygon test with a
    /// tolerance because detected planes are usually smaller than the real surface).
    /// Fallback: a manual virtual surface whose height the user adjusts, for hardware or
    /// environments where planes cannot be detected (dark rooms, featureless floors, outdoors).
    /// The pointing ray comes from the XREAL controller (phone / Beam Pro) or, if it is not
    /// tracked, from the head (gaze).
    /// </summary>
    public class SurfacePlacementController : MonoBehaviour
    {
        [SerializeField] XROrigin origin;
        [SerializeField] Camera head;
        [SerializeField] Transform reticle;
        [SerializeField] Renderer reticleRenderer;
        [Tooltip("Controller used to point (right hand preferred).")]
        [SerializeField] ActionBasedController pointingController;
        [SerializeField] XRRayInteractor pointingRay;
#if RADLAB_ARFOUNDATION
        [SerializeField] ARPlaneManager planeManager;
#endif
        [Header("Rules")]
        [SerializeField] float maxDistance = 6f;
        [SerializeField] float minDistance = 0.35f;
        [Tooltip("A hit up to this far outside a detected plane polygon still counts (planes grow over time).")]
        [SerializeField] float polygonTolerance = 0.25f;
        [Tooltip("Surfaces lower than this below the eyes are treated as floor (pedestal); higher ones as tables.")]
        [SerializeField] float floorBelowEyes = 1.15f;
        [Tooltip("Assumed eye height used to initialise the manual surface (m).")]
        [SerializeField] float assumedEyeHeight = 1.55f;
        [SerializeField] float reticleSize = 0.14f;

        public PlacementCandidate Current { get; private set; }
        public bool Active { get; private set; }
        public bool ManualMode { get; private set; }
        public float ManualSurfaceY { get; private set; }
        public bool PlaneDetectionAvailable { get; private set; }
        public int DetectedHorizontalPlanes { get; private set; }
        /// <summary>Seconds in the current placement session without any valid detected surface.</summary>
        public float SecondsWithoutSurface { get; private set; }
        /// <summary>Set by LabUI each frame when the pointing ray is over one of the panels.</summary>
        public bool PointerOverUI { get; set; }

        static readonly int k_Color = Shader.PropertyToID("_Color");
        static readonly int k_GridAlpha = Shader.PropertyToID("_RadGridAlpha");
        static readonly int k_ReticlePos = Shader.PropertyToID("_RadReticlePos");

        MaterialPropertyBlock m_Block;
        Vector3 m_SmoothedPos;
        bool m_HasSmoothed;
        float m_GridAlpha;
        readonly List<Vector2> m_Poly = new List<Vector2>();

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            if (origin == null) origin = FindObjectOfType<XROrigin>();
            if (head == null) head = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
            ResolveController();
#if RADLAB_ARFOUNDATION
            if (planeManager == null) planeManager = FindObjectOfType<ARPlaneManager>();
            if (planeManager != null) planeManager.planesChanged += OnPlanesChanged;
#endif
            if (reticle != null) reticle.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
#if RADLAB_ARFOUNDATION
            if (planeManager != null) planeManager.planesChanged -= OnPlanesChanged;
#endif
        }

        void ResolveController()
        {
            if (pointingController != null) return;
            foreach (var c in FindObjectsOfType<ActionBasedController>(true))
            {
                if (c.name.Contains("Right")) { pointingController = c; break; }
                if (pointingController == null) pointingController = c;
            }
            if (pointingRay == null && pointingController != null)
                pointingRay = pointingController.GetComponentInChildren<XRRayInteractor>(true);
        }

        public ActionBasedController PointingController => pointingController;

        public void BeginPlacement()
        {
            Active = true;
            SecondsWithoutSurface = 0f;
            m_HasSmoothed = false;
            Current = default;
            if (reticle != null) reticle.gameObject.SetActive(true);
            SetPlaneVisuals(true);
        }

        public void EndPlacement()
        {
            Active = false;
            if (reticle != null) reticle.gameObject.SetActive(false);
            SetPlaneVisuals(false);
        }

        public void SetManualMode(bool manual)
        {
            if (manual && !ManualMode && head != null)
                ManualSurfaceY = head.transform.position.y - assumedEyeHeight;
            ManualMode = manual;
            m_HasSmoothed = false;
        }

        public void AdjustManualSurface(float delta) => ManualSurfaceY += delta;

        /// <summary>Floor height estimate when no plane is known: eye height minus a typical standing eye height.</summary>
        public float EstimatedFloorY => (head != null ? head.transform.position.y : 1.55f) - assumedEyeHeight;

        public Camera Head => head;

        /// <summary>Finds a detected horizontal plane under (x, z) that is low enough to be the floor.</summary>
        public bool TryFindFloorBelow(Vector3 p, out float floorY)
        {
            floorY = 0f;
#if RADLAB_ARFOUNDATION
            if (planeManager == null || head == null) return false;
            bool found = false;
            float bestY = float.MinValue;
            foreach (var plane in planeManager.trackables)
            {
                if (plane == null || plane.subsumedBy != null || plane.alignment != PlaneAlignment.HorizontalUp) continue;
                if (plane.trackingState == TrackingState.None) continue;
                float y = plane.transform.position.y;
                if (head.transform.position.y - y < floorBelowEyes) continue; // tables are not the floor
                if (!WithinPlane(plane, new Vector3(p.x, y, p.z))) continue;
                if (y > bestY) { bestY = y; found = true; }
            }
            floorY = bestY;
            return found;
#else
            return false;
#endif
        }

        public void ResetManual()
        {
            ManualMode = false;
            ManualSurfaceY = head != null ? head.transform.position.y - assumedEyeHeight : 0f;
        }

        void Update()
        {
#if RADLAB_ARFOUNDATION
            PlaneDetectionAvailable = planeManager != null && planeManager.subsystem != null && planeManager.subsystem.running;
#else
            PlaneDetectionAvailable = false;
#endif
            m_GridAlpha = Mathf.MoveTowards(m_GridAlpha, Active ? 1f : 0f, Time.deltaTime * 3f);
            Shader.SetGlobalFloat(k_GridAlpha, m_GridAlpha);
            if (!Active || head == null) return;

            if (PointerOverUI) return; // keep the last candidate while the user presses a button

            Ray ray = GetPointingRay();
            var candidate = new PlacementCandidate();
            bool found = TryDetectedPlanes(ray, ref candidate);
            if (!found && ManualMode) found = TryManualSurface(ray, ref candidate);

            if (found)
            {
                if (candidate.onDetectedPlane) SecondsWithoutSurface = 0f;
                Vector3 target = candidate.pose.position;
                m_SmoothedPos = m_HasSmoothed ? Vector3.Lerp(m_SmoothedPos, target, 1f - Mathf.Exp(-Time.deltaTime * 18f)) : target;
                m_HasSmoothed = true;
                candidate.pose.position = m_SmoothedPos;
                candidate.pose.rotation = FaceUser(m_SmoothedPos);
                candidate.kind = Classify(m_SmoothedPos.y);
            }
            else
            {
                SecondsWithoutSurface += Time.deltaTime;
            }
            Current = candidate;
            UpdateReticle(ray, candidate);
        }

        Ray GetPointingRay() => GetPointingRay(out _);

        /// <summary>
        /// Ray used for placement and UI: XRI controller (if its pose is tracked), else the XREAL
        /// controller device read directly, else head gaze.
        /// </summary>
        public Ray GetPointingRay(out bool fromController)
        {
            fromController = true;
            if (pointingController != null && pointingController.isActiveAndEnabled)
            {
                var tracking = pointingController.currentControllerState != null
                    ? pointingController.currentControllerState.inputTrackingState
                    : UnityEngine.XR.InputTrackingState.None;
                if ((tracking & UnityEngine.XR.InputTrackingState.Rotation) != 0)
                {
                    Transform t = pointingRay != null && pointingRay.rayOriginTransform != null
                        ? pointingRay.rayOriginTransform : pointingController.transform;
                    return new Ray(t.position, t.forward);
                }
            }
            if (XrInput.TryGetXrealControllerPose(out var local) && origin != null && origin.CameraFloorOffsetObject != null)
            {
                Transform space = origin.CameraFloorOffsetObject.transform;
                return new Ray(space.TransformPoint(local.position), space.rotation * (local.rotation * Vector3.forward));
            }
            fromController = false;
            Transform h = head != null ? head.transform : Camera.main.transform;
            return new Ray(h.position, h.forward);
        }

        Quaternion FaceUser(Vector3 pos)
        {
            Vector3 toUser = head.transform.position - pos;
            toUser.y = 0f;
            if (toUser.sqrMagnitude < 1e-4f) toUser = -head.transform.forward;
            toUser.y = 0f;
            return Quaternion.LookRotation(toUser.normalized, Vector3.up);
        }

        SurfaceKind Classify(float surfaceY)
        {
            float below = head.transform.position.y - surfaceY;
            return below > floorBelowEyes ? SurfaceKind.Floor : SurfaceKind.Table;
        }

        bool TryDetectedPlanes(Ray ray, ref PlacementCandidate candidate)
        {
            DetectedHorizontalPlanes = 0;
#if RADLAB_ARFOUNDATION
            if (planeManager == null) return false;
            float best = float.MaxValue;
            foreach (var plane in planeManager.trackables)
            {
                if (plane == null || plane.subsumedBy != null) continue;
                if (plane.alignment != PlaneAlignment.HorizontalUp) continue;
                if (plane.trackingState == TrackingState.None) continue;
                DetectedHorizontalPlanes++;

                var p = new Plane(plane.transform.up, plane.transform.position);
                if (!p.Raycast(ray, out float dist)) continue;
                if (dist < minDistance || dist > maxDistance || dist >= best) continue;
                Vector3 hit = ray.GetPoint(dist);
                if (!WithinPlane(plane, hit)) continue;
                best = dist;
                candidate.valid = true;
                candidate.onDetectedPlane = true;
                candidate.pose = new Pose(new Vector3(hit.x, plane.transform.position.y, hit.z), Quaternion.identity);
            }
            return candidate.valid;
#else
            return false;
#endif
        }

#if RADLAB_ARFOUNDATION
        bool WithinPlane(ARPlane plane, Vector3 worldHit)
        {
            Vector3 local = plane.transform.InverseTransformPoint(worldHit);
            Vector2 q = new Vector2(local.x, local.z);
            var boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3)
            {
                Vector2 c = plane.centerInPlaneSpace, e = plane.extents;
                return Mathf.Abs(q.x - c.x) <= e.x + polygonTolerance && Mathf.Abs(q.y - c.y) <= e.y + polygonTolerance;
            }
            m_Poly.Clear();
            for (int i = 0; i < boundary.Length; i++) m_Poly.Add(boundary[i]);
            if (PointInPolygon(q, m_Poly)) return true;
            return DistanceToPolygon(q, m_Poly) <= polygonTolerance;
        }
#endif

        bool TryManualSurface(Ray ray, ref PlacementCandidate candidate)
        {
            var p = new Plane(Vector3.up, new Vector3(0f, ManualSurfaceY, 0f));
            Vector3 hit;
            if (p.Raycast(ray, out float dist) && dist >= minDistance && dist <= maxDistance)
            {
                hit = ray.GetPoint(dist);
            }
            else
            {
                // Pointing at or above the horizon: put it 1.4 m ahead on the manual surface.
                Vector3 fwd = ray.direction; fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-4f) fwd = head.transform.forward;
                fwd.y = 0f;
                hit = head.transform.position + fwd.normalized * 1.4f;
                hit.y = ManualSurfaceY;
            }
            candidate.valid = true;
            candidate.onDetectedPlane = false;
            candidate.pose = new Pose(hit, Quaternion.identity);
            return true;
        }

        void UpdateReticle(Ray ray, PlacementCandidate c)
        {
            if (reticle == null) return;
            Color color;
            if (c.valid)
            {
                reticle.SetPositionAndRotation(c.pose.position + Vector3.up * 0.003f, c.pose.rotation);
                color = c.onDetectedPlane ? new Color(0.25f, 0.95f, 0.85f) : new Color(1f, 0.72f, 0.25f);
                Shader.SetGlobalVector(k_ReticlePos, c.pose.position);
            }
            else
            {
                // No surface: show a dim ring floating along the ray.
                Vector3 pos = ray.GetPoint(1.5f);
                reticle.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.ProjectOnPlane(-ray.direction, Vector3.up).sqrMagnitude > 1e-4f
                    ? Vector3.ProjectOnPlane(-ray.direction, Vector3.up) : Vector3.forward, Vector3.up));
                color = new Color(0.9f, 0.35f, 0.3f) * 0.6f;
                Shader.SetGlobalVector(k_ReticlePos, pos);
            }
            reticle.localScale = Vector3.one * reticleSize;
            if (reticleRenderer != null)
            {
                reticleRenderer.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_Color, color);
                reticleRenderer.SetPropertyBlock(m_Block);
            }
        }

        // ------------------------------------------------------------------ plane visuals

#if RADLAB_ARFOUNDATION
        void OnPlanesChanged(ARPlanesChangedEventArgs args)
        {
            foreach (var p in args.added) SetRendererVisible(p, Active);
        }

        static void SetRendererVisible(ARPlane plane, bool visible)
        {
            foreach (var r in plane.GetComponentsInChildren<Renderer>()) r.enabled = visible;
        }
#endif

        void SetPlaneVisuals(bool visible)
        {
#if RADLAB_ARFOUNDATION
            if (planeManager == null) return;
            foreach (var plane in planeManager.trackables) SetRendererVisible(plane, visible);
#endif
        }

        // ------------------------------------------------------------------ geometry helpers

        static bool PointInPolygon(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if (((a.y > p.y) != (b.y > p.y)) && (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y + 1e-12f) + a.x))
                    inside = !inside;
            }
            return inside;
        }

        static float DistanceToPolygon(Vector2 p, List<Vector2> poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[j], b = poly[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        public void EditorConfigure(XROrigin o, Camera h, Transform ret, Renderer retR)
        {
            origin = o; head = h; reticle = ret; reticleRenderer = retR;
        }
    }
}
