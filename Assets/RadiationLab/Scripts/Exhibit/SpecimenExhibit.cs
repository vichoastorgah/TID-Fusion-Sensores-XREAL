using TMPro;
using UnityEngine;

namespace RadiationLab
{
    /// <summary>Kind of real surface the exhibit stands on.</summary>
    public enum SurfaceKind
    {
        /// <summary>Floor or ground: the jar is shown on a display pedestal at inspection height.</summary>
        Floor,
        /// <summary>Bench, desk or table: the jar sits directly on the surface.</summary>
        Table,
    }

    /// <summary>
    /// Root of the exhibit (pedestal, jar, specimen, radiation). Its origin is the contact
    /// point with the real surface, +Y up, +Z towards the user at placement time.
    /// The exhibit never rotates or moves by itself: only RadLabApp places it.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpecimenExhibit : MonoBehaviour
    {
        [SerializeField] JarSpec jar = new JarSpec();
        [SerializeField] Transform jarRoot;
        [SerializeField] GameObject pedestal;
        [Tooltip("Platform rim + acrylic disc; scaled in XZ to fit the jar footprint.")]
        [SerializeField] Transform pedestalTop;
        [SerializeField] float pedestalHeight = 1.05f;
        [SerializeField] Transform contactRing;
        [SerializeField] Renderer contactRingRenderer;
        [Tooltip("Renderers whose shader exposes _Dim (glass, acrylic, glow, mineral).")]
        [SerializeField] Renderer[] dimmableRenderers;
        [SerializeField] RadiationEmitter emitter;
        [SerializeField] Transform placardRoot;
        [SerializeField] TMP_Text placard;
        [SerializeField] float[] scaleSteps = { 1f, 2f, 3f };
        [SerializeField] int defaultScaleIndex = 1;

        public SurfaceKind Kind { get; private set; } = SurfaceKind.Floor;
        public float DisplayScale => scaleSteps[Mathf.Clamp(m_ScaleIndex, 0, scaleSteps.Length - 1)];
        public RadiationEmitter Emitter => emitter;
        public JarSpec Jar => jar;
        public Transform JarRoot => jarRoot;
        public bool IsPreview => m_Preview;
        public bool IsDegraded => m_Degraded;

        /// <summary>World-space centre of the jar (for UI placement).</summary>
        public Vector3 JarCenterWorld => jarRoot.TransformPoint(new Vector3(0f, jar.TotalHeight * 0.5f, 0f));
        public float JarWorldRadius => jar.outerRadius * DisplayScale;

        static readonly int k_Dim = Shader.PropertyToID("_Dim");
        static readonly int k_Intensity = Shader.PropertyToID("_Intensity");

        int m_ScaleIndex;
        bool m_Preview;
        bool m_Degraded;
        float m_Dim = 1f;
        float m_AppliedDim = -1f;
        MaterialPropertyBlock m_Block;

        void Awake()
        {
            m_ScaleIndex = defaultScaleIndex;
            m_Block = new MaterialPropertyBlock();
            Apply();
        }

        public void Configure(SurfaceKind kind)
        {
            if (Kind == kind) return;
            Kind = kind;
            Apply();
        }

        public void CycleScale()
        {
            m_ScaleIndex = (m_ScaleIndex + 1) % scaleSteps.Length;
            Apply();
        }

        public void ResetSettings()
        {
            m_ScaleIndex = defaultScaleIndex;
            if (emitter != null)
            {
                emitter.SetKindEnabled(RadiationKind.Alpha, true);
                emitter.SetKindEnabled(RadiationKind.Beta, true);
                emitter.SetKindEnabled(RadiationKind.Gamma, true);
            }
            Apply();
        }

        /// <summary>Preview while the user is choosing a spot: dimmed glass, radiation off.</summary>
        public void SetPreview(bool preview) => m_Preview = preview;

        /// <summary>Tracking is unreliable: fade the exhibit so a drifting pose is not mistaken for reality.</summary>
        public void SetTrackingDegraded(bool degraded) => m_Degraded = degraded;

        public void SetPlacardText(string richText)
        {
            if (placard != null) placard.text = richText;
        }

        void Update()
        {
            // Degraded tracking dims only moderately: the radiation must stay clearly visible.
            float target = m_Preview ? 0.5f : (m_Degraded ? 0.6f : 1f);
            m_Dim = Mathf.MoveTowards(m_Dim, target, Time.deltaTime * 2.5f);
            // Radiation stays visible even while the jar is being moved.
            if (emitter != null) emitter.SetMasterIntensity(m_Preview ? 0.5f : (m_Degraded ? 0.6f : 1f));

            // Turntable for rotation-only (3DoF) hardware: lets the user see every side without walking.
            if (Turntable && jarRoot != null)
            {
                m_Yaw = Mathf.Repeat(m_Yaw + turntableSpeed * Time.deltaTime, 360f);
                jarRoot.localRotation = Quaternion.Euler(0f, m_Yaw, 0f);
            }

            if (Mathf.Abs(m_Dim - m_AppliedDim) > 0.002f)
            {
                m_AppliedDim = m_Dim;
                if (dimmableRenderers != null)
                {
                    foreach (var r in dimmableRenderers)
                    {
                        if (r == null) continue;
                        r.GetPropertyBlock(m_Block);
                        m_Block.SetFloat(k_Dim, m_Dim);
                        r.SetPropertyBlock(m_Block);
                    }
                }
            }

            if (contactRingRenderer != null)
            {
                float pulse = m_Preview ? 0.75f + 0.25f * Mathf.Sin(Time.time * 4f) : 0.32f;
                if (Time.time < m_PulseUntil) pulse = Mathf.Lerp(0.32f, 1.6f, (m_PulseUntil - Time.time) / 1.2f);
                contactRingRenderer.GetPropertyBlock(m_Block);
                m_Block.SetFloat(k_Intensity, pulse);
                contactRingRenderer.SetPropertyBlock(m_Block);
            }
        }

        void Apply()
        {
            if (jarRoot == null) return;
            float s = DisplayScale;
            bool onPedestal = Kind == SurfaceKind.Floor;

            if (pedestal != null) pedestal.SetActive(onPedestal);
            jarRoot.localPosition = new Vector3(0f, onPedestal ? pedestalHeight : 0f, 0f);
            jarRoot.localRotation = Quaternion.Euler(0f, m_Yaw, 0f);
            jarRoot.localScale = Vector3.one * s;

            if (pedestalTop != null)
            {
                float r = jar.outerRadius * s + 0.03f;
                pedestalTop.localScale = new Vector3(r, 1f, r);
            }

            if (contactRing != null)
            {
                float r = onPedestal ? 0.24f : jar.outerRadius * s + 0.025f;
                contactRing.localPosition = new Vector3(0f, 0.002f, 0f);
                contactRing.localScale = new Vector3(r, 1f, r);
            }

            if (placardRoot != null)
            {
                if (onPedestal)
                {
                    // Small plaque on the front of the column, tilted towards a standing viewer.
                    placardRoot.localPosition = new Vector3(0f, pedestalHeight - 0.16f, 0.045f);
                    placardRoot.localRotation = Quaternion.Euler(25f, 180f, 0f);
                }
                else
                {
                    // Card lying on the table in front of the jar.
                    placardRoot.localPosition = new Vector3(0f, 0.004f, jar.outerRadius * s + 0.075f);
                    placardRoot.localRotation = Quaternion.Euler(72f, 180f, 0f);
                }
            }
        }

        float m_PulseUntil;
        float m_Yaw;
        [Tooltip("Turntable speed used on rotation-only (3DoF) hardware (deg/s).")]
        [SerializeField] float turntableSpeed = 12f;

        /// <summary>When true the jar (with its radiation) turns slowly about its vertical axis.</summary>
        public bool Turntable { get; set; }

        /// <summary>Short bright pulse of the contact ring: visual confirmation of a successful placement.</summary>
        public void PlayPlacedPulse() => m_PulseUntil = Time.time + 1.2f;

        /// <summary>Distance along the ray to the exhibit's bounding cylinder (jar and, on the floor, the pedestal top).</summary>
        public bool RayHits(Ray ray, float maxDistance, out float distance)
        {
            distance = 0f;
            if (!gameObject.activeInHierarchy) return false;
            float s = DisplayScale;
            float radius = jar.outerRadius * s + 0.05f;
            float y0 = transform.position.y + (Kind == SurfaceKind.Floor ? pedestalHeight - 0.15f : 0f);
            float y1 = transform.position.y + (Kind == SurfaceKind.Floor ? pedestalHeight : 0f) + jar.TotalHeight * s + 0.04f;
            Vector3 c = transform.position;
            for (float d = 0.05f; d <= maxDistance; d += 0.01f)
            {
                Vector3 p = ray.GetPoint(d);
                if (p.y < y0 || p.y > y1) continue;
                float dx = p.x - c.x, dz = p.z - c.z;
                if (dx * dx + dz * dz <= radius * radius) { distance = d; return true; }
            }
            return false;
        }

        /// <summary>Applies layout outside Play mode (editor validation renders).</summary>
        public void EditorPreview(SurfaceKind kind, int scaleIndex)
        {
            Kind = kind;
            m_ScaleIndex = Mathf.Clamp(scaleIndex, 0, scaleSteps.Length - 1);
            Apply();
        }

        // ------------------------------------------------------------------ editor wiring

        public void EditorConfigure(JarSpec spec, Transform jarRootT, GameObject pedestalGo, Transform pedestalTopT, float pedestalH,
            Transform ring, Renderer ringRenderer, Renderer[] dimmables, RadiationEmitter emitterC, Transform placardT, TMP_Text placardText)
        {
            jar = spec;
            jarRoot = jarRootT;
            pedestal = pedestalGo;
            pedestalTop = pedestalTopT;
            pedestalHeight = pedestalH;
            contactRing = ring;
            contactRingRenderer = ringRenderer;
            dimmableRenderers = dimmables;
            emitter = emitterC;
            placardRoot = placardT;
            placard = placardText;
        }
    }
}
