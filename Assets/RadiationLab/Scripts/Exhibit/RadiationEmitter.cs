using System.Collections.Generic;
using UnityEngine;

namespace RadiationLab
{
    public enum RadiationKind { Alpha = 0, Beta = 1, Gamma = 2 }

    /// <summary>
    /// GPU-animated, fully three-dimensional radiation tracks.
    ///
    /// Each particle is a small closed 3D mesh (double cone / prism) whose vertices all
    /// store the particle's origin, direction and timing. The RadLab/RadiationTracks
    /// vertex shader moves them along their trajectory, so the CPU cost per frame is
    /// one float, and each radiation type is a single draw call. Because the tracks are
    /// real geometry in world space (not camera-facing billboards) they keep their
    /// position and orientation when the user walks around the jar.
    ///
    /// Where each track ends is computed once, at build time, from the jar geometry
    /// (JarSpec) and textbook range relations (RadiationPhysics):
    ///  - alpha: Geiger-rule range in air; stopped by any surface (glass, lid, stand);
    ///  - beta: allowed-shape energy spectrum, Katz-Penfold range; absorbed by the glass
    ///    unless its residual range exceeds the glass path, then continues outside;
    ///  - gamma: passes through the glass (attenuation of a few mm of glass is a few %),
    ///    shown out to an illustrative radius where it fades.
    /// Counts, speeds and lifetimes are illustrative (time is slowed down enormously).
    /// </summary>
    [DisallowMultipleComponent]
    public class RadiationEmitter : MonoBehaviour
    {
        [SerializeField] JarSpec jar = new JarSpec();
        [Tooltip("Specimen mesh whose surface emits the particles (must be readable).")]
        [SerializeField] MeshFilter specimen;
        [SerializeField] MeshFilter alphaTracks;
        [SerializeField] MeshFilter betaTracks;
        [SerializeField] MeshFilter gammaTracks;

        [Header("Particle counts (simultaneous tracks in the loop)")]
        [SerializeField] int alphaCount = 220;
        [SerializeField] int betaCount = 160;
        [SerializeField] int gammaCount = 240;
        [SerializeField] int seed = 238;

        [Header("Illustrative speeds (m/s at 1:1 scale)")]
        [SerializeField] float alphaSpeed = 0.10f;
        [SerializeField] float betaSpeed = 0.30f;
        [SerializeField] float gammaSpeed = 0.55f;

        [Header("Illustrative cycle periods (s)")]
        [SerializeField] Vector2 alphaPeriod = new Vector2(1.6f, 3.6f);
        [SerializeField] Vector2 betaPeriod = new Vector2(1.2f, 2.8f);
        [SerializeField] Vector2 gammaPeriod = new Vector2(1.4f, 2.8f);

        [Header("Extents")]
        [Tooltip("Gamma tracks fade out between these distances from the specimen (m, 1:1).")]
        [SerializeField] Vector2 gammaRange = new Vector2(0.30f, 0.45f);
        [Tooltip("Cap on how far a beta that passed through the glass is drawn outside (m, 1:1). Real ranges in air are larger.")]
        [SerializeField] float betaOutsideCap = 0.45f;

        [SerializeField] float timeScale = 1f;

        /// <summary>Summary of the generated tracks (used by tests and the info panel).</summary>
        public struct Stats
        {
            public int alpha, beta, gamma;
            public int alphaStoppedByGlassOrStand;
            public int betaAbsorbedByJar, betaPenetrated, betaStoppedInAir;
            public float alphaMaxEndRadius;     // max distance of an alpha end point from the jar axis
            public bool alphaAllEndInsideJar;
            public int gammaEndOutsideJar;      // gamma tracks whose end point lies outside the jar
            public int[] octantCounts;          // direction coverage of all tracks (8 octants)
        }

        public Stats Statistics { get; private set; }
        public float SimulationTime => m_Time;
        public float TimeScale { get => timeScale; set => timeScale = Mathf.Max(0f, value); }

        static readonly int k_RadTime = Shader.PropertyToID("_RadTime");
        static readonly int k_TypeIntensity = Shader.PropertyToID("_TypeIntensity");

        float m_Time = 4f;  // start mid-cycle so the field is populated immediately
        readonly float[] m_Target = { 1f, 1f, 1f };
        readonly float[] m_Current = { 1f, 1f, 1f };
        float m_MasterTarget = 1f, m_Master = 1f;
        MaterialPropertyBlock m_Block;
        Renderer[] m_Renderers;
        bool m_Built;

        enum Surface { None, Glass, Base, Lid, Stand }

        struct Particle
        {
            public Vector3 origin, dir, axis;
            public float speed, maxDist, period, phase;
            public float wiggleAmp, wiggleFreq, wallDist, wiggleSeed;
            public float widthScale, brightness;
            public Color tint;
        }

        void Awake()
        {
            Build();
        }

        void OnDestroy()
        {
            foreach (var mf in new[] { alphaTracks, betaTracks, gammaTracks })
                if (mf != null && mf.sharedMesh != null && (mf.sharedMesh.hideFlags & HideFlags.DontSave) != 0)
                    Destroy(mf.sharedMesh);
        }

        /// <summary>Extra multiplier for the background field (e.g. 0.6 while the Compton demonstration runs).</summary>
        public float BackgroundFactor { get; set; } = 1f;

        /// <summary>Current rendered intensity of a radiation type (0..1), for diagnostics.</summary>
        public float GetIntensity(RadiationKind kind) => m_Current[(int)kind] * m_Master * BackgroundFactor;
        public Renderer GetRenderer(RadiationKind kind) => m_Renderers != null ? m_Renderers[(int)kind] : null;

        public void SetKindEnabled(RadiationKind kind, bool on) => m_Target[(int)kind] = on ? 1f : 0f;
        public bool IsKindEnabled(RadiationKind kind) => m_Target[(int)kind] > 0.5f;

        /// <summary>Global fade used for preview / degraded tracking (0..1).</summary>
        public void SetMasterIntensity(float value) => m_MasterTarget = Mathf.Clamp01(value);

        void Update()
        {
            m_Time += Time.deltaTime * timeScale;
            if (m_Time > 3600f) m_Time -= 3000f; // keep float precision over long demos
            Shader.SetGlobalFloat(k_RadTime, m_Time);

            float k = 1f - Mathf.Exp(-Time.deltaTime * 6f);
            m_Master = Mathf.Lerp(m_Master, m_MasterTarget, k);
            if (m_Renderers == null) return;
            if (m_Block == null) m_Block = new MaterialPropertyBlock();
            for (int i = 0; i < 3; i++)
            {
                m_Current[i] = Mathf.Lerp(m_Current[i], m_Target[i], k);
                var r = m_Renderers[i];
                if (r == null) continue;
                float v = m_Current[i] * m_Master * BackgroundFactor;
                r.enabled = v > 0.004f;
                r.GetPropertyBlock(m_Block);
                m_Block.SetFloat(k_TypeIntensity, v);
                r.SetPropertyBlock(m_Block);
            }
        }

        // ------------------------------------------------------------------ build

        public void Build()
        {
            if (m_Built) return;
            m_Built = true;
            var rng = new System.Random(seed);
            GetEmissionSurface(out var points, out var normals);

            var stats = new Stats { octantCounts = new int[8], alphaAllEndInsideJar = true };
            var alpha = new List<Particle>(alphaCount);
            var beta = new List<Particle>(betaCount);
            var gamma = new List<Particle>(gammaCount);

            for (int i = 0; i < alphaCount; i++) alpha.Add(MakeAlpha(rng, points, normals, ref stats));
            for (int i = 0; i < betaCount; i++) beta.Add(MakeBeta(rng, points, normals, ref stats));
            for (int i = 0; i < gammaCount; i++) gamma.Add(MakeGamma(rng, points, normals, ref stats));
            stats.alpha = alphaCount; stats.beta = betaCount; stats.gamma = gammaCount;
            Statistics = stats;

            Assign(alphaTracks, BuildMesh("RL_AlphaTracks", alpha, AlphaShape));
            Assign(betaTracks, BuildMesh("RL_BetaTracks", beta, BetaShape));
            Assign(gammaTracks, BuildMesh("RL_GammaTracks", gamma, GammaShape));

            m_Renderers = new Renderer[]
            {
                alphaTracks != null ? alphaTracks.GetComponent<Renderer>() : null,
                betaTracks != null ? betaTracks.GetComponent<Renderer>() : null,
                gammaTracks != null ? gammaTracks.GetComponent<Renderer>() : null,
            };
            Shader.SetGlobalFloat(k_RadTime, m_Time);
        }

        static void Assign(MeshFilter mf, Mesh mesh)
        {
            if (mf != null) mf.sharedMesh = mesh;
        }

        void GetEmissionSurface(out List<Vector3> points, out List<Vector3> normals)
        {
            points = new List<Vector3>();
            normals = new List<Vector3>();
            Mesh m = specimen != null ? specimen.sharedMesh : null;
            if (m != null && m.isReadable)
            {
                var v = m.vertices;
                var n = m.normals;
                Transform st = specimen.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    points.Add(transform.InverseTransformPoint(st.TransformPoint(v[i])));
                    normals.Add(transform.InverseTransformDirection(st.TransformDirection(n[i])).normalized);
                }
                return;
            }
            // Fallback: ellipsoid at the nominal specimen position.
            Vector3 c = new Vector3(0f, jar.StandTop + jar.specimenSize.y * 0.45f, 0f);
            var rng = new System.Random(seed + 1);
            for (int i = 0; i < 1500; i++)
            {
                Vector3 d = RandomUnit(rng);
                points.Add(c + Vector3.Scale(d, jar.specimenSize * 0.5f));
                normals.Add(d);
            }
        }

        // ------------------------------------------------------------------ particle factories

        Particle MakeAlpha(System.Random rng, List<Vector3> pts, List<Vector3> nrm, ref Stats stats)
        {
            var p = NewParticle(rng, pts, nrm, cosineWeighted: true, ref stats);
            var line = RadiationPhysics.AlphaLines[rng.Next(RadiationPhysics.AlphaLines.Length)];
            float range = RadiationPhysics.AlphaRangeInAir(line.EnergyMeV);
            float hit = TraceCavity(p.origin, p.dir, range, out var surface);
            p.maxDist = Mathf.Max(0.0015f, surface == Surface.None ? range : hit);
            if (surface != Surface.None) stats.alphaStoppedByGlassOrStand++;

            Vector3 end = p.origin + p.dir * p.maxDist;
            float endR = new Vector2(end.x, end.z).magnitude;
            stats.alphaMaxEndRadius = Mathf.Max(stats.alphaMaxEndRadius, endR);
            if (endR > jar.outerRadius + 1e-4f || end.y > jar.LidTop || end.y < 0f) stats.alphaAllEndInsideJar = false;

            p.speed = alphaSpeed * Mathf.Lerp(0.85f, 1.2f, Mathf.InverseLerp(4f, 7.7f, line.EnergyMeV));
            p.period = PeriodFor(rng, alphaPeriod, p.maxDist / p.speed, 0.45f);
            p.phase = (float)rng.NextDouble() * p.period;
            p.wallDist = -1f;
            p.widthScale = Mathf.Lerp(0.85f, 1.15f, (float)rng.NextDouble());
            p.brightness = 0.72f;
            p.tint = Tint(rng, new Color(1f, 0.96f, 0.92f));
            return p;
        }

        Particle MakeBeta(System.Random rng, List<Vector3> pts, List<Vector3> nrm, ref Stats stats)
        {
            var p = NewParticle(rng, pts, nrm, cosineWeighted: true, ref stats);
            var branch = RadiationPhysics.SampleBetaBranch(rng);
            float energy = RadiationPhysics.SampleBetaEnergy(branch.EndpointMeV, rng);
            float areal = RadiationPhysics.ElectronRangeArealDensity(energy);
            float airRange = RadiationPhysics.ArealToMetres(areal, RadiationPhysics.AirDensity);

            float hit = TraceCavity(p.origin, p.dir, Mathf.Min(airRange, 0.6f), out var surface);
            p.wallDist = -1f;
            if (surface == Surface.None)
            {
                p.maxDist = Mathf.Max(0.002f, Mathf.Min(airRange, 0.6f));
                stats.betaStoppedInAir++;
            }
            else if (surface == Surface.Glass)
            {
                float used = RadiationPhysics.MetresToAreal(hit, RadiationPhysics.AirDensity);
                float exit = TraceGlassExit(p.origin, p.dir, hit);
                float glassPath = Mathf.Max(0f, exit - hit);
                float needed = RadiationPhysics.MetresToAreal(glassPath, RadiationPhysics.GlassDensity);
                float residual = areal - used - needed;
                p.wallDist = hit;
                if (residual > 0f && exit > hit)
                {
                    float outside = Mathf.Min(RadiationPhysics.ArealToMetres(residual, RadiationPhysics.AirDensity), betaOutsideCap);
                    p.maxDist = exit + Mathf.Max(0.02f, outside);
                    stats.betaPenetrated++;
                }
                else
                {
                    p.maxDist = Mathf.Max(0.002f, hit);
                    stats.betaAbsorbedByJar++;
                }
            }
            else
            {
                p.maxDist = Mathf.Max(0.002f, hit);
                p.wallDist = hit;
                stats.betaAbsorbedByJar++;
            }

            float eNorm = Mathf.InverseLerp(0f, 3.3f, energy);
            p.speed = betaSpeed * Mathf.Lerp(0.7f, 1.35f, eNorm);
            // Low-energy electrons scatter more: larger, tighter wiggles.
            p.wiggleAmp = Mathf.Clamp(0.0022f / (energy + 0.25f), 0.0007f, 0.006f);
            p.wiggleFreq = Mathf.Lerp(150f, 290f, (float)rng.NextDouble());
            p.wiggleSeed = (float)rng.NextDouble() * 6.283f;
            p.period = PeriodFor(rng, betaPeriod, p.maxDist / p.speed, 0.3f);
            p.phase = (float)rng.NextDouble() * p.period;
            p.widthScale = Mathf.Lerp(0.8f, 1.2f, (float)rng.NextDouble());
            p.brightness = Mathf.Lerp(0.5f, 0.78f, eNorm);
            p.tint = Tint(rng, Color.white);
            return p;
        }

        Particle MakeGamma(System.Random rng, List<Vector3> pts, List<Vector3> nrm, ref Stats stats)
        {
            var p = NewParticle(rng, pts, nrm, cosineWeighted: false, ref stats);
            p.maxDist = Mathf.Lerp(gammaRange.x, gammaRange.y, (float)rng.NextDouble());
            Vector3 end = p.origin + p.dir * p.maxDist;
            bool insideJar = new Vector2(end.x, end.z).magnitude < jar.lidRadius + 0.001f && end.y >= 0f && end.y <= jar.LidTop;
            if (!insideJar) stats.gammaEndOutsideJar++;
            p.speed = gammaSpeed * Mathf.Lerp(0.9f, 1.1f, (float)rng.NextDouble());
            p.period = PeriodFor(rng, gammaPeriod, p.maxDist / p.speed, 0.2f);
            p.phase = (float)rng.NextDouble() * p.period;
            p.wallDist = -1f;
            p.widthScale = Mathf.Lerp(0.8f, 1.2f, (float)rng.NextDouble());
            p.brightness = 0.52f;
            p.tint = Tint(rng, Color.white);
            return p;
        }

        Particle NewParticle(System.Random rng, List<Vector3> pts, List<Vector3> nrm, bool cosineWeighted, ref Stats stats)
        {
            int vi = rng.Next(pts.Count);
            Vector3 n = nrm[vi];
            var p = new Particle
            {
                origin = pts[vi] + n * 0.0004f,
                dir = cosineWeighted ? CosineHemisphere(n, rng) : UniformHemisphere(n, rng),
            };
            Vector3 refAxis = Mathf.Abs(p.dir.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 axis = Vector3.Cross(p.dir, refAxis).normalized;
            p.axis = Quaternion.AngleAxis((float)rng.NextDouble() * 360f, p.dir) * axis;
            int oct = (p.dir.x >= 0 ? 1 : 0) | (p.dir.y >= 0 ? 2 : 0) | (p.dir.z >= 0 ? 4 : 0);
            stats.octantCounts[oct]++;
            return p;
        }

        static float PeriodFor(System.Random rng, Vector2 range, float travel, float after)
        {
            float p = Mathf.Lerp(range.x, range.y, (float)rng.NextDouble());
            return Mathf.Max(p, travel + after + 0.2f);
        }

        static Color Tint(System.Random rng, Color baseTint)
        {
            float v = Mathf.Lerp(0.88f, 1.1f, (float)rng.NextDouble());
            return new Color(baseTint.r * v, baseTint.g * v, baseTint.b * v, 1f);
        }

        // ------------------------------------------------------------------ geometry queries

        /// <summary>Distance along the ray until it leaves the air cavity (or maxDist). Reports the surface hit.</summary>
        float TraceCavity(Vector3 o, Vector3 d, float maxDist, out Surface surface)
        {
            const float step = 0.0005f;
            surface = Surface.None;
            if (!jar.IsInsideCavity(o))
            {
                surface = Classify(o);
                return 0.0015f;
            }
            float prev = 0f;
            for (float s = step; s <= maxDist; s += step)
            {
                if (!jar.IsInsideCavity(o + d * s))
                {
                    float lo = prev, hi = s;
                    for (int i = 0; i < 6; i++)
                    {
                        float mid = 0.5f * (lo + hi);
                        if (jar.IsInsideCavity(o + d * mid)) lo = mid; else hi = mid;
                    }
                    surface = Classify(o + d * hi);
                    return hi;
                }
                prev = s;
            }
            return maxDist;
        }

        /// <summary>Distance along the ray at which it leaves the outer glass surface, starting at the inner wall hit.</summary>
        float TraceGlassExit(Vector3 o, Vector3 d, float from)
        {
            const float step = 0.0002f;
            for (float s = from; s < from + 0.05f; s += step)
            {
                Vector3 p = o + d * s;
                if (p.y >= jar.LidBottom) return -1f; // ran into the lid: absorbed
                if (!jar.IsInsideOuterEnvelope(p)) return s;
            }
            return -1f;
        }

        Surface Classify(Vector3 p)
        {
            float r = new Vector2(p.x, p.z).magnitude;
            if (r < jar.standRadius + 0.0015f && p.y < jar.StandTop + 0.0015f) return Surface.Stand;
            if (p.y <= jar.baseThickness + jar.innerFillet * 0.5f) return Surface.Base;
            if (p.y >= jar.InteriorTop - 0.0008f) return Surface.Lid;
            return Surface.Glass;
        }

        static Vector3 RandomUnit(System.Random rng)
        {
            float z = (float)rng.NextDouble() * 2f - 1f;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
        }

        static Vector3 CosineHemisphere(Vector3 n, System.Random rng)
        {
            float u1 = (float)rng.NextDouble(), u2 = (float)rng.NextDouble();
            float r = Mathf.Sqrt(u1), th = 2f * Mathf.PI * u2;
            Vector3 local = new Vector3(r * Mathf.Cos(th), Mathf.Sqrt(Mathf.Max(0f, 1f - u1)), r * Mathf.Sin(th));
            return FromTangentSpace(n, local);
        }

        static Vector3 UniformHemisphere(Vector3 n, System.Random rng)
        {
            Vector3 d = RandomUnit(rng);
            return Vector3.Dot(d, n) < 0f ? -d : d;
        }

        static Vector3 FromTangentSpace(Vector3 n, Vector3 local)
        {
            Vector3 t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(n, t);
            return (t * local.x + n * local.y + b * local.z).normalized;
        }

        // ------------------------------------------------------------------ mesh assembly

        /// <summary>Cross-section stations along a track: (along 0..1, ring radius factor, ring vertex count).</summary>
        struct Station { public float along, radius; public int ring; public Station(float a, float r, int n) { along = a; radius = r; ring = n; } }

        static readonly Station[] AlphaShape = { new Station(0f, 0f, 1), new Station(0.72f, 1f, 6), new Station(1f, 0f, 1) };
        static readonly Station[] BetaShape = { new Station(0f, 0f, 1), new Station(0.35f, 0.55f, 4), new Station(0.8f, 1f, 4), new Station(1f, 0f, 1) };
        static readonly Station[] GammaShape = { new Station(0f, 0f, 1), new Station(0.15f, 1f, 4), new Station(0.85f, 1f, 4), new Station(1f, 0f, 1) };

        Mesh BuildMesh(string name, List<Particle> particles, Station[] shape)
        {
            int vertsPer = 0;
            foreach (var s in shape) vertsPer += s.ring;
            int count = particles.Count;
            var pos = new List<Vector3>(count * vertsPer);
            var nrm = new List<Vector3>(count * vertsPer);
            var tan = new List<Vector4>(count * vertsPer);
            var uv0 = new List<Vector4>(count * vertsPer);
            var uv1 = new List<Vector4>(count * vertsPer);
            var uv2 = new List<Vector4>(count * vertsPer);
            var col = new List<Color>(count * vertsPer);
            var tris = new List<int>();

            foreach (var p in particles)
            {
                int start = pos.Count;
                var stationStart = new int[shape.Length];
                for (int si = 0; si < shape.Length; si++)
                {
                    stationStart[si] = pos.Count;
                    var st = shape[si];
                    for (int k = 0; k < st.ring; k++)
                    {
                        float a = st.ring == 1 ? 0f : k / (float)st.ring * Mathf.PI * 2f;
                        pos.Add(p.origin);
                        nrm.Add(p.dir);
                        tan.Add(new Vector4(p.axis.x, p.axis.y, p.axis.z, st.radius));
                        uv0.Add(new Vector4(st.along, Mathf.Cos(a), Mathf.Sin(a), p.widthScale));
                        uv1.Add(new Vector4(p.speed, p.maxDist, p.period, p.phase));
                        uv2.Add(new Vector4(p.wiggleAmp, p.wiggleFreq, p.wallDist, p.wiggleSeed));
                        col.Add(new Color(p.tint.r, p.tint.g, p.tint.b, p.brightness));
                    }
                }
                // Connect consecutive stations (rendered with Cull Off, so winding is irrelevant).
                for (int si = 0; si < shape.Length - 1; si++)
                {
                    int a0 = stationStart[si], b0 = stationStart[si + 1];
                    int na = shape[si].ring, nb = shape[si + 1].ring;
                    if (na == 1 && nb > 1)
                    {
                        for (int k = 0; k < nb; k++) { tris.Add(a0); tris.Add(b0 + k); tris.Add(b0 + (k + 1) % nb); }
                    }
                    else if (na > 1 && nb == 1)
                    {
                        for (int k = 0; k < na; k++) { tris.Add(a0 + k); tris.Add(b0); tris.Add(a0 + (k + 1) % na); }
                    }
                    else if (na == nb)
                    {
                        for (int k = 0; k < na; k++)
                        {
                            int k1 = (k + 1) % na;
                            tris.Add(a0 + k); tris.Add(b0 + k); tris.Add(b0 + k1);
                            tris.Add(a0 + k); tris.Add(b0 + k1); tris.Add(a0 + k1);
                        }
                    }
                }
            }

            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (pos.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetTangents(tan);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.SetColors(col);
            mesh.SetTriangles(tris, 0);
            // Vertices all sit at the origins; the shader moves them. Bounds must cover the full field.
            float reach = Mathf.Max(gammaRange.y, betaOutsideCap + jar.outerRadius) + 0.1f;
            mesh.bounds = new Bounds(new Vector3(0f, jar.TotalHeight * 0.5f, 0f), Vector3.one * reach * 2f);
            mesh.UploadMeshData(false);
            return mesh;
        }

        // ------------------------------------------------------------------ editor helpers

        public void Configure(JarSpec spec, MeshFilter specimenFilter, MeshFilter alpha, MeshFilter beta, MeshFilter gamma)
        {
            jar = spec;
            specimen = specimenFilter;
            alphaTracks = alpha;
            betaTracks = beta;
            gammaTracks = gamma;
        }
    }
}
