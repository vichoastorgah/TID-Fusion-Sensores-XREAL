using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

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
            for (int i = 0; i < 10; i++) yield return null;

            var app = Object.FindObjectOfType<RadLabApp>();
            Assert.IsNotNull(app, "RadLabApp");
            Assert.AreEqual(AppState.Placing, app.State);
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

            app.Reposition();
            yield return null;
            Assert.AreEqual(AppState.Placing, app.State);
            app.ResetExperience();
            yield return null;
            Assert.AreEqual(AppState.Placing, app.State);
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
