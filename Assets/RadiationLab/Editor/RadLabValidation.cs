using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RadiationLab.EditorTools
{
    /// <summary>
    /// Code-level validation (no XR hardware): scene wiring, world-space placement of the exhibit,
    /// XR loader configuration, shader compilation, radiation-track statistics, plus offline renders
    /// of the exhibit from several viewpoints (front, back, sides, top, below) into Builds/Validation.
    /// </summary>
    public static class RadLabValidation
    {
        const string OutDir = "Builds/Validation";

        public static bool Run()
        {
            Directory.CreateDirectory(OutDir);
            var report = new StringBuilder();
            bool ok = true;
            void Check(bool condition, string what)
            {
                report.AppendLine((condition ? "PASS  " : "FAIL  ") + what);
                if (!condition) ok = false;
            }

            // ---------------------------------------------------------- scene wiring
            var scene = EditorSceneManager.OpenScene(RadLabBuilder.ScenePath, OpenSceneMode.Single);
            var app = Object.FindObjectOfType<RadLabApp>(true);
            var exhibit = Object.FindObjectOfType<SpecimenExhibit>(true);
            var origin = Object.FindObjectOfType<XROrigin>(true);
            Check(app != null, "RadLabApp present in scene");
            Check(exhibit != null, "SpecimenExhibit present in scene");
            Check(origin != null && origin.Camera != null, "XR Origin with camera present (XREAL XR Interaction Setup)");
            Check(Object.FindObjectOfType<LabUI>(true) != null, "LabUI present");
            Check(Object.FindObjectOfType<SurfacePlacementController>(true) != null, "SurfacePlacementController present");
            if (exhibit != null && origin != null)
            {
                Check(exhibit.transform.parent == null, "Exhibit is a world-space root object (no parent)");
                Check(!exhibit.transform.IsChildOf(origin.transform), "Exhibit is not part of the XR rig / camera hierarchy");
            }
#if RADLAB_ARFOUNDATION
            Check(Object.FindObjectOfType<UnityEngine.XR.ARFoundation.ARSession>(true) != null, "ARSession present (XREAL session subsystem)");
            Check(origin != null && origin.GetComponent<UnityEngine.XR.ARFoundation.ARPlaneManager>() != null, "ARPlaneManager on XR Origin (XREAL plane detection)");
            Check(origin != null && origin.GetComponent<UnityEngine.XR.ARFoundation.ARAnchorManager>() != null, "ARAnchorManager on XR Origin (XREAL spatial anchors)");
#endif
            var locos = origin != null ? origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.LocomotionProvider>(false).Where(l => l.isActiveAndEnabled).ToList() : new List<UnityEngine.XR.Interaction.Toolkit.LocomotionProvider>();
            Check(locos.Count == 0, "No active locomotion providers (rig never moves, so content stays world-locked)");

            // ---------------------------------------------------------- project configuration
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            var loaders = general != null && general.Manager != null ? general.Manager.activeLoaders.Select(l => l.GetType().Name).ToList() : new List<string>();
            report.AppendLine("INFO  Android XR loaders: " + string.Join(", ", loaders));
            Check(loaders.Count >= 1 && loaders[0].Contains("XREAL"), "XREAL XR loader is the first Android loader");
            Check(EditorBuildSettings.scenes.Length > 0 && EditorBuildSettings.scenes[0].path == RadLabBuilder.ScenePath && EditorBuildSettings.scenes[0].enabled, "RadiationLab scene is the first enabled build scene");
            Check(PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) == ScriptingImplementation.IL2CPP, "IL2CPP scripting backend");
            Check(PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "ARM64 target");

            foreach (var name in new[] { "RadLab/Glass", "RadLab/RadiationTracks", "RadLab/SourceGlow", "RadLab/Mineral", "RadLab/AccentGlow", "RadLab/PlaneGrid" })
            {
                var sh = Shader.Find(name);
                Check(sh != null && !ShaderUtil.ShaderHasError(sh), $"Shader {name} compiles");
            }

            // ---------------------------------------------------------- renders + radiation statistics
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RadiationLab/Prefabs/RadiationExhibit.prefab");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/RadiationLab/Generated/Textures/RL_StudioReflection.cubemap");
            RadLabBuilder.ApplyRenderSettings(cube);
            var light = new GameObject("Key Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.05f; light.color = new Color(1f, 0.97f, 0.92f);
            light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var ex = go.GetComponent<SpecimenExhibit>();
            ex.EditorPreview(SurfaceKind.Floor, 1);
            var emitter = go.GetComponentInChildren<RadiationEmitter>();
            emitter.Build();
            var s = emitter.Statistics;
            report.AppendLine($"INFO  tracks: alpha {s.alpha}, beta {s.beta}, gamma {s.gamma}");
            report.AppendLine($"INFO  alpha stopped by glass/stand/lid: {s.alphaStoppedByGlassOrStand}; max end radius {s.alphaMaxEndRadius * 100f:0.0} cm (jar outer radius 7.5 cm)");
            report.AppendLine($"INFO  beta absorbed by jar: {s.betaAbsorbedByJar}, penetrated glass: {s.betaPenetrated}, stopped in air: {s.betaStoppedInAir}");
            report.AppendLine($"INFO  gamma ending outside the jar: {s.gammaEndOutsideJar}");
            report.AppendLine("INFO  direction octant counts: " + string.Join(", ", s.octantCounts));
            Check(s.alphaAllEndInsideJar, "Every alpha track ends inside the jar (stopped by air or glass)");
            Check(s.betaAbsorbedByJar > s.betaPenetrated && s.betaPenetrated > 0, "Most betas absorbed by the glass, a few energetic ones penetrate");
            Check(s.gammaEndOutsideJar >= s.gamma * 0.95f, "Gamma tracks leave the jar");
            int total = s.alpha + s.beta + s.gamma;
            Check(s.octantCounts.All(c => c > total / 8 * 0.35f), "Emission covers all 8 direction octants (360 degree field)");
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.EndsWith("Tracks")))
                Check(r.GetComponent<MeshFilter>().sharedMesh != null && r.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0, $"{r.name}: 3D track mesh generated ({r.GetComponent<MeshFilter>().sharedMesh?.vertexCount} vertices, 1 draw call)");

            Shader.SetGlobalFloat("_RadTime", 7.3f);
            Vector3 c = ex.JarCenterWorld;
            Render("01_front", c + new Vector3(0f, 0.30f, 0.80f), c);
            Render("02_right", c + new Vector3(0.80f, 0.25f, 0f), c);
            Render("03_back", c + new Vector3(0.05f, 0.25f, -0.80f), c);
            Render("04_left", c + new Vector3(-0.80f, 0.15f, 0.05f), c);
            Render("05_top", c + new Vector3(0.02f, 0.85f, 0.10f), c);
            Render("06_below", c + new Vector3(0.10f, -0.55f, 0.32f), c);
            Render("07_closeup", c + new Vector3(0.10f, 0.08f, 0.40f), c, 40f);
            Render("08_wide_floor", c + new Vector3(0.6f, 0.45f, 2.3f), c + Vector3.down * 0.3f, 55f);
            // ---------------------------------------------------------- Compton demonstration
            var ce = ComptonDemo.Scatter(609.3f, Vector3.forward, 90f * Mathf.Deg2Rad, 0f);
            Check(Mathf.Abs(ce.E1 - 277.9f) < 0.5f, $"Compton: 609.3 keV at 90° gives E' = {ce.E1:0.0} keV (expected 277.9)");
            float worst = 0f;
            for (int i = 0; i < 200; i++)
            {
                float th = Mathf.Lerp(5f, 180f, i / 199f) * Mathf.Deg2Rad;
                var e = ComptonDemo.Scatter(1120.3f, new Vector3(0.3f, 0.2f, 0.9f), th, i * 0.37f);
                float pe = (e.E0 * e.d0 - e.E1 * e.d1).magnitude;                 // keV/c
                float expected = Mathf.Sqrt(e.Te * e.Te + 2f * e.Te * 511f);      // relativistic electron momentum
                worst = Mathf.Max(worst, Mathf.Abs(pe - expected) / Mathf.Max(expected, 1e-3f));
                if (Mathf.Abs(e.E0 - e.E1 - e.Te) > 1e-3f) worst = 1f;
            }
            Check(worst < 0.002f, $"Compton: energy and relativistic momentum conserved for all angles (max rel. error {worst:0.00000})");
            var compton = go.GetComponentInChildren<ComptonDemo>(true);
            Check(compton != null, "ComptonDemo present inside the jar");
            if (compton != null)
            {
                compton.EditorPreview(1.6f);
                var ev = compton.Current;
                report.AppendLine($"INFO  Compton preview: E0={ev.E0:0.0} keV θ={ev.thetaDeg:0}° E'={ev.E1:0.0} keV Te={ev.Te:0.0} keV electron {ev.electronAngleDeg:0}° β={ev.beta:0.00}");
                Vector3 pw = compton.transform.TransformPoint(ev.P);
                Vector3 side = Vector3.Cross(compton.transform.TransformDirection(ev.d0), Vector3.up).normalized;
                Render("12_compton", pw + side * 0.45f + Vector3.up * 0.12f, pw, 42f);
                Render("13_compton_other_side", pw - side * 0.45f + Vector3.up * 0.05f, pw, 42f);
            }

            ex.EditorPreview(SurfaceKind.Table, 0);
            Render("09_table_1to1", ex.JarCenterWorld + new Vector3(0.05f, 0.18f, 0.42f), ex.JarCenterWorld, 45f);
            report.AppendLine("INFO  renders written to " + Path.GetFullPath(OutDir));

            EditorSceneManager.OpenScene(RadLabBuilder.ScenePath, OpenSceneMode.Single);
            report.AppendLine(ok ? "RESULT: ALL CHECKS PASSED" : "RESULT: SOME CHECKS FAILED");
            File.WriteAllText(Path.Combine(OutDir, "validation_report.txt"), report.ToString());
            Debug.Log("[RadLab] Validation\n" + report);
            return ok;
        }

        static void Render(string name, Vector3 pos, Vector3 target, float fov = 50f)
        {
            var camGo = new GameObject("ValidationCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black; // additive display: black = see-through
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 20f;
            cam.transform.position = pos;
            cam.transform.LookAt(target, Vector3.up);
            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
        }
    }
}
