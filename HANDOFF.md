# HANDOFF — TID 2.0 · Radiation Lab (XREAL Beam Pro + XREAL One)

Last updated: 2026-11-26 17:20. Lets a new session continue without repeating the analysis.

## 1. Target hardware and project facts (verified)

| Item | Value |
|---|---|
| Hardware (user) | **XREAL Beam Pro + XREAL One, no XREAL Eye**. The app must not depend on Eye. |
| Project folder | `C:\Users\ginoa\TID 1.1.3` (the same project that produced `Documents\TID 1.4.apk`) |
| Unity | 2022.3.62f3, Built-in RP, Linear, Android IL2CPP ARM64, OpenGL ES3, minSdk 29 |
| XREAL SDK | XREAL XR Plugin **3.1.0** (`com.xreal.xr`, from `C:/Users/ginoa/Downloads/com.xreal.xr.tar.gz`). Settings: Single Pass Instanced, initial tracking **6DoF**, devices Reality+Vision |
| Added package | AR Foundation **5.1.6** (only change; unlocks XREAL plane/anchor/session subsystems) |
| Other | XRI 2.6.5, Input System 1.14.0, Core Utils 2.5.2, XR Management 4.5.3, TMP 3.0.7 |
| App | `TID 2.0`, version 2.0 (code 2), id `com.tuuniversidad.tid20` (installs next to TID 1.4) |
| Git | local repo, branch `main`, no remote. Last commit: see `git log -1` (milestone "Fix Beam Pro input…") |
| APK (current) | **`Builds/TID-2.1-RadiationLab-Compton.apk`** (v2.1, versionCode 3, built 17:40, 0 errors) |
| APK (stable backup) | `Builds/Stable/TID-2.0-RadiationLab_STABLE_6DoF_2026-11-26.apk` = v2.0, **confirmed by the user on Beam Pro + XREAL One: 6DoF works, jar and radiation visible**. Git tag `v2.0-stable`. |
| Backups | `_Backup_pre_RadiationLab_2026-11-26/` (configs before any change; not in git) |

Earlier projects (`~/TID`, `~/TID 1`, `~/TID 1.2`) were checked: all use the XREAL SDK with initial tracking 6DoF;
none uses ARCore or another tracking source. TID 1.4's Compton scene sat 2.5 m away and was ~2 m wide, which
explains "having to walk a lot" if positional tracking was available.

## 2. Experience (current behaviour)

1. Launch → after 0.8 s the jar appears **automatically** 1.3 m in front of the user on a 1.05 m pedestal
   (jar centre ≈ 0.3 m below eye level), radiation on. If XREAL detects the floor under it within 25 s it settles on it.
2. User walks around it (if the hardware delivers position) — the exhibit is a world-space object, optionally parented
   to an XREAL `ARAnchor` (with a safety net that drops the anchor if it ever jumps > 0.75 m).
3. If the hardware/mode is **rotation-only (3DoF)**, the jar turns slowly (turntable, 12°/s) so all sides can be seen;
   the panel says so. No camera movement is simulated.
4. Move: point at the jar + tap (or "Mover") → follows the pointer over detected planes (or a manual surface with
   Altura +/− if nothing is detected) → tap to drop. Feedback: toast + contact-ring pulse + haptic.
5. Panel (lower-left, lazy follow, minimizable): status · hint/toast · [Mover] [α] [β] [γ] [Información].
6. **Hidden diagnostics**: tap the status line → XR state, device, tracking mode, position feature/flag, head position,
   max measured displacement, cameras, exhibit/anchor state, per-type radiation render state, shader support, FPS,
   last error. Logcat: lines tagged `[RadLab][Track]` every 2 s.

## 3. Root causes found and fixes

| Problem reported | Cause | Fix |
|---|---|---|
| Buttons / "Place Here" did nothing | XRI starter actions bind by usage (`<XRController>{RightHand}/{TriggerButton}`); `XREALController` declares controls without usages, so XRI never sees the tap (the 1.4 scene had empty bindings too) | `XrInput` reads `XREALController.TriggerButton` directly (same control as XREAL's own "XREAL Actions"/`XREALInput` sample). Own panel pointer in `LabUI` (ray vs canvas planes, hover, cursor, line); pose from XRI → XREAL device → `XRNode.RightHand` → head gaze. XRI raycaster removed from our canvases to avoid double clicks. |
| Radiation not visible | In the tested build the app started in placement/preview mode where radiation is intentionally off, and placement could not be confirmed (input bug). Also, a "limited tracking" classification would dim radiation to 20%. | Auto-placement with radiation on; preview keeps radiation at 50%; tracking classified from real flags (3DoF is not "lost"); degraded dimming only to 60%; tracks thicker/brighter. |
| Duplicated image in the glasses | **Not reproduced (no device access).** Checked: single scene camera (XREAL rig) + XREAL's virtual-controller camera (phone screen); manifest has `nreal_sdk=true` and `com.nreal.supportDevices=1|XrealLight|2|XrealAir` (same as TID 1.4); Mock HMD loader removed from Android (it could take over and render plain SBS when XREAL init fails); all custom shaders have stereo-instancing/multiview macros. | Diagnostics now log/show `XRSettings.loadedDeviceName`, stereo mode, eye texture size, screen size, displays and all active cameras → send these to confirm the cause on device. |

## 4. Verification status

| Test | Editor / code-level | On Beam Pro + XREAL One |
|---|---|---|
| Compiles (runtime, editor, tests) | ✅ 0 errors | — |
| Static validation (26 checks: wiring, world-space exhibit, no locomotion, XREAL-only loader, shaders, track physics, 360° octants) | ✅ `Builds/Validation/validation_report.txt` | — |
| PlayMode test: auto-placement in front, walk 360° around (exhibit fixed to 1e-5 m), Info tap via pointer, diagnostics, Mover tap, drop on surface where pointed, tap on jar picks it up, not parented to camera | ✅ `playmode_results.xml` | ❌ not tested |
| APK build | ✅ | install/launch ❌ not tested |
| Radiation visible, both eyes, no duplication | renders ✅ (`Builds/Validation/*.png`) | ❌ **must be checked** |
| Real 6DoF on XREAL One without Eye | cannot be determined offline | ❌ **check diagnostics: walk 1 m, "desplazamiento medido" must grow** |
| Beam Pro tap / pointer | simulated ✅ | ❌ must be checked |

## 5. Code map

`Assets/RadiationLab/` — Scripts (asm `RadiationLab.Runtime`, define `RADLAB_ARFOUNDATION`):
`App/RadLabApp.cs` (flow), `XR/XrInput.cs` (tap + controller pose), `XR/SurfacePlacementController.cs`,
`XR/WorldAnchorController.cs`, `XR/TrackingStatusMonitor.cs` (runtime tracking classification + logs),
`Exhibit/SpecimenExhibit.cs`, `Exhibit/RadiationEmitter.cs` (GPU 3D tracks), `Core/*` (JarSpec, physics, meshes),
`UI/LabUI.cs` (panel, pointer, info card, diagnostics), `UI/Localization.cs`.
Shaders `RadLab/*`. Editor: `RadLabBuilder.cs` (generates assets/scene/config/APK), `RadLabValidation.cs`.
Tests: `Tests/RadLabPlayModeTests.cs`. Scene: `Scenes/RadiationLab.unity` (generated — edit the builder, then rebuild).

## 6. Build / test commands (Unity closed)

```
"C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath "C:\Users\ginoa\TID 1.1.3" -buildTarget Android -executeMethod RadiationLab.EditorTools.RadLabBuilder.BatchEverything -logFile build.log
"C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath "C:\Users\ginoa\TID 1.1.3" -buildTarget Android -runTests -testPlatform PlayMode -testResults Builds\Validation\playmode_results.xml -logFile tests.log
```
Install: `adb install -r Builds\TID-2.0-RadiationLab.apk` · Logs: `adb logcat -s Unity` (look for `[RadLab]`, `XREALXRLoader`, `Device Category`).

## 6b. v2.1 — Compton demonstration + Beam Pro button (on top of the stable v2.0; tracking/jar/radiation untouched)

User feedback on v2.0 (device test): jar visible, radiation visible, **6DoF works perfectly on Beam Pro + XREAL One
without Eye** (so `TrackingStatusMonitor` reports Tracking; the 3DoF turntable path stays dormant).

**Click input (`XR/XrInput.cs`, `XR/AndroidKeyBridge.cs`, `Plugins/Android/RadLabKeyBridge.java`)**
- XREAL SDK virtual controller (Beam Pro screen) exposes: touchpad = `TriggerButton` (+`Primary2DAxis`), Home =
  `MenuButton`, App = `CustomButton0`. None is red. The **red physical side button is not part of the XREAL SDK**.
- Accepted as click: touchpad tap (`XREALController.TriggerButton`), any Input System button except touchscreen /
  mouse / Escape, and any raw Android key except Home/Back/Power/Volume/Menu/AppSwitch, captured by
  `RadLabKeyBridge.java` (wraps the Unity window callback, delegates everything, does not replace the activity).
- 0.3 s refractory period = one click per press even if several sources fire.
- **Unverified on device:** whether the Beam Pro OS forwards the red button to apps. Diagnostics show
  "Tecla Android: KEYCODE_… (code N)" and logcat `RadLabKeyBridge`/`[RadLab][Input]` lines → if nothing appears
  when pressing it, the system consumes it and it cannot be used; the touchpad tap remains the click.
- Pointer: line turns white + cursor dot grows + button scales 1.08 when a button is selectable. Start toast explains
  how to select (9 s).

**Compton effect (`Exhibit/ComptonDemo.cs`, shader `RadLab/ComptonLine`, materials `M_ComptonLine`, `M_ComptonHead`)**
- Panel button "Compton" toggles it; repeats automatically every ~9 s with a new geometry and the next gamma line
  (609.3, 351.9, 1120.3, 295.2 keV — Bi-214 / Pb-214).
- Exact free-electron kinematics: E' = E/(1+(E/mc²)(1−cosθ)), T = E−E', p_e = p_γ − p_γ'. θ from Klein–Nishina,
  θ < 25° rejected (didactic bias). Validation checks E'(609.3 keV, 90°) = 277.9 keV and energy + relativistic
  momentum conservation for 200 angles (max rel. error 1e-5).
- Visuals: incident photon white wave train, white flash at the interaction point, scattered photon pink with longer
  wavelength (∝ 1/E), recoil electron yellow-green, slower (v = βc), irregular trail, stops at the glass; billboard
  labels with energies and angle. Interaction in the air inside the jar. Background radiation at 60% while active
  (never off). Child of the jar root → follows scale, never moves the jar.
- Tests: PlayMode test taps the Compton button, waits for ≥2 events, checks E'<E, energy conservation, direction
  change, background stays on, jar pose/scale unchanged, double press = 1 click, second tap disables and restores.

## 7. Pending / next steps

1. **Device test** (section 4 column 3). Ask the user for: diagnostics photo + `adb logcat -d -s Unity > radlab.log`.
2. If diagnostics show `posición(feature)=False` / displacement stays ~0 → hardware is 3DoF: keep turntable mode,
   consider adding touchpad drag rotation (read `XREALController.Primary2DAxis`).
3. If the image is duplicated: compare `disp=`, `estéreo=`, `Textura ojo`, `pantalla` in diagnostics. If XR is
   not active (`XR activo=False`), the XREAL loader failed (check logcat for `XREALXRLoader` errors / device category).
4. Optional: persistent anchors; hand tracking.
