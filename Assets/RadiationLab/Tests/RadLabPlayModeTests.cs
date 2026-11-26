using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RadiationLab.Tests
{
    /// <summary>
    /// Play-mode smoke tests (no XR device: the XREAL loader is inactive in the Editor).
    /// Any error logged during the test fails it (Unity Test Framework default).
    /// </summary>
    public class RadLabPlayModeTests
    {
        [UnityTest]
        public IEnumerator Scene_Runs_Places_And_Stays_World_Locked()
        {
            SceneManager.LoadScene("RadiationLab");
            yield return new WaitForSeconds(1.5f);

            var app = Object.FindObjectOfType<RadLabApp>();
            Assert.IsNotNull(app, "RadLabApp");
            // Immediate visualization: the specimen is placed automatically at launch.
            Assert.IsTrue(app.HasBeenPlaced, "Exhibit should be placed automatically at launch");
            Assert.AreEqual(AppState.Placed, app.State);
            Assert.IsTrue(app.Exhibit.gameObject.activeInHierarchy, "Exhibit visible at launch");
            var autoCam = Camera.main.transform;
            Vector3 toExhibit = app.Exhibit.transform.position - autoCam.position; toExhibit.y = 0f;
            Assert.Less(Vector3.Angle(new Vector3(autoCam.forward.x, 0f, autoCam.forward.z), toExhibit), 5f, "Auto-placed in front of the user");
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Main camera");
            var origin = Object.FindObjectOfType<XROrigin>();
            Vector3 originPos = origin.transform.position;

            // Place on a "floor" 1.4 m in front of the user, facing them.
            var pose = new Pose(new Vector3(0f, 0f, 1.4f), Quaternion.LookRotation(Vector3.back));
            app.PlaceAt(pose, SurfaceKind.Floor);
            yield return null;
            Assert.AreEqual(AppState.Placed, app.State);
            var ex = app.Exhibit.transform;
            Assert.IsFalse(ex.IsChildOf(cam.transform), "Exhibit must not be attached to the camera");
            Assert.IsFalse(ex.IsChildOf(origin.transform), "Exhibit must not be part of the XR rig");
            Vector3 p0 = ex.position;
            Quaternion r0 = ex.rotation;
            Vector3 jar0 = app.Exhibit.JarCenterWorld;

            // Simulate the user walking a full circle around the jar while looking at it.
            for (int i = 0; i <= 90; i++)
            {
                float a = i * 4f * Mathf.Deg2Rad;
                cam.transform.position = p0 + new Vector3(Mathf.Sin(a) * 1.2f, 1.6f, Mathf.Cos(a) * 1.2f);
                cam.transform.LookAt(jar0);
                yield return null;
                Assert.Less(Vector3.Distance(p0, ex.position), 1e-5f, "Exhibit moved while the user walked");
                Assert.Less(Quaternion.Angle(r0, ex.rotation), 1e-3f, "Exhibit rotated towards the user");
            }
            Assert.Less(Vector3.Distance(originPos, origin.transform.position), 1e-5f, "XR Origin must never move");

            // Exercise the panel actions.
            app.ToggleRadiation(RadiationKind.Beta);
            app.ToggleRadiation(RadiationKind.Beta);
            app.CycleScale();
            var ui = Object.FindObjectOfType<LabUI>();
            ui.ToggleInfo();
            Localization.Toggle();
            for (int i = 0; i < 20; i++) yield return null;
            Localization.Toggle();
            Assert.Less(Vector3.Distance(p0, ex.position), 1e-5f, "Scale change must not move the exhibit base");

            // Capture what the user sees (panel + exhibit) for documentation.
            cam.transform.position = p0 + new Vector3(0.25f, 1.55f, 1.05f);
            cam.transform.LookAt(app.Exhibit.JarCenterWorld + Vector3.down * 0.15f);
            for (int i = 0; i < 90; i++) yield return null; // let the lazy-follow panel settle
            Capture(cam, "10_user_view_ui.png");

            // Pointer: aim at the "Info" button (gaze ray, no controller in the Editor) and tap.
            yield return new WaitForSeconds(1.5f); // let the lazy-follow panel settle
            Button infoButton = null;
            foreach (var b in ui.GetComponentsInChildren<Button>(true)) if (b.name == "Info") infoButton = b;
            Assert.IsNotNull(infoButton, "Info button");
            bool infoBefore = ui.InfoVisible;
            cam.transform.LookAt(infoButton.transform.position);
            yield return null;
            yield return null;
            Assert.AreEqual(infoButton, ui.HoveredButton, "The pointing ray should hover the Info button");
            Assert.IsTrue(app.Placement.PointerOverUI, "Placement must ignore taps while the pointer is on a button");
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.AreNotEqual(infoBefore, ui.InfoVisible, "A tap must click the hovered button");
            Assert.AreEqual(AppState.Placed, app.State, "A tap on the panel must not trigger placement logic");

            // Hidden diagnostics mode: toggled from the status line, shows XR/tracking/particle data.
            ui.ToggleDiagnostics();
            yield return new WaitForSeconds(0.7f);
            Assert.IsTrue(ui.DiagnosticsVisible, "Diagnostics toggle");
            var diagCanvas = GameObject.Find("RadLab Diagnostics");
            Assert.IsNotNull(diagCanvas, "Diagnostics canvas");
            cam.transform.LookAt(diagCanvas.transform.position);
            yield return null;
            Capture(cam, "11_diagnostics.png");
            ui.ToggleDiagnostics();
            yield return null;

            // Compton demonstration via the panel button (tap), repeats, keeps background radiation and the exhibit pose.
            Button comptonButton = null;
            foreach (var b in ui.GetComponentsInChildren<Button>(true)) if (b.name == "Compton") comptonButton = b;
            Assert.IsNotNull(comptonButton, "Compton button");
            Vector3 beforeCompton = app.Exhibit.transform.position;
            float scaleBefore = app.Exhibit.DisplayScale;
            cam.transform.LookAt(comptonButton.transform.position);
            yield return null;
            yield return null;
            Assert.AreEqual(comptonButton, ui.HoveredButton, "Pointer hovers the Compton button");
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.IsNotNull(app.Compton, "ComptonDemo");
            Assert.IsTrue(app.Compton.Active, "Tap should activate the Compton demonstration");
            yield return new WaitForSeconds(12f);
            Assert.GreaterOrEqual(app.Compton.EventCount, 2, "The Compton event repeats");
            var cev = app.Compton.Current;
            Assert.Less(cev.E1, cev.E0, "Scattered photon has less energy");
            Assert.AreEqual(cev.E0, cev.E1 + cev.Te, 0.01f, "Energy conserved");
            Assert.Greater(Vector3.Angle(cev.d0, cev.d1), 20f, "Scattered photon changes direction");
            var em = app.Exhibit.Emitter;
            Assert.Greater(em.GetIntensity(RadiationKind.Gamma), 0.3f, "Background radiation stays on during the demo");
            Assert.Less(Vector3.Distance(beforeCompton, app.Exhibit.transform.position), 1e-5f, "Compton demo must not move the jar");
            Assert.AreEqual(scaleBefore, app.Exhibit.DisplayScale, "Compton demo must not change the scale");
            // Double press within the refractory period counts once (pointing at empty space: no side effects).
            cam.transform.rotation = Quaternion.LookRotation(Vector3.up + Vector3.forward * 0.01f);
            yield return null;
            int clicks = XrInput.AcceptedClicks;
            XrInput.ForcePress();
            yield return null;
            XrInput.ForcePress();
            yield return null;
            Assert.AreEqual(clicks + 1, XrInput.AcceptedClicks, "Two presses within 0.3 s give one click");
            yield return new WaitForSeconds(0.4f);
            cam.transform.LookAt(comptonButton.transform.position);
            yield return null;
            yield return null;
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.IsFalse(app.Compton.Active, "Second tap turns the demonstration off");
            Assert.AreEqual(1f, em.BackgroundFactor, 1e-4f, "Background radiation restored");

            // Pointer: "Mover" via tap -> placing; then tap on a (manual) surface -> placed there.
            Button moveButton = null;
            foreach (var b in ui.GetComponentsInChildren<Button>(true)) if (b.name == "Move") moveButton = b;
            Assert.IsNotNull(moveButton, "Move button");
            yield return new WaitForSeconds(0.5f); // human-like gap between taps (0.3 s anti-double-click window)
            cam.transform.LookAt(moveButton.transform.position);
            yield return null;
            yield return null;
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.AreEqual(AppState.Placing, app.State, "Tap on Mover should pick the jar up");

            app.Placement.SetManualMode(true); // the Editor has no plane detection
            Vector3 target = new Vector3(cam.transform.position.x + 0.4f, app.Placement.ManualSurfaceY, cam.transform.position.z - 1.2f);
            cam.transform.LookAt(target);
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(app.Placement.Current.valid, "Placement raycast should find the surface");
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.AreEqual(AppState.Placed, app.State, "Tap should drop the jar");
            Assert.Less(Vector2.Distance(new Vector2(app.Exhibit.transform.position.x, app.Exhibit.transform.position.z), new Vector2(target.x, target.z)), 0.15f, "Dropped where the pointer was");
            Assert.IsFalse(app.Exhibit.transform.IsChildOf(cam.transform), "Still not attached to the camera");

            // Point at the jar itself and tap -> picked up again (direct manipulation).
            yield return new WaitForSeconds(0.5f);
            cam.transform.LookAt(app.Exhibit.JarCenterWorld);
            yield return null;
            yield return null;
            var probeRay = app.Placement.GetPointingRay(out _);
            bool rayHitsJar = app.Exhibit.RayHits(probeRay, 6f, out float jarDist);
            string diag = $"overUI={app.Placement.PointerOverUI} rayHitsJar={rayHitsJar} dist={jarDist:0.00} kind={app.Exhibit.Kind} " +
                          $"exhibit={app.Exhibit.transform.position} jarCentre={app.Exhibit.JarCenterWorld} ray={probeRay.origin}->{probeRay.direction}";
            XrInput.ForcePress();
            yield return null;
            yield return null;
            Assert.AreEqual(AppState.Placing, app.State, "Tap on the jar should pick it up. " + diag);
            app.PlaceAt(pose, SurfaceKind.Floor);
            yield return null;
            Assert.AreEqual(AppState.Placed, app.State);
        }

        static void Capture(Camera cam, string file)
        {
            Directory.CreateDirectory("Builds/Validation");
            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prevTarget;
            File.WriteAllBytes(Path.Combine("Builds/Validation", file), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
