# HANDOFF — TID 2.0 · Radiation Lab (XREAL Mixed Reality)

Last updated: 2026-11-26. This file lets a new session continue without repeating the project analysis.

## 1. Project facts (verified)

| Item | Value |
|---|---|
| Project folder | `C:\Users\ginoa\TID 1.1.3` (this folder produced the original `TID 1.4.apk`) |
| Unity | **2022.3.62f3** (installed at `C:\Program Files\Unity\Hub\Editor\2022.3.62f3`, with Android module) |
| Render pipeline | Built-in, Linear colour space |
| Android | IL2CPP, ARM64, OpenGL ES3, minSdk 29, targetSdk 31 |
| XREAL SDK | **XREAL XR Plugin 3.1.0** (`com.xreal.xr`, tarball `C:/Users/ginoa/Downloads/com.xreal.xr.tar.gz`) — XR Plug-in Management based (not legacy NRSDK, no OpenXR) |
| XREAL settings | Stereo: Single Pass Instanced · Initial tracking: **6DoF** · Devices: Reality + Vision |
| Other packages | XR Interaction Toolkit 2.6.5, Input System 1.14.0, XR Core Utils 2.5.2, XR Management 4.5.3, TextMeshPro 3.0.7 |
| **Added** | **AR Foundation 5.1.6** — the only package change (verified in packages-lock). Enables XREAL's plane detection, anchor, session subsystems (XREAL code is `#if XR_ARFOUNDATION`). |
| App identity | product `TID 2.0`, version 2.0 (code 2), id `com.tuuniversidad.tid20` (old app `com.tuuniversidad.tid14` stays installable side by side) |

Original content (kept, untouched): `Assets/ComptonReconstruccionAR (1).cs` used in
`Assets/Samples/XREAL XR Plugin/3.1.0/Interaction Basics/HelloMR/HelloMR.unity` (still in Build Settings, disabled).

Backups of every config file changed: `_Backup_pre_RadiationLab_2026-11-26/` (not in git).
Git: local repository initialised in the project root (branch `main`, no remote).

## 2. What was implemented — `Assets/RadiationLab/`

```
Scripts/ (asm RadiationLab.Runtime; define RADLAB_ARFOUNDATION when AR Foundation present)
  Core/JarSpec.cs              jar dimensions (m) shared by meshes and physics
  Core/RadiationPhysics.cs     U-238 series alpha lines, beta branches, Geiger rule, Katz-Penfold range, beta spectrum sampling
  Core/ProceduralMeshes.cs     lathe jar (real wall thickness), knurled lid, PTFE stand, uraninite rock, pedestal, reticle
  Exhibit/RadiationEmitter.cs  GPU 3D tracks: α/β/γ meshes (1 draw call each), stop distances from jar geometry
  Exhibit/SpecimenExhibit.cs   exhibit root: floor (pedestal) / table layouts, scale 1:1·2:1·3:1, dimming, placard
  XR/TrackingStatusMonitor.cs  XREAL tracking type + head tracking flags + ARSession reason -> Tracking/Limited/3DoF/NoXR
  XR/SurfacePlacementController.cs  ray vs XREAL horizontal planes (polygon + tolerance), manual surface fallback, reticle
  XR/WorldAnchorController.cs  ARAnchor at placement pose (XREAL anchor subsystem) or plain world pose fallback
  App/RadLabApp.cs             state machine Placing -> Placed, confirm input, reposition, reset
  UI/LabUI.cs, UI/Localization.cs   lazy-follow control panel + info card (ES default / EN)
Shaders/  RadLab_Glass, RadLab_RadiationTracks, RadLab_SourceGlow, RadLab_Mineral, RadLab_AccentGlow, RadLab_PlaneGrid
          (all with single-pass-instanced/multiview stereo macros)
Editor/   RadLabBuilder.cs (generates everything + project config + APK), RadLabValidation.cs (checks + renders)
Generated/, Materials/, Prefabs/, Scenes/RadiationLab.unity   <- produced by the builder (re-runnable)
```

Scene `Assets/RadiationLab/Scenes/RadiationLab.unity`:
- `XR Interaction Setup` = XREAL's official rig prefab (XR Origin + controllers + EventSystem/XR UI module + XREAL session manager + notification listener). Locomotion disabled (XREAL already deactivates "Locomotion System"; builder disables providers/teleport too).
- `XR Origin` gets `ARPlaneManager` (Horizontal, prefab `RadLabARPlane`) and `ARAnchorManager`; `AR Session` object has `ARSession` + `ARInputManager` (mirrors XREAL's PlaneDetection sample).
- `Radiation Lab` object: TrackingStatusMonitor, SurfacePlacementController, WorldAnchorController, RadLabApp, LabUI.
- `RadiationExhibit` prefab instance (world-space root, never parented to camera/rig).

## 3. How to open / rebuild / build

1. Open `C:\Users\ginoa\TID 1.1.3` in Unity Hub with 2022.3.62f3 (Android platform).
2. Menu **Radiation Lab → 1. Build Scene and Assets** (regenerates meshes/materials/prefabs/scene, config).
3. Menu **Radiation Lab → 2. Render Validation Views** → `Builds/Validation/*.png` + `validation_report.txt`.
4. Menu **Radiation Lab → 3. Build Android APK** → `Builds/TID-2.0-RadiationLab.apk`.

Batch (Unity closed):
```
"C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath "C:\Users\ginoa\TID 1.1.3" -buildTarget Android -executeMethod RadiationLab.EditorTools.RadLabBuilder.BatchEverything -logFile build.log
```
(`BatchBuildAll`, `BatchBuildAndValidate`, `BatchValidate`, `BatchBuildApk` also exist; exit code 0 = success.)

## 4. Status

See section "Current status" at the end (kept up to date).

## 5. XREAL SDK considerations

- 6DoF (world locking while walking) needs glasses with SLAM cameras: XREAL Air 2 Ultra, or One / One Pro with the XREAL Eye camera. Air / Air 2 / One without Eye are 3DoF: the app detects this (`XREALPlugin.GetTrackingType()`, `IsHMDFeatureSupported(...POSITION)`) and warns in the panel.
- Plane detection / anchors only exist through AR Foundation subsystems ("XREAL Plane Detection", "XREAL Anchor", "XREAL Session"). Anchors: `supportsTrackableAttachments = false` (cannot attach to planes) → we add a free anchor at the placement pose. Persistent anchors (save/load map files) exist in the SDK but were **not** used: they need a map-quality scanning UX; documented as future work.
- `XREALSessionManager` (in rig) caches camera pose on pause/resume and handles recenter (hold Home/menu button on the controller). After a recenter, press **Reubicar** if the jar is off.
- Never move the XR Origin at runtime (would shift content relative to the room).
- Mock HMD loader was removed from the Android loader list (kept as a package) so it can't take over when the glasses are disconnected.

## Current status

| Area | State | Evidence |
|---|---|---|
| Compilation (runtime, editor, tests) | OK, 0 errors | batch logs |
| Scene/asset generation | OK | `RadLabBuilder.BuildAll` |
| Static validation (26 checks) | ALL PASS | `Builds/Validation/validation_report.txt` |
| PlayMode smoke test (place, walk 360° around, toggles, scale, info, language, reposition, reset) | PASS (1/1) | `Builds/Validation/playmode_results.xml` |
| Offline renders front/back/sides/top/below/close-up/wide/table | OK | `Builds/Validation/0*.png`, `10_user_view_ui.png` |
| Android APK | see section 7 | `Builds/TID-2.0-RadiationLab.apk` |
| **Physical test on XREAL glasses** | **NOT DONE** | checklist in `RadiationLab_README.md` |

Track statistics (seed 238): 220 α / 160 β / 240 γ; every α ends inside the jar (max 7.2 cm from axis);
β: 128 absorbed by jar, 31 stopped in air (Pb-210, low energy), 1 through the glass (physically ~1% for 3 mm glass);
γ: 240/240 leave the jar; all 8 direction octants covered.

UI note: the control panel sits 25° to the lower-left of the view direction (`LabUI.panelYawOffset`) so it never
covers the jar; it can be minimized.

## 7. APK (final build)

- `Builds/TID-2.0-RadiationLab.apk` — 132.6 MB, built 2026-11-26 16:13, BuildResult Succeeded, 0 errors.
- Contains libXREALXRPlugin.so, libnr_loader.so, libil2cpp.so (arm64-v8a). libUnityMockHMD.so is still bundled
  because the Mock HMD package is installed, but its loader is no longer in the Android loader list (inactive).
- Install: `adb install -r "C:\Users\ginoa\TID 1.1.3\Builds\TID-2.0-RadiationLab.apk"`
  (adb: `C:\Users\ginoa\adb\platform-tools-latest-windows\platform-tools\adb.exe`).
- Final changes after the first build: lid has a clear glass window (specimen visible from above, small trefoil
  sticker at its front edge); control panel offset 25° to the lower-left. Validation and PlayMode test re-run: PASS.
- Known cosmetic note: the `10_user_view_ui.png` test capture is taken before the lazy-follow panel settles
  (batch mode runs frames faster than real time), so it does not show the panel's final position.

## 6. Next steps (if continuing)

1. Physical test on XREAL hardware (checklist in `RadiationLab_README.md`), tune: particle brightness (`Materials/M_*Tracks.mat`), panel distance (`LabUI` fields), pedestal height (`RadLabBuilder.PedestalHeight`).
2. Optional: persistent anchors (XREALAnchorSubsystem.TrySaveAnchorAsync / TryLoadAnchor + MapQualityIndicator sample).
3. Optional: hand-tracking input (XR Hands package + XREAL hand subsystem); current input = XREAL controller ray (phone/Beam Pro) or head gaze fallback.
