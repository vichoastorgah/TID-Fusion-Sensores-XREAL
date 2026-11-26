using System;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
#if RADLAB_ARFOUNDATION
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#endif

namespace RadiationLab.EditorTools
{
    /// <summary>
    /// Generates every Radiation Lab asset (meshes, textures, materials, prefabs, scene),
    /// configures the Android/XREAL build and builds the APK. Re-runnable at any time.
    /// Menu: Radiation Lab/...   Batch: -executeMethod RadiationLab.EditorTools.RadLabBuilder.BatchBuildAll
    /// </summary>
    public static class RadLabBuilder
    {
        const string Root = "Assets/RadiationLab";
        const string Gen = Root + "/Generated";
        public const string ScenePath = Root + "/Scenes/RadiationLab.unity";
        const string ExhibitPrefabPath = Root + "/Prefabs/RadiationExhibit.prefab";
        const string PlanePrefabPath = Root + "/Prefabs/RadLabARPlane.prefab";
        const string XrealRigPath = "Packages/com.xreal.xr/Runtime/Prefabs/XR Interaction Setup.prefab";
        const string LegacyScenePath = "Assets/Samples/XREAL XR Plugin/3.1.0/Interaction Basics/HelloMR/HelloMR.unity";
        // v2.1 = Compton demonstration + Beam Pro physical-button click. v2.0 stable kept in Builds/Stable/.
        public const string ApkPath = "Builds/TID-2.1-RadiationLab-Compton.apk";
        // Jar centre ends up ~0.3 m below eye level (eye height assumed 1.55 m above the floor).
        const float PedestalHeight = 1.05f;

        class Meshes { public Mesh jar, lid, lidWindow, stand, specimen, label, glow, pedBase, column, rim, disc, ring, reticle; }
        class Mats { public Material glass, acrylic, lid, label, ptfe, mineral, glow, alpha, beta, gamma, pedBase, metal, accent, reticle, grid, comptonLine, comptonHead; }

        // ------------------------------------------------------------------ entry points

        [MenuItem("Radiation Lab/1. Build Scene and Assets")]
        public static void BuildAll()
        {
            EnsureFolders();
            var jar = new JarSpec();
            var tex = BuildLabelTexture();
            var cube = BuildReflectionCubemap();
            var meshes = BuildMeshes(jar);
            var mats = BuildMaterials(tex);
            var plane = BuildPlanePrefab(mats);
            var exhibit = BuildExhibitPrefab(jar, meshes, mats);
            BuildScene(meshes, mats, plane, exhibit, cube);
            ConfigureProject();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RadLab] Build of scene and assets finished.");
        }

        [MenuItem("Radiation Lab/2. Render Validation Views")]
        public static void RenderValidation() => RadLabValidation.Run();

        [MenuItem("Radiation Lab/3. Build Android APK")]
        public static bool BuildApk()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            EditorUserBuildSettings.buildAppBundle = false;
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[RadLab] APK build result: {report.summary.result}, size {report.summary.totalSize} bytes, errors {report.summary.totalErrors}");
            return report.summary.result == BuildResult.Succeeded;
        }

        public static void BatchBuildAll() => RunBatch(() => { BuildAll(); return true; });
        public static void BatchValidate() => RunBatch(() => RadLabValidation.Run());
        public static void BatchBuildApk() => RunBatch(BuildApk);
        public static void BatchBuildAndValidate() => RunBatch(() => { BuildAll(); return RadLabValidation.Run(); });
        public static void BatchEverything() => RunBatch(() => { BuildAll(); bool ok = RadLabValidation.Run(); return BuildApk() && ok; });

        static void RunBatch(Func<bool> action)
        {
            int code = 1;
            try { code = action() ? 0 : 2; }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        // ------------------------------------------------------------------ assets

        static void EnsureFolders()
        {
            foreach (var f in new[] { Root + "/Materials", Root + "/Prefabs", Root + "/Scenes", Gen, Gen + "/Meshes", Gen + "/Textures" })
            {
                if (AssetDatabase.IsValidFolder(f)) continue;
                string parent = Path.GetDirectoryName(f).Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, Path.GetFileName(f));
            }
        }

        static Mesh SaveMesh(Mesh m, string file)
        {
            string path = $"{Gen}/Meshes/{file}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Meshes BuildMeshes(JarSpec j)
        {
            return new Meshes
            {
                jar = SaveMesh(ProceduralMeshes.Jar(j), "RL_JarGlass"),
                lid = SaveMesh(ProceduralMeshes.Lid(j), "RL_Lid"),
                stand = SaveMesh(ProceduralMeshes.Stand(j), "RL_SampleStand"),
                specimen = SaveMesh(ProceduralMeshes.Specimen(j.specimenSize, 238), "RL_UraniniteSpecimen"),
                label = SaveMesh(ProceduralMeshes.Disc("RL_LidLabel", 0.0125f, 40), "RL_LidLabel"),
                lidWindow = SaveMesh(ProceduralMeshes.LidWindow(j), "RL_LidWindow"),
                glow = SaveMesh(ProceduralMeshes.Sphere("RL_GlowSphere", 1f, 32, 20), "RL_GlowSphere"),
                pedBase = SaveMesh(ProceduralMeshes.PedestalBase(0.20f, 0.022f), "RL_PedestalBase"),
                column = SaveMesh(ProceduralMeshes.Column("RL_PedestalColumn", 0.022f, 0.022f, PedestalHeight - 0.012f), "RL_PedestalColumn"),
                rim = SaveMesh(ProceduralMeshes.PlatformRim(0.012f, 0.06f), "RL_PlatformRim"),
                disc = SaveMesh(ProceduralMeshes.PlatformDisc(0.010f), "RL_PlatformDisc"),
                ring = SaveMesh(ProceduralMeshes.Annulus("RL_ContactRing", 0.93f, 1f, 96), "RL_ContactRing"),
                reticle = SaveMesh(ProceduralMeshes.Reticle(), "RL_Reticle"),
            };
        }

        /// <summary>ISO 361 trefoil on a yellow sticker (procedural PNG).</summary>
        static Texture2D BuildLabelTexture()
        {
            const int N = 512;
            string path = $"{Gen}/Textures/T_RadiationLabel.png";
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var yellow = new Color(1f, 0.84f, 0.10f, 1f);
            var ink = new Color(0.16f, 0.03f, 0.13f, 1f);
            const float R0 = 0.115f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    Color acc = Color.clear;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / 3f) / N) * 2f - 1f;
                            float v = ((y + (sy + 0.5f) / 3f) / N) * 2f - 1f;
                            float r = Mathf.Sqrt(u * u + v * v);
                            float ang = Mathf.Atan2(v, u) * Mathf.Rad2Deg;
                            Color c;
                            if (r > 0.98f) c = Color.clear;
                            else if (r > 0.92f) c = ink;
                            else
                            {
                                bool blade = false;
                                if (r >= 1.5f * R0 && r <= 5f * R0)
                                    foreach (float centre in new[] { 30f, 150f, 270f })
                                        if (Mathf.Abs(Mathf.DeltaAngle(ang, centre)) <= 30f) blade = true;
                                c = (r <= R0 || blade) ? ink : yellow;
                            }
                            acc += c;
                        }
                    tex.SetPixel(x, y, acc / 9f);
                }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Small studio-like reflection cubemap so metals and the mineral have reflections without baking.</summary>
        static Cubemap BuildReflectionCubemap()
        {
            string path = $"{Gen}/Textures/RL_StudioReflection.cubemap";
            const int S = 64;
            var cube = new Cubemap(S, TextureFormat.RGBA32, true);
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                        Vector3 d;
                        switch (face)
                        {
                            case CubemapFace.PositiveX: d = new Vector3(1, -v, -u); break;
                            case CubemapFace.NegativeX: d = new Vector3(-1, -v, u); break;
                            case CubemapFace.PositiveY: d = new Vector3(u, 1, v); break;
                            case CubemapFace.NegativeY: d = new Vector3(u, -1, -v); break;
                            case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1); break;
                            default: d = new Vector3(-u, -v, -1); break;
                        }
                        cube.SetPixel(face, x, y, StudioEnv(d.normalized));
                    }
            }
            cube.Apply(true);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(cube, path);
            return cube;
        }

        static Color StudioEnv(Vector3 r)
        {
            float up = r.y;
            Color col = Color.Lerp(new Color(0.06f, 0.065f, 0.07f), new Color(0.42f, 0.45f, 0.48f), Mathf.Clamp01(up * 0.6f + 0.45f));
            Vector2 h = new Vector2(r.x, r.z).normalized;
            float band = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.3f, 0.05f, up)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.85f, up)));
            float s1 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 0.99f, Vector2.Dot(h, new Vector2(0.8f, 0.6f))));
            float s2 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.93f, 0.995f, Vector2.Dot(h, new Vector2(-0.62f, 0.78f))));
            col += Color.white * (s1 * 1.2f + s2 * 0.7f) * band;
            col += Color.white * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 0.96f, up)) * 0.8f;
            col.a = 1f;
            return col;
        }

        static Material Mat(string name, string shaderName, Action<Material> setup)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new Exception("[RadLab] Shader not found: " + shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Standard(string name, Color c, float metallic, float smooth, Color? emission = null)
        {
            return Mat(name, "Standard", m =>
            {
                m.SetColor("_Color", c);
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Glossiness", smooth);
                if (emission.HasValue)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                m.enableInstancing = true;
            });
        }

        static Mats BuildMaterials(Texture2D label)
        {
            var mats = new Mats();
            mats.glass = Mat("M_Glass", "RadLab/Glass", m =>
            {
                m.SetFloat("_EdgeIntensity", 0.11f);
                m.SetFloat("_BaseAlpha", 0.025f);
                m.SetFloat("_BackFaceFactor", 0.45f);
            });
            mats.acrylic = Mat("M_Acrylic", "RadLab/Glass", m =>
            {
                m.SetColor("_Tint", new Color(0.92f, 0.96f, 1f));
                m.SetColor("_EdgeTint", new Color(0.55f, 0.75f, 0.85f));
                m.SetFloat("_ReflectionIntensity", 0.8f);
                m.SetFloat("_EdgeIntensity", 0.3f);
            });
            mats.lid = Standard("M_LidAluminium", new Color(0.80f, 0.82f, 0.84f), 0.85f, 0.62f);
            mats.label = Mat("M_LidLabel", "Unlit/Transparent", m => m.SetTexture("_MainTex", label));
            mats.ptfe = Standard("M_PTFE", new Color(0.86f, 0.87f, 0.86f), 0f, 0.35f, new Color(0.06f, 0.06f, 0.06f));
            mats.mineral = Mat("M_Uraninite", "RadLab/Mineral", m => { });
            mats.glow = Mat("M_SourceGlow", "RadLab/SourceGlow", m => { });
            mats.alpha = Mat("M_AlphaTracks", "RadLab/RadiationTracks", m =>
            {
                m.SetColor("_Color", new Color(1f, 0.50f, 0.24f));
                m.SetFloat("_Mode", 0f); m.SetFloat("_Width", 0.0015f); m.SetFloat("_TrailLength", 0f);
                m.SetFloat("_FadeIn", 0.04f); m.SetFloat("_AfterFade", 0.45f); m.SetFloat("_DistFade", 0f);
                m.SetFloat("_FlashGain", 2.5f); m.SetFloat("_WaveFreq", 0f);
            });
            mats.beta = Mat("M_BetaTracks", "RadLab/RadiationTracks", m =>
            {
                m.SetColor("_Color", new Color(0.30f, 0.78f, 1f));
                m.SetFloat("_Mode", 1f); m.SetFloat("_Width", 0.0009f); m.SetFloat("_TrailLength", 0.035f);
                m.SetFloat("_FadeIn", 0.03f); m.SetFloat("_AfterFade", 0.25f); m.SetFloat("_DistFade", 0.6f);
                m.SetFloat("_FlashGain", 3f); m.SetFloat("_WaveFreq", 0f);
            });
            mats.gamma = Mat("M_GammaTracks", "RadLab/RadiationTracks", m =>
            {
                m.SetColor("_Color", new Color(0.70f, 0.58f, 1f));
                m.SetFloat("_Mode", 2f); m.SetFloat("_Width", 0.0008f); m.SetFloat("_TrailLength", 0.07f);
                m.SetFloat("_FadeIn", 0.05f); m.SetFloat("_AfterFade", 0.1f); m.SetFloat("_DistFade", 1f);
                m.SetFloat("_FlashGain", 0f); m.SetFloat("_WaveFreq", 380f);
            });
            mats.pedBase = Standard("M_PedestalBase", new Color(0.20f, 0.21f, 0.23f), 0.5f, 0.55f);
            mats.metal = Standard("M_BrushedAluminium", new Color(0.78f, 0.80f, 0.83f), 0.9f, 0.55f);
            mats.accent = Mat("M_ContactRing", "RadLab/AccentGlow", m => { m.SetColor("_Color", new Color(0.25f, 0.92f, 0.85f)); m.SetFloat("_Intensity", 0.35f); m.SetFloat("_Softness", 0.45f); });
            mats.reticle = Mat("M_Reticle", "RadLab/AccentGlow", m => { m.SetColor("_Color", Color.white); m.SetFloat("_Intensity", 1f); m.SetFloat("_Softness", 0.3f); });
            mats.grid = Mat("M_PlaneGrid", "RadLab/PlaneGrid", m => { });
            mats.comptonLine = Mat("M_ComptonLine", "RadLab/ComptonLine", m => { });
            mats.comptonHead = Mat("M_ComptonHead", "RadLab/SourceGlow", m =>
            {
                m.SetColor("_Color", Color.white); m.SetFloat("_Intensity", 1.3f); m.SetFloat("_Power", 1.6f); m.SetFloat("_Pulse", 0f);
            });
            return mats;
        }

        // ------------------------------------------------------------------ prefabs

        static GameObject Child(string name, Transform parent, Vector3 localPos = default)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go;
        }

        static MeshRenderer MeshObj(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos = default, bool lit = false)
        {
            var go = Child(name, parent, localPos);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = lit ? LightProbeUsage.BlendProbes : LightProbeUsage.Off;
            mr.reflectionProbeUsage = lit ? ReflectionProbeUsage.BlendProbes : ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return mr;
        }

        static GameObject BuildPlanePrefab(Mats mats)
        {
#if RADLAB_ARFOUNDATION
            var go = new GameObject("RadLab AR Plane");
            go.AddComponent<ARPlane>();
            go.AddComponent<ARPlaneMeshVisualizer>();
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats.grid;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PlanePrefabPath);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
#else
            return null;
#endif
        }

        static GameObject BuildExhibitPrefab(JarSpec j, Meshes me, Mats ma)
        {
            var root = new GameObject("RadiationExhibit");
            var exhibit = root.AddComponent<SpecimenExhibit>();

            // Display pedestal (floor placement).
            var ped = Child("Pedestal", root.transform);
            MeshObj("Base", ped.transform, me.pedBase, ma.pedBase, lit: true);
            MeshObj("Column", ped.transform, me.column, ma.metal, lit: true);
            var top = Child("PlatformTop", ped.transform, new Vector3(0f, PedestalHeight, 0f));
            MeshObj("Rim", top.transform, me.rim, ma.metal, lit: true);
            var acrylic = MeshObj("AcrylicPlate", top.transform, me.disc, ma.acrylic);

            // Jar assembly.
            var jarRoot = Child("Jar", root.transform);
            var glass = MeshObj("Glass", jarRoot.transform, me.jar, ma.glass);
            MeshObj("ScrewLid", jarRoot.transform, me.lid, ma.lid, lit: true);
            var lidWindow = MeshObj("LidWindow", jarRoot.transform, me.lidWindow, ma.glass);
            // Small ISO 361 sticker on the front edge of the window, keeping the centre clear for top views.
            MeshObj("LidLabel", jarRoot.transform, me.label, ma.label, new Vector3(0f, j.LidTop - 0.0002f, ProceduralMeshes.LidWindowRadius(j) - 0.0145f));
            MeshObj("SampleStand", jarRoot.transform, me.stand, ma.ptfe, lit: true);

            var b = me.specimen.bounds;
            var specimen = MeshObj("UraniniteSpecimen", jarRoot.transform, me.specimen, ma.mineral, lit: true);
            specimen.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
            specimen.transform.localPosition = new Vector3(0.002f, j.StandTop - b.min.y - 0.0015f, 0f);
            Vector3 specCentre = specimen.transform.localPosition + specimen.transform.localRotation * b.center;

            var glow = MeshObj("SourceGlow", jarRoot.transform, me.glow, ma.glow, specCentre);
            glow.transform.localScale = Vector3.one * (Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.55f);

            var rad = Child("Radiation", jarRoot.transform);
            var emitter = rad.AddComponent<RadiationEmitter>();
            var a = MeshObj("AlphaTracks", rad.transform, null, ma.alpha);
            var be = MeshObj("BetaTracks", rad.transform, null, ma.beta);
            var g = MeshObj("GammaTracks", rad.transform, null, ma.gamma);
            emitter.Configure(j, specimen.GetComponent<MeshFilter>(), a.GetComponent<MeshFilter>(), be.GetComponent<MeshFilter>(), g.GetComponent<MeshFilter>());

            // Compton scattering demonstration (off by default; toggled from the panel).
            var comptonGo = Child("ComptonDemo", jarRoot.transform);
            var compton = comptonGo.AddComponent<ComptonDemo>();
            compton.EditorConfigure(j, specimen.GetComponent<MeshFilter>(), emitter, me.glow, ma.comptonLine, ma.comptonHead);

            // Surface contact ring (grounding cue on the real floor / table).
            var ring = MeshObj("ContactRing", root.transform, me.ring, ma.accent);

            // Exhibit placard.
            var placardGo = Child("Placard", root.transform);
            var tmp = placardGo.AddComponent<TextMeshPro>();
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.rectTransform.sizeDelta = new Vector2(0.26f, 0.075f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.05f;
            tmp.fontSizeMax = 0.4f;
            tmp.color = new Color(0.86f, 0.95f, 0.95f);
            tmp.text = "URANINITA  UO<sub>2</sub>";

            exhibit.EditorConfigure(j, jarRoot.transform, ped, top.transform, PedestalHeight, ring.transform, ring,
                new Renderer[] { glass, lidWindow, acrylic, glow, specimen }, emitter, placardGo.transform, tmp);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, ExhibitPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ scene

        static void BuildScene(Meshes me, Mats ma, GameObject planePrefab, GameObject exhibitPrefab, Cubemap reflection)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // XREAL's official controller rig (XR Origin, camera, controllers, EventSystem with XR UI module,
            // session manager for recenter/menu, notification listener). Locomotion is disabled by XREAL;
            // we disable any provider defensively because moving the rig would break world locking.
            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(XrealRigPath);
            if (rigAsset == null) throw new Exception("[RadLab] XREAL rig prefab not found at " + XrealRigPath);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset, scene);
            foreach (var lp in rig.GetComponentsInChildren<LocomotionProvider>(true)) lp.enabled = false;
            foreach (var ls in rig.GetComponentsInChildren<LocomotionSystem>(true)) ls.gameObject.SetActive(false);
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("Teleport")) t.gameObject.SetActive(false);

            var origin = rig.GetComponentInChildren<XROrigin>(true);
            if (origin == null) throw new Exception("[RadLab] XROrigin missing in XREAL rig.");
            var cam = origin.Camera != null ? origin.Camera : rig.GetComponentInChildren<Camera>(true);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 50f;
            cam.allowMSAA = true;

#if RADLAB_ARFOUNDATION
            // XREAL plane detection + spatial anchors are exposed through AR Foundation subsystems.
            var planeManager = origin.gameObject.AddComponent<ARPlaneManager>();
            planeManager.planePrefab = planePrefab;
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            origin.gameObject.AddComponent<ARAnchorManager>();
            var sessionGo = new GameObject("AR Session");
            var session = sessionGo.AddComponent<ARSession>();
            session.attemptUpdate = true;
            session.requestedTrackingMode = TrackingMode.PositionAndRotation;
            sessionGo.AddComponent<ARInputManager>();
#endif

            // Lighting tuned for an additive see-through display (no shadows, bright ambient).
            var light = new GameObject("Key Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.05f;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            ApplyRenderSettings(reflection);

            // Application.
            var appGo = new GameObject("Radiation Lab");
            var tracking = appGo.AddComponent<TrackingStatusMonitor>();
            var placement = appGo.AddComponent<SurfacePlacementController>();
            var anchors = appGo.AddComponent<WorldAnchorController>();
            var app = appGo.AddComponent<RadLabApp>();
            var ui = appGo.AddComponent<LabUI>();

            var reticle = MeshObj("Placement Reticle", null, me.reticle, ma.reticle);
            placement.EditorConfigure(origin, cam, reticle.transform, reticle);

            var exhibitGo = (GameObject)PrefabUtility.InstantiatePrefab(exhibitPrefab, scene);
            exhibitGo.transform.position = new Vector3(0f, 0f, 1.5f);
            exhibitGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            app.EditorConfigure(exhibitGo.GetComponent<SpecimenExhibit>(), placement, anchors, tracking);
            ui.EditorConfigure(app, cam, TMP_Settings.defaultFontAsset);

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        public static void ApplyRenderSettings(Cubemap reflection)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.61f, 0.65f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.42f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.20f);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflection;
            RenderSettings.reflectionIntensity = 1f;
        }

        // ------------------------------------------------------------------ project configuration

        static void ConfigureProject()
        {
            // Build scenes: the new experience first; the original Compton demo kept but disabled.
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            if (File.Exists(LegacyScenePath)) scenes.Add(new EditorBuildSettingsScene(LegacyScenePath, false));
            EditorBuildSettings.scenes = scenes.ToArray();

            PlayerSettings.productName = "TID 2.0";
            PlayerSettings.bundleVersion = "2.1";
            PlayerSettings.Android.bundleVersionCode = 3;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.tuuniversidad.tid20");

            // XREAL requirements (already satisfied by the original project; enforced here).
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel29)
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            // 4x MSAA on the Android quality level: thin glass edges and tracks shimmer without it.
            var qsAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            if (qsAsset != null)
            {
                var so = new SerializedObject(qsAsset);
                var levels = so.FindProperty("m_QualitySettings");
                var perPlatform = so.FindProperty("m_PerPlatformDefaultQuality");
                int androidLevel = 2;
                if (perPlatform != null)
                    for (int i = 0; i < perPlatform.arraySize; i++)
                    {
                        var e = perPlatform.GetArrayElementAtIndex(i);
                        if (e.FindPropertyRelative("first").stringValue == "Android") androidLevel = e.FindPropertyRelative("second").intValue;
                    }
                if (levels != null && androidLevel < levels.arraySize)
                {
                    levels.GetArrayElementAtIndex(androidLevel).FindPropertyRelative("antiAliasing").intValue = 4;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Android XR loaders: keep only XREAL (Mock HMD would take over when glasses are not connected).
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (general != null && general.Manager != null)
            {
                var mgr = general.Manager;
                foreach (var loader in mgr.activeLoaders.ToList())
                    if (loader != null && loader.GetType().Name.IndexOf("MockHMD", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mgr.TryRemoveLoader(loader);
                        Debug.Log("[RadLab] Removed Mock HMD loader from Android XR loaders.");
                    }
                EditorUtility.SetDirty(mgr);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
