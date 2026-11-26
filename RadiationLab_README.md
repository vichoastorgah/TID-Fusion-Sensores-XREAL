# TID 2.0 · Radiation Lab — XREAL Mixed Reality

Mixed-reality visualization of radiation from a sealed uraninite specimen jar, world-locked in the real
room so it can be inspected from every side. Upgrade of `TID 1.4` (same Unity project, same XREAL SDK).

## What the user experiences

1. **Placement.** On launch, a ring reticle follows the XREAL controller ray (phone / Beam Pro), or your gaze if no controller is tracked. Horizontal surfaces detected by the glasses glow faintly with a grid.
   - Point at the **floor**: the jar appears on a 0.90 m display pedestal.
   - Point at a **table**: it sits directly on the table.
   - The preview follows the reticle. **Tap the controller** (or press *Colocar aquí*) to place it.
   - If no surface is detected (dark room, featureless floor, hardware without plane detection), use *Modo manual*. Raise or lower the virtual surface with *Altura +/−* until the base touches the real floor or table.
2. **Inspection.** The jar stays fixed in the room: an XREAL spatial anchor at the placement pose, on top of 6DoF head tracking. Walk around it, crouch, and look from above or from below through the clear acrylic plate.
3. **Panel** (follows your view loosely, below eye level, can be minimized):
   - tracking status light
   - α / β / γ toggles
   - scale 1:1 · 2:1 · 3:1
   - *Reubicar* (reposition), *Información* (science card next to the jar), *Reiniciar* (reset), ES/EN

## Scientific content (illustrative, labelled "conceptual representation")

| | Model used | What you see |
|---|---|---|
| Specimen | Natural uraninite (UO₂) in secular equilibrium with the U-238 series | Pitch-black mineral with yellow-green secondary crust and orange gummite, on a PTFE stand inside a sealed jar (3 mm glass walls, 15 cm diameter, knurled aluminium lid with a clear glass window and an ISO 361 trefoil sticker) |
| α | The 8 alpha lines of the series (4.20–7.69 MeV); range in air from Geiger's rule (≈2.7–6.8 cm) | Short, thick orange tracks growing from the rock, like a cloud chamber. All stop in the air or at the glass. |
| β | 6 beta emitters, allowed-shape energy spectrum; electron range from Katz–Penfold; residual range compared with the glass path | Thin, wiggly cyan streaks (scattering). Almost all are absorbed by the glass (small flash). The rare energetic ones (Bi-214, Pa-234m) continue outside. |
| γ | Passes a few mm of glass almost unattenuated | Long violet wave-packet streaks crossing the glass in every direction. Their density falls with distance (geometric 1/r² dilution). |

Particle counts, speeds (enormously slowed), thickness and colours are illustrative. No dose or activity values are shown or implied.

## Testing with XREAL glasses

Requirements:
- **6DoF glasses** for world locking while walking: XREAL Air 2 Ultra, or One / One Pro with the XREAL Eye camera. On 3DoF-only glasses the app runs, but the panel warns that the object cannot stay anchored while you walk.
- Android host: XREAL Beam Pro, or a compatible phone running the XREAL controller.

Install:
```powershell
adb install -r "C:\Users\ginoa\TID 1.1.3\Builds\TID-2.0-RadiationLab.apk"
```
The new package ID is `com.tuuniversidad.tid20`, so it installs alongside the old TID 1.4. Launch "TID 2.0" with the glasses connected.

Checklist (please record pass/fail):
1. Status light turns green, "Seguimiento 6DoF estable", within a few seconds of looking around.
2. Floor grid appears; the reticle snaps to the floor and the preview shows the pedestal. On a table it shows no pedestal.
3. Tap to place. The panel shows "· anclado" (anchored).
4. Turn your head quickly: the jar must not move or swim with the head.
5. Walk a full circle around it at about 1 m: it must stay on the same floor spot. Check from front, back, sides, above, and crouched from below.
6. Radiation is visible from every side; α stays inside the jar; γ crosses the glass.
7. Cover the cameras or turn off the lights: the status turns amber and the jar dims. When tracking recovers it returns to the same place (or use *Reubicar*).
8. *Reubicar*, *Reiniciar*, *Escala*, α/β/γ, *Información* and ES/EN all respond to the controller ray.
9. In a room without detectable planes, *Modo manual* lets you place the jar on the floor.
10. Comfort: no obvious stutter. Frame rate can be checked with XREAL's Metrics sample if needed.

## Implementation summary

- New module `Assets/RadiationLab` (runtime scripts, 6 custom stereo-safe shaders, editor builder, validation, tests). Original Compton demo untouched.
- Rig: XREAL's official `XR Interaction Setup` prefab, plus AR Foundation 5.1.6 (`ARSession`, `ARPlaneManager`, `ARAnchorManager`), which activates XREAL's own plane, anchor and session subsystems. Locomotion disabled, so the rig never moves.
- Radiation: 620 GPU-animated 3D track meshes in 3 draw calls, with ends computed from the jar geometry. No billboards and no per-frame CPU work.
- Placement: ray against detected horizontal planes, with a 25 cm polygon tolerance. The jar faces the user once at placement and never turns afterwards. Pedestal vs. table is chosen by height below the eyes. A manual virtual surface is the fallback.
- Tracking monitor: XREAL tracking type, head tracking flags, and the XREAL session's not-tracking reason. Debounced. The exhibit dims while tracking is degraded.
- Project: Mock HMD removed from the Android XR loaders; 4× MSAA on the Android quality level. Product `TID 2.0`, version 2.0.

## Known limitations

- **Not yet tested on physical XREAL hardware.** Verified so far: compilation, automated validation (scene wiring, world-space hierarchy, shader compilation, track physics), a PlayMode smoke test that simulates walking around the jar, offline renders from 9 viewpoints, and a successful APK build.
- Plane detection quality depends on lighting and floor texture (XREAL SLAM). Glossy or uniform floors, darkness and outdoor sunlight can prevent detection; manual mode covers these cases.
- Persistent anchors (keeping the jar in place across app restarts) are supported by the XREAL SDK but not implemented: they require a map-scanning UX. Placement takes about 2 seconds per session.
- After an XREAL *recenter* (long-press of the controller's home button) the content may shift; use *Reubicar*.
- Hand tracking is not enabled (controller ray / gaze only).
- The validation renders show the image on black, which is how an additive display renders it (black = see-through). Real brightness and contrast depend on room lighting and the glasses' dimming setting.
