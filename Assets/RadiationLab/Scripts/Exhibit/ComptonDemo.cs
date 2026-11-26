using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RadiationLab
{
    /// <summary>One illustrative Compton scattering event (jar-local geometry, energies in keV).</summary>
    public struct ComptonEvent
    {
        public float E0, E1, Te;          // incident photon, scattered photon, electron kinetic energy (keV)
        public float thetaDeg;            // photon scattering angle
        public float electronAngleDeg;    // electron angle relative to the incident direction
        public float beta;                // electron speed / c
        public string nuclide;
        public Vector3 S, P, d0, d1, de;  // start, interaction point, incident / scattered / electron directions
        public float lengthIn, lengthOut, lengthElectron;
    }

    /// <summary>
    /// Didactic Compton scattering demonstration inside the jar (one event at a time, repeating).
    ///
    /// Physics used (exact for a free electron at rest):
    ///   E' = E / (1 + (E / m_e c^2)(1 - cos θ)),   T_e = E - E',   p_e = p_γ - p_γ'  (momentum conservation)
    /// θ is sampled from the Klein–Nishina distribution; angles below <see cref="minAngleDeg"/> are rejected so the
    /// deflection is visible (didactic bias). Incident energies are real U-238-series gamma lines. The interaction
    /// happens with an electron of the air inside the jar; the recoil electron stops in the glass (its range in glass
    /// is far below 3 mm). Motion is slowed down enormously; the photon wave pattern's wavelength grows with
    /// 1/E as a qualitative cue (the real Compton shift is picometres). Not a Monte Carlo transport simulation.
    /// </summary>
    public class ComptonDemo : MonoBehaviour
    {
        [SerializeField] JarSpec jar = new JarSpec();
        [SerializeField] MeshFilter specimen;
        [SerializeField] RadiationEmitter emitter;
        [SerializeField] Mesh sphereMesh;
        [SerializeField] Material lineMaterial;
        [SerializeField] Material headMaterial;

        [Header("Timing (illustrative)")]
        [Tooltip("Visual photon speed in m/s at 1:1 jar scale (both photons travel at c, so they share this speed).")]
        [SerializeField] float photonSpeed = 0.035f;
        [SerializeField] float scatteredLength = 0.16f;
        [SerializeField] float holdSeconds = 2.2f;
        [SerializeField] float pauseSeconds = 1.3f;
        [SerializeField] float minAngleDeg = 25f;
        [Tooltip("Background radiation intensity while the demonstration runs (it is never switched off).")]
        [SerializeField] float backgroundDuringDemo = 0.6f;

        static readonly float[] k_Lines = { 609.3f, 351.9f, 1120.3f, 295.2f };
        static readonly string[] k_LineNuclides = { "Bi-214", "Pb-214", "Bi-214", "Pb-214" };
        const float k_Me = 511f;

        static readonly Color kIncident = new Color(1f, 0.97f, 0.92f);
        static readonly Color kScattered = new Color(1f, 0.42f, 0.80f);
        static readonly Color kElectron = new Color(0.78f, 1f, 0.32f);

        public bool Active { get; private set; }
        public ComptonEvent Current => m_Event;
        public int EventCount { get; private set; }

        ComptonEvent m_Event;
        float m_T;
        int m_LineIndex;
        readonly System.Random m_Rng = new System.Random(1923);
        bool m_Built;
        LineRenderer m_InLine, m_OutLine, m_ELine;
        Material m_InMat, m_OutMat, m_EMat;
        Renderer m_InHead, m_OutHead, m_EHead, m_Flash;
        TextMeshPro m_LblIn, m_LblOut, m_LblE, m_LblHit;
        MaterialPropertyBlock m_Block;
        readonly List<Vector3> m_EPath = new List<Vector3>();
        readonly List<float> m_EPathS = new List<float>();
        readonly List<Vector3> m_Tmp = new List<Vector3>();
        Camera m_Cam;

        static readonly int k_Color = Shader.PropertyToID("_Color");
        static readonly int k_Intensity = Shader.PropertyToID("_Intensity");

        // ------------------------------------------------------------------ public API

        public void SetActive(bool on)
        {
            if (on == Active) return;
            Active = on;
            if (on)
            {
                EnsureBuilt();
                NewEvent();
            }
            SetVisible(on);
            if (emitter != null) emitter.BackgroundFactor = on ? backgroundDuringDemo : 1f;
        }

        public void Replay()
        {
            if (Active) NewEvent();
        }

        float TotalDuration => EndOfMotion + holdSeconds + pauseSeconds;
        float EndOfMotion
        {
            get
            {
                float tIn = m_Event.lengthIn / photonSpeed;
                float tOut = m_Event.lengthOut / photonSpeed;
                float tE = m_Event.lengthElectron / Mathf.Max(0.05f, m_Event.beta * photonSpeed);
                return tIn + Mathf.Max(tOut, tE);
            }
        }

        void Update()
        {
            if (!Active) return;
            m_T += Time.deltaTime;
            if (m_T > TotalDuration) NewEvent();
            Evaluate(m_T);
        }

        void OnDisable()
        {
            if (emitter != null) emitter.BackgroundFactor = 1f;
        }

        // ------------------------------------------------------------------ physics

        public static float ScatteredEnergy(float e0, float thetaRad) => e0 / (1f + e0 / k_Me * (1f - Mathf.Cos(thetaRad)));

        /// <summary>Klein–Nishina weight per unit solid angle (max = 2 at θ = 0).</summary>
        static float KleinNishina(float e0, float cosT)
        {
            float r = 1f / (1f + e0 / k_Me * (1f - cosT));
            return r * r * (r + 1f / r - (1f - cosT * cosT));
        }

        float SampleTheta(float e0)
        {
            float minCos = Mathf.Cos(minAngleDeg * Mathf.Deg2Rad);
            for (int i = 0; i < 1000; i++)
            {
                float c = (float)m_Rng.NextDouble() * 2f - 1f;
                if (c > minCos) continue;
                if ((float)m_Rng.NextDouble() * 2f <= KleinNishina(e0, c)) return Mathf.Acos(c);
            }
            return 90f * Mathf.Deg2Rad;
        }

        /// <summary>Builds a full event for incident energy e0 along d0, scattering angle theta and azimuth phi.</summary>
        public static ComptonEvent Scatter(float e0, Vector3 d0, float thetaRad, float phiRad)
        {
            d0.Normalize();
            Vector3 u = Vector3.Cross(d0, Mathf.Abs(d0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            u = Quaternion.AngleAxis(phiRad * Mathf.Rad2Deg, d0) * u;
            Vector3 d1 = (d0 * Mathf.Cos(thetaRad) + u * Mathf.Sin(thetaRad)).normalized;
            float e1 = ScatteredEnergy(e0, thetaRad);
            Vector3 pe = e0 * d0 - e1 * d1;                 // keV/c
            float te = e0 - e1;
            float gamma = 1f + te / k_Me;
            return new ComptonEvent
            {
                E0 = e0, E1 = e1, Te = te,
                thetaDeg = thetaRad * Mathf.Rad2Deg,
                d0 = d0, d1 = d1, de = pe.normalized,
                electronAngleDeg = Vector3.Angle(d0, pe),
                beta = Mathf.Sqrt(Mathf.Max(0f, 1f - 1f / (gamma * gamma))),
            };
        }

        // ------------------------------------------------------------------ event generation

        void NewEvent()
        {
            EnsureBuilt();
            m_T = 0f;
            EventCount++;
            int li = m_LineIndex++ % k_Lines.Length;
            float e0 = k_Lines[li];

            GetSpecimenFrame(out Vector3 centre, out Vector3 ext);
            float az = (float)m_Rng.NextDouble() * Mathf.PI * 2f;
            float el = Mathf.Lerp(-15f, 30f, (float)m_Rng.NextDouble()) * Mathf.Deg2Rad;
            Vector3 d0 = new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az));

            // Start on the specimen surface (ellipsoid approximation), interaction point in the air gap.
            float rs = 1f / Mathf.Sqrt(Sq(d0.x / ext.x) + Sq(d0.y / ext.y) + Sq(d0.z / ext.z));
            Vector3 s = centre + d0 * rs;
            float rp = 0.058f;
            Vector3 p = centre + d0 * rp;
            while (!jar.IsInsideCavity(p) && rp > rs + 0.012f) { rp -= 0.002f; p = centre + d0 * rp; }

            float theta = SampleTheta(e0);
            float phi = (float)m_Rng.NextDouble() * Mathf.PI * 2f;
            var ev = Scatter(e0, d0, theta, phi);
            ev.nuclide = k_LineNuclides[li];
            ev.S = s;
            ev.P = p;
            ev.lengthIn = Vector3.Distance(s, p);
            ev.lengthOut = scatteredLength;

            // Electron: range in air (Katz-Penfold), stops at the first surface of the cavity (glass, lid, stand).
            float range = RadiationPhysics.ArealToMetres(RadiationPhysics.ElectronRangeArealDensity(ev.Te / 1000f), RadiationPhysics.AirDensity);
            float wall = 0f;
            while (wall < range && jar.IsInsideCavity(p + ev.de * (wall + 0.001f))) wall += 0.001f;
            ev.lengthElectron = Mathf.Max(0.006f, Mathf.Min(range, wall));
            m_Event = ev;
            BuildElectronPath();
            Debug.Log($"[RadLab][Compton] E0={ev.E0:0.0} keV θ={ev.thetaDeg:0}° E'={ev.E1:0.0} keV Te={ev.Te:0.0} keV electron angle={ev.electronAngleDeg:0}° β={ev.beta:0.00}");
        }

        static float Sq(float x) => x * x;

        void GetSpecimenFrame(out Vector3 centre, out Vector3 extents)
        {
            centre = new Vector3(0f, jar.StandTop + jar.specimenSize.y * 0.45f, 0f);
            extents = jar.specimenSize * 0.5f;
            if (specimen != null && specimen.sharedMesh != null)
            {
                var b = specimen.sharedMesh.bounds;
                centre = transform.InverseTransformPoint(specimen.transform.TransformPoint(b.center));
                float h = (b.extents.x + b.extents.z) * 0.5f;
                extents = new Vector3(h, b.extents.y, h) * 0.9f;
            }
        }

        void BuildElectronPath()
        {
            m_EPath.Clear();
            m_EPathS.Clear();
            var ev = m_Event;
            Vector3 a1 = Vector3.Cross(ev.de, Mathf.Abs(ev.de.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 a2 = Vector3.Cross(ev.de, a1);
            float amp = Mathf.Clamp(0.0025f / (ev.Te / 1000f + 0.2f), 0.0008f, 0.005f);
            float seed = (float)m_Rng.NextDouble() * 6.28f;
            const int n = 20;
            for (int i = 0; i <= n; i++)
            {
                float s = ev.lengthElectron * i / n;
                float grow = s / Mathf.Max(ev.lengthElectron, 1e-4f);
                Vector3 off = (a1 * Mathf.Sin(s * 230f + seed) + a2 * Mathf.Sin(s * 170f + seed * 2f)) * amp * grow;
                m_EPath.Add(ev.P + ev.de * s + off);
                m_EPathS.Add(s);
            }
        }

        // ------------------------------------------------------------------ visuals

        /// <summary>Updates every visual for time t (s) since the start of the current event.</summary>
        public void Evaluate(float t)
        {
            if (!m_Built) return;
            if (m_Cam == null) m_Cam = Camera.main;
            var ev = m_Event;
            float v = photonSpeed;
            float scale = transform.lossyScale.x;
            float tIn = ev.lengthIn / v;
            float end = EndOfMotion;
            float fade = t <= end ? 1f : Mathf.Clamp01(1f - (t - end) / holdSeconds);
            bool hit = t >= tIn;
            float after = Mathf.Max(0f, t - tIn);

            // Incident photon S -> P.
            float sIn = Mathf.Min(t * v, ev.lengthIn);
            SetLine(m_InLine, m_InMat, ev.S, ev.S + ev.d0 * sIn, 0.0026f * scale, fade, kIncident, WaveK(ev.E0, scale));
            SetHead(m_InHead, ev.S + ev.d0 * sIn, !hit && fade > 0f, 0.0075f, kIncident, 1.6f);

            // Interaction flash.
            float fl = after / 0.6f;
            bool flash = hit && fl < 1f;
            SetHead(m_Flash, ev.P, flash, Mathf.Lerp(0.006f, 0.026f, fl), Color.white, 2.2f * (1f - fl));

            // Scattered photon P -> along d1 (same speed: it is still a photon, with less energy).
            float sOut = hit ? Mathf.Min(after * v, ev.lengthOut) : 0f;
            SetLine(m_OutLine, m_OutMat, ev.P, ev.P + ev.d1 * sOut, 0.0026f * scale, hit ? fade : 0f, kScattered, WaveK(ev.E1, scale));
            SetHead(m_OutHead, ev.P + ev.d1 * sOut, hit && sOut < ev.lengthOut && fade > 0f, 0.0055f, kScattered, 1.3f);

            // Recoil electron (slower: v = beta c), irregular path, stops in the glass.
            float sE = hit ? Mathf.Min(after * v * ev.beta, ev.lengthElectron) : 0f;
            Vector3 eHead = ElectronPoint(sE, m_Tmp);
            SetPolyline(m_ELine, m_EMat, m_Tmp, 0.0021f * scale, hit ? fade : 0f, kElectron);
            SetHead(m_EHead, eHead, hit && fade > 0f && sE < ev.lengthElectron, 0.005f, kElectron, 1.3f);

            // Labels (billboarded text, constant world size).
            Vector3 up = Vector3.up * 0.014f;
            SetLabel(m_LblIn, Localization.T("compton.in", ev.E0, ev.nuclide), (ev.S + ev.P) * 0.5f + up, fade, kIncident);
            SetLabel(m_LblHit, Localization.T("compton.hit"), ev.P + up * 1.6f, hit ? Mathf.Clamp01(1f - (after - 1.6f) / 0.6f) * fade : 0f, Color.white);
            SetLabel(m_LblOut, Localization.T("compton.out", ev.E1, ev.thetaDeg), ev.P + ev.d1 * Mathf.Max(sOut, 0.02f) + up, hit ? fade : 0f, kScattered);
            SetLabel(m_LblE, Localization.T("compton.e", ev.Te), eHead - up, hit ? fade : 0f, kElectron);
        }

        static float WaveK(float energyKeV, float scale) => energyKeV * 1.1f / Mathf.Max(scale, 0.01f); // wavelength ∝ 1/E

        Vector3 ElectronPoint(float s, List<Vector3> pts)
        {
            pts.Clear();
            if (m_EPath.Count == 0) return m_Event.P;
            pts.Add(m_EPath[0]);
            for (int i = 1; i < m_EPath.Count; i++)
            {
                if (m_EPathS[i] <= s) { pts.Add(m_EPath[i]); continue; }
                float k = Mathf.InverseLerp(m_EPathS[i - 1], m_EPathS[i], s);
                pts.Add(Vector3.Lerp(m_EPath[i - 1], m_EPath[i], k));
                break;
            }
            return pts[pts.Count - 1];
        }

        void SetLine(LineRenderer lr, Material mat, Vector3 a, Vector3 b, float width, float alpha, Color c, float waveK)
        {
            bool show = alpha > 0.01f && (b - a).sqrMagnitude > 1e-8f;
            lr.enabled = show;
            if (!show) return;
            lr.positionCount = 2;
            lr.SetPosition(0, transform.TransformPoint(a));
            lr.SetPosition(1, transform.TransformPoint(b));
            lr.widthMultiplier = width;
            mat.SetColor(k_Color, c);
            mat.SetFloat(k_Intensity, 1.3f * alpha);
            mat.SetFloat("_WaveK", waveK);
        }

        void SetPolyline(LineRenderer lr, Material mat, List<Vector3> localPts, float width, float alpha, Color c)
        {
            bool show = alpha > 0.01f && localPts.Count >= 2;
            lr.enabled = show;
            if (!show) return;
            lr.positionCount = localPts.Count;
            for (int i = 0; i < localPts.Count; i++) lr.SetPosition(i, transform.TransformPoint(localPts[i]));
            lr.widthMultiplier = width;
            mat.SetColor(k_Color, c);
            mat.SetFloat(k_Intensity, 1.3f * alpha);
        }

        void SetHead(Renderer r, Vector3 localPos, bool visible, float localSize, Color c, float intensity)
        {
            r.enabled = visible;
            if (!visible) return;
            r.transform.localPosition = localPos;
            r.transform.localScale = Vector3.one * localSize;
            r.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_Color, c);
            m_Block.SetFloat(k_Intensity, intensity);
            r.SetPropertyBlock(m_Block);
        }

        void SetLabel(TextMeshPro label, string text, Vector3 localPos, float alpha, Color c)
        {
            bool show = alpha > 0.02f;
            if (label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
            if (!show) return;
            if (label.text != text) label.text = text;
            c.a = alpha;
            label.color = c;
            Transform t = label.transform;
            t.position = transform.TransformPoint(localPos);
            t.localScale = Vector3.one / Mathf.Max(transform.lossyScale.x, 0.01f);
            if (m_Cam != null)
            {
                Vector3 look = t.position - m_Cam.transform.position;
                if (look.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(look, Vector3.up);
            }
        }

        // ------------------------------------------------------------------ construction

        void EnsureBuilt()
        {
            if (m_Built) return;
            m_Built = true;
            m_Block = new MaterialPropertyBlock();
            m_InLine = MakeLine("IncidentPhoton", out m_InMat);
            m_OutLine = MakeLine("ScatteredPhoton", out m_OutMat);
            m_ELine = MakeLine("RecoilElectron", out m_EMat);
            m_InHead = MakeHead("IncidentHead");
            m_OutHead = MakeHead("ScatteredHead");
            m_EHead = MakeHead("ElectronHead");
            m_Flash = MakeHead("InteractionFlash");
            m_LblIn = MakeLabel("LabelIncident");
            m_LblOut = MakeLabel("LabelScattered");
            m_LblE = MakeLabel("LabelElectron");
            m_LblHit = MakeLabel("LabelInteraction");
            SetVisible(false);
        }

        LineRenderer MakeLine(string n, out Material mat)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.textureMode = LineTextureMode.Tile;
            lr.numCapVertices = 3;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = new Color(1f, 1f, 1f, 0.35f); // tail
            lr.endColor = Color.white;                     // head
            mat = lineMaterial != null ? new Material(lineMaterial) : new Material(Shader.Find("RadLab/ComptonLine"));
            lr.sharedMaterial = mat;
            lr.enabled = false;
            return lr;
        }

        Renderer MakeHead(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = headMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
            return mr;
        }

        TextMeshPro MakeLabel(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMeshPro>();
            if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
            t.rectTransform.sizeDelta = new Vector2(0.16f, 0.024f);
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.03f;
            t.fontSizeMax = 0.17f;
            go.SetActive(false);
            return t;
        }

        void SetVisible(bool on)
        {
            if (!m_Built) return;
            foreach (var lr in new[] { m_InLine, m_OutLine, m_ELine }) lr.enabled = on && lr.enabled;
            foreach (var r in new[] { m_InHead, m_OutHead, m_EHead, m_Flash }) r.enabled = on && r.enabled;
            foreach (var l in new[] { m_LblIn, m_LblOut, m_LblE, m_LblHit }) if (!on) l.gameObject.SetActive(false);
        }

        /// <summary>Editor-time preparation for validation renders (Update does not run in edit mode).</summary>
        public void EditorPreview(float secondsAfterInteraction)
        {
            Active = true;
            EnsureBuilt();
            NewEvent();
            Evaluate(m_Event.lengthIn / photonSpeed + secondsAfterInteraction);
        }

        public void EditorConfigure(JarSpec spec, MeshFilter specimenFilter, RadiationEmitter emitterC, Mesh sphere, Material line, Material head)
        {
            jar = spec; specimen = specimenFilter; emitter = emitterC; sphereMesh = sphere; lineMaterial = line; headMaterial = head;
        }
    }
}
