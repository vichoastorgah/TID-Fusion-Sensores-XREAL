using System.Collections.Generic;
using UnityEngine;

namespace RadiationLab
{
    /// <summary>
    /// Procedural geometry used by the exhibit. Meshes are generated once in the editor
    /// (see RadLabBuilder) and saved as assets, so nothing here runs per frame.
    /// </summary>
    public static class ProceduralMeshes
    {
        /// <summary>Optional per-vertex radial modifier for lathes: (radius, y, angle, indexInStrip, stripLength) -> radius.</summary>
        public delegate float RadialModifier(float r, float y, float angle, int index, int count);

        // ------------------------------------------------------------------ lathe (surface of revolution)

        /// <summary>
        /// Revolves 2D profile strips (x = radius, y = height) around the Y axis.
        /// Each strip gets smooth normals along its length; separate strips meet with hard edges.
        /// Triangle winding is chosen per triangle so faces point along the profile normals.
        /// </summary>
        public static Mesh Lathe(string name, IList<Vector2[]> strips, int segments, RadialModifier modifier = null, bool recalculateNormals = false)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            foreach (var strip in strips)
            {
                int n = strip.Length;
                if (n < 2) continue;

                var n2 = new Vector2[n];
                var arc = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = strip[Mathf.Max(i - 1, 0)];
                    Vector2 b = strip[Mathf.Min(i + 1, n - 1)];
                    Vector2 t = b - a;
                    if (t.sqrMagnitude < 1e-14f) t = Vector2.up;
                    t.Normalize();
                    n2[i] = new Vector2(t.y, -t.x);
                    if (i > 0) arc[i] = arc[i - 1] + Vector2.Distance(strip[i], strip[i - 1]);
                }
                float total = Mathf.Max(arc[n - 1], 1e-6f);

                int baseIndex = verts.Count;
                for (int j = 0; j <= segments; j++)
                {
                    float u = j / (float)segments;
                    float ang = u * Mathf.PI * 2f;
                    float c = Mathf.Cos(ang), s = Mathf.Sin(ang);
                    for (int i = 0; i < n; i++)
                    {
                        float r = strip[i].x;
                        if (modifier != null) r = modifier(r, strip[i].y, ang, i, n);
                        verts.Add(new Vector3(r * c, strip[i].y, r * s));
                        norms.Add(new Vector3(n2[i].x * c, n2[i].y, n2[i].x * s).normalized);
                        uvs.Add(new Vector2(u, arc[i] / total));
                    }
                }
                for (int j = 0; j < segments; j++)
                {
                    for (int i = 0; i < n - 1; i++)
                    {
                        int a = baseIndex + j * n + i;
                        int b = a + 1;
                        int c = a + n;
                        int d = c + 1;
                        AddOrientedTriangle(verts, norms, tris, a, c, b);
                        AddOrientedTriangle(verts, norms, tris, b, c, d);
                    }
                }
            }

            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            if (recalculateNormals) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AddOrientedTriangle(List<Vector3> v, List<Vector3> n, List<int> t, int a, int b, int c)
        {
            Vector3 fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (fn.sqrMagnitude < 1e-22f) return; // degenerate (e.g. at the axis)
            Vector3 avg = n[a] + n[b] + n[c];
            // Unity front faces: cross(b - a, c - a) points towards the viewer.
            if (Vector3.Dot(fn, avg) >= 0f) { t.Add(a); t.Add(b); t.Add(c); }
            else { t.Add(a); t.Add(c); t.Add(b); }
        }

        /// <summary>Appends points of a circular arc (centre, radius, start/end angle in degrees) to a profile.</summary>
        public static void Arc(List<Vector2> pts, Vector2 centre, float radius, float fromDeg, float toDeg, int steps, bool includeFirst = true)
        {
            for (int i = includeFirst ? 0 : 1; i <= steps; i++)
            {
                float a = Mathf.Lerp(fromDeg, toDeg, i / (float)steps) * Mathf.Deg2Rad;
                pts.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
        }

        // ------------------------------------------------------------------ jar

        /// <summary>Glass jar with real wall thickness: outer skin, rolled lip and inner skin.</summary>
        public static Mesh Jar(JarSpec j, int segments = 72)
        {
            float R = j.outerRadius, t = j.wallThickness, Rn = j.neckRadius, Rs = j.ShoulderRadius;
            float H = j.bodyHeight, Hs = j.ShoulderTop, top = j.NeckTop, B = j.baseThickness;

            var bottom = new List<Vector2> { new Vector2(0f, 0f), new Vector2(R - j.baseBevel, 0f) };

            var outer = new List<Vector2>();
            Arc(outer, new Vector2(R - j.baseBevel, j.baseBevel), j.baseBevel, -90f, 0f, 6);
            outer.Add(new Vector2(R, H * 0.5f));
            outer.Add(new Vector2(R, H));
            Arc(outer, new Vector2(Rn, H), Rs, 0f, 90f, 10, includeFirst: false);

            var neck = new List<Vector2> { new Vector2(Rn, Hs), new Vector2(Rn, top) };

            var lip = new List<Vector2>();
            Arc(lip, new Vector2(Rn - t * 0.5f, top), t * 0.5f, 0f, 180f, 6);

            var inner = new List<Vector2> { new Vector2(Rn - t, top), new Vector2(Rn - t, Hs) };
            Arc(inner, new Vector2(Rn, Hs), t, 180f, 270f, 4, includeFirst: false);
            Arc(inner, new Vector2(Rn, H), Rs - t, 90f, 0f, 10, includeFirst: false);
            inner.Add(new Vector2(R - t, H * 0.5f));
            inner.Add(new Vector2(R - t, B + j.innerFillet));
            Arc(inner, new Vector2(R - t - j.innerFillet, B + j.innerFillet), j.innerFillet, 0f, -90f, 5, includeFirst: false);
            inner.Add(new Vector2(0f, B));

            return Lathe("RL_JarGlass", new[] { bottom.ToArray(), outer.ToArray(), neck.ToArray(), lip.ToArray(), inner.ToArray() }, segments);
        }

        /// <summary>Knurled aluminium screw cap.</summary>
        public static Mesh Lid(JarSpec j, int segments = 180)
        {
            float rl = j.lidRadius, y0 = j.LidBottom, y1 = j.LidTop, e = 0.0025f;
            float inner = j.neckRadius + 0.0012f;
            // Strips run counter-clockwise around the solid's cross-section so profile normals point outwards.
            var bottomRim = new List<Vector2> { new Vector2(inner, y0), new Vector2(rl - 0.0015f, y0) };
            var lower = new List<Vector2>();
            Arc(lower, new Vector2(rl - 0.0015f, y0 + 0.0015f), 0.0015f, -90f, 0f, 3);
            var side = new List<Vector2>();
            for (int i = 0; i <= 8; i++) side.Add(new Vector2(rl, Mathf.Lerp(y0 + 0.0015f, y1 - e, i / 8f)));
            var edge = new List<Vector2>();
            Arc(edge, new Vector2(rl - e, y1 - e), e, 0f, 90f, 5);
            // Annular top: the centre is a glass window (see LidWindow) so the specimen is visible from above.
            float rw = LidWindowRadius(j);
            var topFace = new List<Vector2> { new Vector2(rl - e, y1), new Vector2(rw, y1) };
            var windowWall = new List<Vector2> { new Vector2(rw, y1), new Vector2(rw, j.NeckTop) };
            var liner = new List<Vector2> { new Vector2(rw, j.NeckTop), new Vector2(inner, j.NeckTop) };
            var skirtIn = new List<Vector2> { new Vector2(inner, j.NeckTop), new Vector2(inner, y0) };

            int sideCount = side.Count;
            RadialModifier knurl = null;
            int ridges = 90;
            // Ridges only on the cylindrical side strip (identified by its point count).
            knurl = (r, y, ang, index, count) =>
            {
                if (count != sideCount || Mathf.Abs(r - rl) > 1e-5f) return r;
                if (index == 0 || index == count - 1) return r;
                float k = 0.5f + 0.5f * Mathf.Cos(ang * ridges);
                return r + 0.0007f * k;
            };
            // Normals are recalculated so the knurl ridges catch the light.
            return Lathe("RL_Lid", new[] { bottomRim.ToArray(), lower.ToArray(), side.ToArray(), edge.ToArray(), topFace.ToArray(), windowWall.ToArray(), liner.ToArray(), skirtIn.ToArray() },
                segments, knurl, recalculateNormals: true);
        }

        public static float LidWindowRadius(JarSpec j) => j.neckRadius - 0.011f;

        /// <summary>Clear glass window set into the lid (rendered with the glass material).</summary>
        public static Mesh LidWindow(JarSpec j)
        {
            float r = LidWindowRadius(j) + 0.0003f, y0 = j.NeckTop + 0.0005f, y1 = j.LidTop - 0.0006f;
            var bottom = new[] { new Vector2(0f, y0), new Vector2(r, y0) };
            var side = new[] { new Vector2(r, y0), new Vector2(r, y1) };
            var top = new[] { new Vector2(r, y1), new Vector2(0f, y1) };
            return Lathe("RL_LidWindow", new[] { bottom, side, top }, 64);
        }

        /// <summary>Small PTFE sample stand with rounded top edge.</summary>
        public static Mesh Stand(JarSpec j, int segments = 48)
        {
            float r = j.standRadius, y0 = j.StandBottom, y1 = j.StandTop, e = 0.002f;
            var side = new List<Vector2> { new Vector2(r, y0) };
            Arc(side, new Vector2(r - e, y1 - e), e, 0f, 90f, 4);
            var topFace = new List<Vector2> { new Vector2(r - e, y1), new Vector2(0f, y1) };
            return Lathe("RL_SampleStand", new[] { side.ToArray(), topFace.ToArray() }, segments);
        }

        // ------------------------------------------------------------------ primitives

        /// <summary>Flat disc in the XZ plane facing +Y, planar UVs.</summary>
        public static Mesh Disc(string name, float radius, int segments, float y = 0f)
        {
            var verts = new List<Vector3> { new Vector3(0f, y, 0f) };
            var uvs = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            var norms = new List<Vector3> { Vector3.up };
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                verts.Add(new Vector3(x * radius, y, z * radius));
                uvs.Add(new Vector2(0.5f + x * 0.5f, 0.5f + z * 0.5f));
                norms.Add(Vector3.up);
            }
            for (int i = 1; i <= segments; i++) AddOrientedTriangle(verts, norms, tris, 0, i, i + 1);
            var m = new Mesh { name = name };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat ring (annulus) in XZ; uv.x runs 0 (inner edge) to 1 (outer edge).</summary>
        public static Mesh Annulus(string name, float innerRadius, float outerRadius, int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            AppendAnnulus(verts, uvs, norms, tris, innerRadius, outerRadius, segments);
            var m = new Mesh { name = name };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        static void AppendAnnulus(List<Vector3> verts, List<Vector2> uvs, List<Vector3> norms, List<int> tris, float r0, float r1, int segments)
        {
            int b = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float a = u * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(d * r0); uvs.Add(new Vector2(0f, u)); norms.Add(Vector3.up);
                verts.Add(d * r1); uvs.Add(new Vector2(1f, u)); norms.Add(Vector3.up);
            }
            for (int i = 0; i < segments; i++)
            {
                int a0 = b + i * 2, a1 = a0 + 1, c0 = a0 + 2, c1 = a0 + 3;
                AddOrientedTriangle(verts, norms, tris, a0, a1, c0);
                AddOrientedTriangle(verts, norms, tris, a1, c1, c0);
            }
        }

        /// <summary>Placement reticle: outer ring, small centre ring and a forward (+Z) tick. Unit radius.</summary>
        public static Mesh Reticle()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            AppendAnnulus(verts, uvs, norms, tris, 0.86f, 1.0f, 72);
            AppendAnnulus(verts, uvs, norms, tris, 0.07f, 0.13f, 24);
            // Forward tick (shows which way the exhibit's label will face).
            int b = verts.Count;
            verts.Add(new Vector3(-0.09f, 0f, 1.06f)); uvs.Add(new Vector2(0.5f, 0f)); norms.Add(Vector3.up);
            verts.Add(new Vector3(0.09f, 0f, 1.06f)); uvs.Add(new Vector2(0.5f, 0f)); norms.Add(Vector3.up);
            verts.Add(new Vector3(0f, 0f, 1.24f)); uvs.Add(new Vector2(0.5f, 0f)); norms.Add(Vector3.up);
            AddOrientedTriangle(verts, norms, tris, b, b + 1, b + 2);
            var m = new Mesh { name = "RL_Reticle" };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>UV sphere.</summary>
        public static Mesh Sphere(string name, float radius, int longitude = 32, int latitude = 20)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int y = 0; y <= latitude; y++)
            {
                float v = y / (float)latitude;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= longitude; x++)
                {
                    float u = x / (float)longitude;
                    float th = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    verts.Add(n * radius); norms.Add(n); uvs.Add(new Vector2(u, 1f - v));
                }
            }
            int row = longitude + 1;
            for (int y = 0; y < latitude; y++)
                for (int x = 0; x < longitude; x++)
                {
                    int a = y * row + x, b = a + 1, c = a + row, d = c + 1;
                    AddOrientedTriangle(verts, norms, tris, a, c, b);
                    AddOrientedTriangle(verts, norms, tris, b, c, d);
                }
            var m = new Mesh { name = name };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ pedestal parts

        /// <summary>Display-pedestal base plate (dark), radius r, height h, bevelled top edge.</summary>
        public static Mesh PedestalBase(float r, float h)
        {
            float e = 0.006f;
            var bottom = new List<Vector2> { new Vector2(0f, 0f), new Vector2(r, 0f) };
            var side = new List<Vector2> { new Vector2(r, 0.002f) };
            Arc(side, new Vector2(r - e, h - e), e, 0f, 90f, 5);
            var top = new List<Vector2> { new Vector2(r - e, h), new Vector2(0f, h) };
            return Lathe("RL_PedestalBase", new[] { bottom.ToArray(), side.ToArray(), top.ToArray() }, 72);
        }

        /// <summary>Vertical tube from y0 to y1.</summary>
        public static Mesh Column(string name, float r, float y0, float y1)
        {
            var side = new[] { new Vector2(r, y0), new Vector2(r, y1) };
            var cap = new[] { new Vector2(r, y1), new Vector2(0f, y1) };
            return Lathe(name, new[] { side, cap }, 40);
        }

        /// <summary>Unit-radius platform rim (scaled in XZ at runtime to fit the jar). Height h, rim width w (fraction of radius).</summary>
        public static Mesh PlatformRim(float h, float w)
        {
            float ri = 1f - w;
            var outer = new[] { new Vector2(1f, -h), new Vector2(1f, 0f) };
            var top = new[] { new Vector2(1f, 0f), new Vector2(ri, 0f) };
            var inner = new[] { new Vector2(ri, 0f), new Vector2(ri, -h) };
            var bottom = new[] { new Vector2(ri, -h), new Vector2(1f, -h) };
            return Lathe("RL_PlatformRim", new[] { outer, top, inner, bottom }, 72);
        }

        /// <summary>Unit-radius clear disc of thickness h, top at y = 0 (scaled in XZ at runtime).</summary>
        public static Mesh PlatformDisc(float h)
        {
            var bottom = new[] { new Vector2(0f, -h), new Vector2(1f, -h) };
            var side = new[] { new Vector2(1f, -h), new Vector2(1f, 0f) };
            var top = new[] { new Vector2(1f, 0f), new Vector2(0f, 0f) };
            return Lathe("RL_PlatformDisc", new[] { bottom, side, top }, 72);
        }

        // ------------------------------------------------------------------ mineral specimen

        /// <summary>
        /// Uraninite-like specimen: a noise-displaced icosphere with a flattened base,
        /// vertex colours for pitchy UO2, yellow-green secondary crust and orange gummite.
        /// Vertex alpha is used by the Mineral shader as an emission mask for the crust.
        /// </summary>
        public static Mesh Specimen(Vector3 size, int seed, int subdivisions = 4)
        {
            Icosphere(subdivisions, out var dirs, out var tris);
            var rng = new System.Random(seed);
            Vector3 o1 = RandomOffset(rng), o2 = RandomOffset(rng), o3 = RandomOffset(rng), o4 = RandomOffset(rng), o5 = RandomOffset(rng);

            var verts = new Vector3[dirs.Count];
            var cols = new Color[dirs.Count];
            float floorY = -size.y * 0.5f * 0.80f;
            for (int i = 0; i < dirs.Count; i++)
            {
                Vector3 d = dirs[i];
                float lump = Fbm(d * 1.5f + o1, 4);           // large-scale lumpiness
                float ridge = Ridged(d * 3.4f + o2, 3);       // fractures and conchoidal edges
                float fine = Fbm(d * 9.0f + o5, 2);           // fine surface texture
                float rad = 1f + 0.30f * lump + 0.12f * (ridge - 0.5f) + 0.025f * fine;
                Vector3 p = Vector3.Scale(d * rad, size * 0.5f);
                if (p.y < floorY) p.y = floorY + (p.y - floorY) * 0.12f;
                verts[i] = p;

                // Mineral colouring.
                float shade = 0.5f + 0.5f * Fbm(d * 4.0f + o3, 3);
                Color pitch = Color.Lerp(new Color(0.20f, 0.19f, 0.18f), new Color(0.33f, 0.30f, 0.26f), shade);
                float crust = Smooth(0.10f, 0.42f, Fbm(d * 2.6f + o4, 3)) * Mathf.Clamp01(0.55f + 0.7f * d.y);
                float gummite = Smooth(0.42f, 0.62f, Fbm(d * 5.2f + o1 * 1.7f, 2)) * (1f - crust);
                Color c = pitch;
                c = Color.Lerp(c, new Color(0.86f, 0.50f, 0.13f), gummite * 0.85f);
                c = Color.Lerp(c, new Color(0.78f, 0.88f, 0.22f), crust);
                c.a = Mathf.Clamp01(crust + gummite * 0.25f);
                cols[i] = c;
            }

            var mesh = new Mesh { name = "RL_UraniniteSpecimen" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3 RandomOffset(System.Random rng) =>
            new Vector3((float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f, (float)rng.NextDouble() * 50f);

        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        static void Icosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                var next = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Midpoint(a, b, verts, cache), bc = Midpoint(b, c, verts, cache), ca = Midpoint(c, a, verts, cache);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
            // Ensure outward-facing winding for Unity (cross(b-a, c-a) along the outward normal).
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                {
                    int tmp = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = tmp;
                }
            }
        }

        static int Midpoint(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int idx)) return idx;
            verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
            idx = verts.Count - 1;
            cache[key] = idx;
            return idx;
        }

        // ------------------------------------------------------------------ noise

        static float Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7fffffff) / (float)0x7fffffff;
            }
        }

        /// <summary>Smooth 3D value noise in [-1, 1].</summary>
        public static float ValueNoise(Vector3 p)
        {
            int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y), z0 = Mathf.FloorToInt(p.z);
            float fx = p.x - x0, fy = p.y - y0, fz = p.z - z0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float c000 = Hash(x0, y0, z0), c100 = Hash(x0 + 1, y0, z0), c010 = Hash(x0, y0 + 1, z0), c110 = Hash(x0 + 1, y0 + 1, z0);
            float c001 = Hash(x0, y0, z0 + 1), c101 = Hash(x0 + 1, y0, z0 + 1), c011 = Hash(x0, y0 + 1, z0 + 1), c111 = Hash(x0 + 1, y0 + 1, z0 + 1);
            float x00 = Mathf.Lerp(c000, c100, fx), x10 = Mathf.Lerp(c010, c110, fx), x01 = Mathf.Lerp(c001, c101, fx), x11 = Mathf.Lerp(c011, c111, fx);
            float y0v = Mathf.Lerp(x00, x10, fy), y1v = Mathf.Lerp(x01, x11, fy);
            return Mathf.Lerp(y0v, y1v, fz) * 2f - 1f;
        }

        public static float Fbm(Vector3 p, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(p) * amp;
                norm += amp;
                p = p * 2.03f + new Vector3(17.1f, 3.7f, 9.2f);
                amp *= 0.5f;
            }
            return sum / norm;
        }

        public static float Ridged(Vector3 p, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(ValueNoise(p));
                sum += n * n * amp;
                norm += amp;
                p = p * 2.11f + new Vector3(5.3f, 11.9f, 2.1f);
                amp *= 0.5f;
            }
            return sum / norm;
        }
    }
}
