using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

namespace RadiationLab
{
    /// <summary>
    /// Discreet world-space interface for XREAL glasses, built at runtime with uGUI + TextMeshPro:
    ///  - a compact control panel that lazily follows the user's gaze, below eye level, and can be minimized;
    ///  - an information card that appears next to the exhibit (world-locked, turns only to stay readable).
    /// Buttons are operated by its own pointer: the XREAL controller ray (or head gaze if the controller
    /// is not tracked) is intersected with the panel planes, the hovered button is highlighted with a
    /// cursor dot, and a tap on the controller (XrInput) clicks it. This does not depend on the XR
    /// Interaction Toolkit UI bindings, which do not match the XREAL controller layout.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public class LabUI : MonoBehaviour
    {
        [SerializeField] RadLabApp app;
        [SerializeField] Camera head;
        [SerializeField] TMP_FontAsset font;

        [Header("Panel placement")]
        [SerializeField] float panelDistance = 0.78f;
        [SerializeField] float panelDrop = 0.24f;
        [Tooltip("Horizontal offset of the panel to the left of the view direction (degrees).")]
        [SerializeField] float panelYawOffset = 30f;
        [Tooltip("Re-centre the panel when the head turns more than this away from it (degrees).")]
        [SerializeField] float followAngle = 55f;
        [SerializeField] float panelScale = 0.0006f;
        [SerializeField] float infoScale = 0.0007f;

        static readonly Color kText = new Color(0.93f, 0.96f, 0.98f);
        static readonly Color kSubtle = new Color(0.74f, 0.80f, 0.86f);
        static readonly Color kAccent = new Color(0.30f, 0.92f, 0.84f);
        static readonly Color kButton = new Color(0.16f, 0.20f, 0.25f, 0.95f);
        static readonly Color kAlpha = new Color(1.00f, 0.54f, 0.30f);
        static readonly Color kBeta = new Color(0.30f, 0.78f, 1.00f);
        static readonly Color kGamma = new Color(0.72f, 0.61f, 1.00f);

        Sprite m_Rounded, m_Circle;
        RectTransform m_Panel, m_PanelFull, m_PanelMini;
        Image m_Dot, m_MiniDot;
        TMP_Text m_Status, m_MiniStatus, m_Title, m_Hint;
        GameObject m_RowPlacing, m_RowPlacedA, m_RowPlacedB, m_HeightButtons;
        Button m_Alpha, m_Beta, m_Gamma, m_ComptonButton;
        TMP_Text m_ManualLabel, m_ScaleLabel;
        RectTransform m_Info;
        TMP_Text m_InfoBody;
        bool m_Minimized, m_InfoVisible, m_Following, m_PanelPlaced;
        readonly List<(TMP_Text text, string key)> m_Localized = new List<(TMP_Text, string)>();

        public bool InfoVisible => m_InfoVisible;
        public RectTransform PanelTransform => m_Panel;
        public bool PointerOverPanel { get; private set; }
        public Button HoveredButton => m_Hovered;

        // Pointer
        readonly List<Button> m_Buttons = new List<Button>();
        readonly List<(RectTransform canvas, RectTransform[] areas, RectTransform cursor)> m_Surfaces = new List<(RectTransform, RectTransform[], RectTransform)>();
        Button m_Hovered;
        float m_HoverHold;
        LineRenderer m_Line;
        PointerEventData m_EventData;

        void Start()
        {
            RefreshTexts();
            // The panel pointer replaces the XRI ray visuals (they would pass through the panels).
            foreach (var lv in FindObjectsOfType<UnityEngine.XR.Interaction.Toolkit.XRInteractorLineVisual>(true))
            {
                lv.enabled = false;
                var lr = lv.GetComponent<LineRenderer>();
                if (lr != null) lr.enabled = false;
            }
        }

        void Update()
        {
            if (app == null || head == null || app.Placement == null) return;
            Ray ray = app.Placement.GetPointingRay(out bool fromController);

            bool over = false;
            float best = float.MaxValue;
            Vector3 hit = default;
            int hitSurface = -1;
            for (int s = 0; s < m_Surfaces.Count; s++)
            {
                var (canvas, areas, _) = m_Surfaces[s];
                if (!canvas.gameObject.activeInHierarchy) continue;
                var plane = new Plane(canvas.forward, canvas.position);
                if (!plane.Raycast(ray, out float d) || d > 6f || d >= best) continue;
                Vector3 p = ray.GetPoint(d);
                bool inside = false;
                foreach (var a in areas)
                {
                    if (a == null || !a.gameObject.activeInHierarchy) continue;
                    Vector3 l = a.InverseTransformPoint(p);
                    if (a.rect.Contains(new Vector2(l.x, l.y))) { inside = true; break; }
                }
                if (!inside) continue;
                best = d; hit = p; hitSurface = s; over = true;
            }

            Button hovered = null;
            if (over)
            {
                var canvas = m_Surfaces[hitSurface].canvas;
                foreach (var b in m_Buttons)
                {
                    if (b == null || !b.isActiveAndEnabled || !b.interactable || !b.transform.IsChildOf(canvas)) continue;
                    var rt = (RectTransform)b.transform;
                    Vector3 l = rt.InverseTransformPoint(hit);
                    if (rt.rect.Contains(new Vector2(l.x, l.y))) { hovered = b; break; }
                }
            }
            SetHovered(hovered);
            PointerOverPanel = over;
            // Only a hovered button captures taps; the empty panel background lets taps through to the jar / floor.
            app.Placement.PointerOverUI = hovered != null;
            if (over) m_HoverHold = 1.2f; else m_HoverHold -= Time.deltaTime;

            // Cursor dot on the panel that is hit.
            for (int s = 0; s < m_Surfaces.Count; s++)
            {
                var cursor = m_Surfaces[s].cursor;
                bool show = over && s == hitSurface;
                if (cursor.gameObject.activeSelf != show) cursor.gameObject.SetActive(show);
                if (show)
                {
                    cursor.position = hit - m_Surfaces[s].canvas.forward * 0.002f;
                    cursor.localScale = Vector3.one * (hovered != null ? 1.4f : 1f);
                    var img = cursor.GetComponent<Image>();
                    if (img != null) img.color = hovered != null ? Color.white : new Color(0.45f, 1f, 0.92f, 0.95f);
                }
            }
            UpdatePointerLine(ray, fromController, over, hit);

            if (XrInput.PressedThisFrame(app.Placement.PointingController) && hovered != null)
            {
                hovered.onClick.Invoke();
                var ctrl = app.Placement.PointingController;
                if (ctrl != null) ctrl.SendHapticImpulse(0.2f, 0.04f);
            }
        }

        void SetHovered(Button b)
        {
            if (b == m_Hovered) return;
            if (m_EventData == null) m_EventData = new PointerEventData(EventSystem.current);
            if (m_Hovered != null)
            {
                m_Hovered.OnPointerExit(m_EventData);
                m_Hovered.transform.localScale = Vector3.one;
            }
            m_Hovered = b;
            if (m_Hovered != null)
            {
                m_Hovered.OnPointerEnter(m_EventData);
                m_Hovered.transform.localScale = Vector3.one * 1.08f; // "this can be selected" cue
            }
        }

        void UpdatePointerLine(Ray ray, bool fromController, bool overPanel, Vector3 panelHit)
        {
            if (m_Line == null) return;
            // A gaze ray starts between the eyes and would only be a dot: show the line for the controller only.
            m_Line.enabled = fromController;
            if (!fromController) return;
            Vector3 start = ray.origin + ray.direction * 0.04f;
            Vector3 end;
            if (overPanel) end = panelHit;
            else if (app.State == AppState.Placing && app.Placement.Current.valid) end = app.Placement.Current.pose.position;
            else end = ray.origin + ray.direction * 1.2f;
            m_Line.SetPosition(0, start);
            m_Line.SetPosition(1, end);
            var mat = m_Line.sharedMaterial;
            if (mat != null)
            {
                mat.SetColor("_Color", m_Hovered != null ? Color.white : new Color(0.35f, 0.95f, 0.88f));
                mat.SetFloat("_Intensity", m_Hovered != null ? 1.1f : 0.7f);
            }
        }

        void BuildPointerLine()
        {
            var shader = Shader.Find("RadLab/AccentGlow");
            if (shader == null) return;
            var go = new GameObject("RadLab Pointer Line");
            go.transform.SetParent(transform, false);
            m_Line = go.AddComponent<LineRenderer>();
            m_Line.useWorldSpace = true;
            m_Line.positionCount = 2;
            m_Line.startWidth = 0.003f;
            m_Line.endWidth = 0.0015f;
            m_Line.textureMode = LineTextureMode.Stretch;
            m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Line.receiveShadows = false;
            var mat = new Material(shader);
            mat.SetColor("_Color", new Color(0.35f, 0.95f, 0.88f));
            mat.SetFloat("_Intensity", 0.7f);
            mat.SetFloat("_Softness", 0.25f);
            m_Line.sharedMaterial = mat;
        }

        RectTransform MakeCursor(RectTransform canvas)
        {
            var img = Img("Cursor", canvas, new Vector2(18f, 18f), Vector2.zero, m_Circle, new Color(0.45f, 1f, 0.92f, 0.95f));
            img.gameObject.SetActive(false);
            return (RectTransform)img.transform;
        }

        void Awake()
        {
            if (app == null) app = FindObjectOfType<RadLabApp>();
            if (head == null) head = Camera.main;
            if (font == null) font = TMP_Settings.defaultFontAsset;
            m_Rounded = MakeSprite(64, 22, 24);
            m_Circle = MakeSprite(64, 32, 31);
            BuildPanel();
            BuildInfoCard();
            m_Surfaces.Add((m_Panel, new[] { m_PanelFull, m_PanelMini }, MakeCursor(m_Panel)));
            m_Surfaces.Add((m_Info, new[] { m_Info }, MakeCursor(m_Info)));
            BuildPointerLine();
            BuildDiagnostics();
        }

        // ------------------------------------------------------------------ diagnostics (hidden by default)

        RectTransform m_Diag;
        TMP_Text m_DiagText;
        bool m_DiagVisible;
        float m_DiagNext, m_Fps = 60f;
        string m_LastError = "-";

        public bool DiagnosticsVisible => m_DiagVisible;

        void BuildDiagnostics()
        {
            var canvas = CreateCanvas("RadLab Diagnostics", new Vector2(620f, 470f), panelScale);
            m_Diag = (RectTransform)canvas.transform;
            Img("Background", m_Diag, new Vector2(620f, 470f), Vector2.zero, m_Rounded, new Color(0.02f, 0.03f, 0.05f, 0.9f));
            m_DiagText = Text("Text", m_Diag, new Vector2(590f, 450f), Vector2.zero, 14.5f, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Color(0.75f, 1f, 0.85f));
            m_Diag.gameObject.SetActive(false);
        }

        public void ToggleDiagnostics()
        {
            m_DiagVisible = !m_DiagVisible;
            m_Diag.gameObject.SetActive(m_DiagVisible);
            m_DiagNext = 0f;
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                m_LastError = $"{System.DateTime.Now:HH:mm:ss} {type}: {(message.Length > 160 ? message.Substring(0, 160) : message)}";
        }

        void UpdateDiagnostics()
        {
            m_Fps = Mathf.Lerp(m_Fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            if (!m_DiagVisible) return;
            // Float just above the control panel.
            m_Diag.SetPositionAndRotation(m_Panel.position + Vector3.up * 0.23f, m_Panel.rotation);
            if (Time.unscaledTime < m_DiagNext) return;
            m_DiagNext = Time.unscaledTime + 0.5f;

            var sb = new System.Text.StringBuilder();
            var tr = app.Tracking;
            Transform cam = head.transform;
            sb.AppendLine($"<b>DIAGNÓSTICO</b>   FPS {m_Fps:0}   t={Time.time:0}s");
            sb.AppendLine($"XR activo={UnityEngine.XR.XRSettings.isDeviceActive}  disp='{UnityEngine.XR.XRSettings.loadedDeviceName}'  estéreo={UnityEngine.XR.XRSettings.stereoRenderingMode}");
            sb.AppendLine($"Textura ojo {UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight}  pantalla {Screen.width}x{Screen.height}  displays {Display.displays.Length}");
            if (tr != null)
            {
                sb.AppendLine($"Gafas {tr.DeviceName}  modo {tr.TrackingModeName}  posición(feature)={tr.PositionFeature}  posición(flag)={tr.HasPositionFlag}");
                sb.AppendLine($"Calidad {tr.Quality} {tr.ReasonKey}   desplazamiento máx {tr.MaxDisplacement:0.00} m");
                sb.AppendLine($"Cabeza XR ({tr.HeadPosition.x:0.00}, {tr.HeadPosition.y:0.00}, {tr.HeadPosition.z:0.00})");
            }
            sb.AppendLine($"Cámara pos ({cam.position.x:0.00}, {cam.position.y:0.00}, {cam.position.z:0.00})  rot ({cam.eulerAngles.x:0}, {cam.eulerAngles.y:0}, {cam.eulerAngles.z:0})");
            sb.Append("Cámaras activas: ");
            foreach (var c in Camera.allCameras) sb.Append($"[{c.name} ojo={c.stereoTargetEye} disp={c.targetDisplay} prof={c.depth}] ");
            sb.AppendLine();
            var ex = app.Exhibit;
            if (ex != null)
            {
                float dist = Vector3.Distance(cam.position, ex.JarCenterWorld);
                sb.AppendLine($"Frasco activo={ex.gameObject.activeInHierarchy}  estado={app.State}  dist={dist:0.00} m  escala {ex.DisplayScale:0}:1  giro={ex.Turntable}");
                sb.AppendLine($"Anclaje XREAL={app.Anchors?.UsingSpatialAnchor}  rechazado={app.Anchors?.AnchorRejected}  planos={app.Placement.DetectedHorizontalPlanes}");
                var e = ex.Emitter;
                if (e != null)
                {
                    foreach (RadiationKind k in new[] { RadiationKind.Alpha, RadiationKind.Beta, RadiationKind.Gamma })
                    {
                        var r = e.GetRenderer(k);
                        var mf = r != null ? r.GetComponent<MeshFilter>() : null;
                        var sh = r != null && r.sharedMaterial != null ? r.sharedMaterial.shader : null;
                        sb.AppendLine($"  {k}: render={(r != null && r.enabled)} intensidad={e.GetIntensity(k):0.00} vértices={(mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0)} shader={(sh != null ? sh.isSupported.ToString() : "null")}");
                    }
                    sb.AppendLine($"  _RadTime={Shader.GetGlobalFloat("_RadTime"):0.0}");
                }
            }
            sb.AppendLine($"Entrada: último botón {XrInput.LastButtonPath} (hace {(XrInput.LastButtonTime < 0 ? -1 : Time.unscaledTime - XrInput.LastButtonTime):0.0}s)  clics {XrInput.AcceptedClicks}");
            sb.AppendLine($"Tecla Android: {AndroidKeyBridge.LastKey}  puente={AndroidKeyBridge.Installed}");
            var cd = app.Compton;
            if (cd != null && cd.Active)
            {
                var ce = cd.Current;
                sb.AppendLine($"Compton #{cd.EventCount}: E0={ce.E0:0.0} θ={ce.thetaDeg:0}° E'={ce.E1:0.0} Te={ce.Te:0.0} keV  ángulo e={ce.electronAngleDeg:0}°");
            }
            sb.AppendLine($"Último error: {m_LastError}");
            m_DiagText.text = sb.ToString();
        }

        void OnEnable()
        {
            Application.logMessageReceived += OnLog;
            Localization.Changed += RefreshTexts;
            if (app != null) app.StateChanged += RefreshTexts;
        }

        void OnDisable()
        {
            Application.logMessageReceived -= OnLog;
            Localization.Changed -= RefreshTexts;
            if (app != null) app.StateChanged -= RefreshTexts;
        }

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            if (head == null) return;
            UpdateFollow();
            UpdateStatus();
            UpdateHint();
            UpdateDiagnostics();
            if (m_InfoVisible) UpdateInfoCard(false);
        }

        void UpdateFollow()
        {
            Transform cam = head.transform;
            Vector3 fwd = cam.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = cam.up; fwd.y = 0f;
            fwd.Normalize();
            // Peripheral (lower-left) placement so the panel never covers the exhibit in the line of sight.
            fwd = Quaternion.Euler(0f, -panelYawOffset, 0f) * fwd;
            Vector3 desired = cam.position + fwd * panelDistance + Vector3.down * panelDrop;

            if (!m_PanelPlaced)
            {
                m_Panel.position = desired;
                m_PanelPlaced = true;
            }
            Vector3 toPanel = m_Panel.position - cam.position;
            Vector3 flat = toPanel; flat.y = 0f;
            Vector3 headFwd = cam.forward; headFwd.y = 0f;
            float angle = headFwd.sqrMagnitude > 1e-4f ? Vector3.Angle(headFwd, flat) : 0f;
            float distErr = Mathf.Abs(flat.magnitude - panelDistance);
            float heightErr = Mathf.Abs(m_Panel.position.y - desired.y);
            // Never move while the user is pointing at it (or just did): it would run away from the cursor.
            bool userOnPanel = m_HoverHold > 0f;
            if (!userOnPanel && (angle > followAngle || distErr > 0.35f || heightErr > 0.3f)) m_Following = true;
            if (userOnPanel) m_Following = false;
            if (m_Following)
            {
                m_Panel.position = Vector3.Lerp(m_Panel.position, desired, 1f - Mathf.Exp(-Time.deltaTime * 5f));
                if (Vector3.Distance(m_Panel.position, desired) < 0.02f) m_Following = false;
            }
            Vector3 look = m_Panel.position - cam.position;
            if (look.sqrMagnitude > 1e-4f) m_Panel.rotation = Quaternion.LookRotation(look, Vector3.up);
        }

        void UpdateStatus()
        {
            var tr = app != null ? app.Tracking : null;
            var q = tr != null ? tr.Quality : TrackingQuality.NoXR;
            string label; Color c;
            switch (q)
            {
                case TrackingQuality.Tracking:
                    label = Localization.T("status.tracking");
                    if (app.State == AppState.Placed && app.Anchors != null && app.Anchors.UsingSpatialAnchor) label += Localization.T("status.anchor");
                    c = new Color(0.30f, 0.95f, 0.55f); break;
                case TrackingQuality.Limited:
                    label = Localization.T("status.limited") + ": " + Localization.T(tr.ReasonKey);
                    c = new Color(1f, 0.75f, 0.25f); break;
                case TrackingQuality.OrientationOnly:
                    label = Localization.T("status.3dof") + ": " + Localization.T(tr.ReasonKey);
                    c = new Color(1f, 0.42f, 0.35f); break;
                default:
                    label = Localization.T("status.noxr");
                    c = new Color(0.6f, 0.65f, 0.7f); break;
            }
            m_Status.text = label;
            m_MiniStatus.text = Time.time < m_ToastUntil ? m_Toast : label;
            m_Dot.color = c;
            m_MiniDot.color = c;
        }

        void UpdateHint()
        {
            if (app == null) return;
            string hint;
            var tr = app.Tracking;
            if (tr != null && tr.Quality == TrackingQuality.OrientationOnly && app.State == AppState.Placed) hint = Localization.T("hint.3dofturn");
            else if (app.State == AppState.Placed && app.Compton != null && app.Compton.Active) hint = Localization.T("hint.compton");
            else if (app.State == AppState.Placed)
                hint = app.Exhibit.IsDegraded ? Localization.T("hint.degraded") : Localization.T("hint.placed");
            else
            {
                var pl = app.Placement;
                if (!app.HasBeenPlaced && !pl.Active) hint = Localization.T("hint.scan");
                else if (pl.ManualMode) hint = Localization.T("hint.manual");
                else if (pl.Current.valid)
                    hint = Localization.T("hint.found", Localization.T(pl.Current.kind == SurfaceKind.Floor ? "kind.floor" : "kind.table"));
                else hint = Localization.T("hint.moving");
            }
            if (Time.time < m_ToastUntil)
            {
                m_Hint.text = m_Toast;
                m_Hint.color = kAccent;
            }
            else
            {
                m_Hint.text = hint;
                m_Hint.color = kSubtle;
            }

            bool placing = app.State == AppState.Placing && app.Placement.Active;
            m_RowPlacing.SetActive(placing);
            m_RowPlacedA.SetActive(!placing);
            m_HeightButtons.SetActive(placing && app.Placement.ManualMode);
        }

        string m_Toast;
        float m_ToastUntil;

        /// <summary>Shows a short feedback message in the panel (and the minimized pill) for a few seconds.</summary>
        public void ShowToast(string key, float seconds = 3f)
        {
            m_Toast = Localization.T(key);
            m_ToastUntil = Time.time + seconds;
        }

        // ------------------------------------------------------------------ actions

        void OnToggleMinimize()
        {
            m_Minimized = !m_Minimized;
            m_PanelFull.gameObject.SetActive(!m_Minimized);
            m_PanelMini.gameObject.SetActive(m_Minimized);
        }

        public void ToggleInfo()
        {
            m_InfoVisible = !m_InfoVisible;
            m_Info.gameObject.SetActive(m_InfoVisible);
            if (m_InfoVisible) UpdateInfoCard(true);
        }

        public void HideInfo()
        {
            m_InfoVisible = false;
            if (m_Info != null) m_Info.gameObject.SetActive(false);
        }

        Vector3 m_InfoAnchorOffset;

        void UpdateInfoCard(bool reposition)
        {
            if (app == null || app.Exhibit == null) return;
            var ex = app.Exhibit;
            Vector3 centre = ex.JarCenterWorld;
            if (reposition)
            {
                // Beside the jar, on the side that is to the user's right at the moment it opens.
                Vector3 right = head.transform.right; right.y = 0f; right.Normalize();
                m_InfoAnchorOffset = right * (ex.JarWorldRadius + 0.36f) + Vector3.up * 0.06f;
            }
            m_Info.position = centre + m_InfoAnchorOffset;
            Vector3 look = m_Info.position - head.transform.position; look.y = 0f;
            if (look.sqrMagnitude > 1e-4f) m_Info.rotation = Quaternion.LookRotation(look, Vector3.up);
        }

        void RefreshTexts()
        {
            foreach (var (text, key) in m_Localized) if (text != null) text.text = Localization.T(key);
            if (app == null) return;
            var pl = app.Placement;
            if (m_ManualLabel != null && pl != null) m_ManualLabel.text = Localization.T(pl.ManualMode ? "btn.auto" : "btn.manual");
            var ex = app.Exhibit;
            if (ex != null)
            {
                if (m_ScaleLabel != null) m_ScaleLabel.text = Localization.T("btn.scale", ex.DisplayScale.ToString("0"));
                if (m_InfoBody != null) m_InfoBody.text = Localization.T("info.body", ex.DisplayScale.ToString("0"));
                var e = ex.Emitter;
                if (e != null)
                {
                    StyleToggle(m_Alpha, kAlpha, e.IsKindEnabled(RadiationKind.Alpha));
                    StyleToggle(m_Beta, kBeta, e.IsKindEnabled(RadiationKind.Beta));
                    StyleToggle(m_Gamma, kGamma, e.IsKindEnabled(RadiationKind.Gamma));
                    var compton = app.Compton;
                    StyleToggle(m_ComptonButton, new Color(1f, 0.42f, 0.80f), compton != null && compton.Active);
                }
            }
            if (m_InfoVisible) UpdateInfoCard(false);
        }

        static void StyleToggle(Button b, Color typeColor, bool on)
        {
            if (b == null) return;
            var img = b.GetComponent<Image>();
            img.color = on ? new Color(typeColor.r * 0.55f, typeColor.g * 0.55f, typeColor.b * 0.55f, 0.95f) : kButton;
            var label = b.GetComponentInChildren<TMP_Text>();
            if (label != null) label.color = on ? Color.white : new Color(0.55f, 0.6f, 0.65f);
        }

        // ------------------------------------------------------------------ construction

        void BuildPanel()
        {
            // Minimal panel: status, one hint line, one row of buttons.
            var canvas = CreateCanvas("RadLab Control Panel", new Vector2(540f, 220f), panelScale);
            m_Panel = (RectTransform)canvas.transform;

            m_PanelFull = Rect("Full", m_Panel, new Vector2(540f, 220f), Vector2.zero);
            Img("Border", m_PanelFull, new Vector2(544f, 224f), Vector2.zero, m_Rounded, new Color(kAccent.r, kAccent.g, kAccent.b, 0.45f));
            Img("Background", m_PanelFull, new Vector2(540f, 220f), Vector2.zero, m_Rounded, new Color(0.03f, 0.05f, 0.07f, 0.86f));

            m_Dot = Img("StatusDot", m_PanelFull, new Vector2(16f, 16f), new Vector2(-246f, 86f), m_Circle, Color.gray);
            m_Status = Text("Status", m_PanelFull, new Vector2(380f, 34f), new Vector2(-38f, 86f), 18f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, kSubtle);
            Button("Minimize", m_PanelFull, new Vector2(42f, 36f), new Vector2(245f, 86f), null, OnToggleMinimize, kButton).GetComponentInChildren<TMP_Text>().text = "–";
            // Hidden diagnostics toggle: tap the status line.
            var diagToggle = Button("StatusDiagnostics", m_PanelFull, new Vector2(400f, 36f), new Vector2(-50f, 86f), null, ToggleDiagnostics, new Color(1f, 1f, 1f, 0f));
            diagToggle.GetComponentInChildren<TMP_Text>().text = "";
            diagToggle.transform.SetSiblingIndex(m_Status.transform.GetSiblingIndex());

            m_Title = Text("Title", m_PanelFull, new Vector2(510f, 34f), new Vector2(0f, 50f), 23f, FontStyles.Bold, TextAlignmentOptions.Center, kText);
            m_Localized.Add((m_Title, "title"));
            m_Hint = Text("Hint", m_PanelFull, new Vector2(510f, 54f), new Vector2(0f, 6f), 18.5f, FontStyles.Normal, TextAlignmentOptions.Center, kSubtle);

            // While moving the jar: drop it here (+ height buttons when no surface is detected).
            m_RowPlacing = Rect("RowPlacing", m_PanelFull, new Vector2(480f, 56f), new Vector2(0f, -66f)).gameObject;
            Button("Place", m_RowPlacing.transform, new Vector2(200f, 52f), new Vector2(-125f, 0f), "btn.place", () => app.ConfirmPlacement(), new Color(0.10f, 0.42f, 0.40f, 0.95f));
            m_HeightButtons = Rect("Height", m_RowPlacing.transform, new Vector2(240f, 52f), new Vector2(115f, 0f)).gameObject;
            Button("Up", m_HeightButtons.transform, new Vector2(112f, 52f), new Vector2(-58f, 0f), "btn.up", () => app.AdjustManualHeight(0.03f), kButton);
            Button("Down", m_HeightButtons.transform, new Vector2(112f, 52f), new Vector2(58f, 0f), "btn.down", () => app.AdjustManualHeight(-0.03f), kButton);

            // Normal use: move, radiation types, information.
            m_RowPlacedA = Rect("RowPlaced", m_PanelFull, new Vector2(480f, 56f), new Vector2(0f, -66f)).gameObject;
            Button("Move", m_RowPlacedA.transform, new Vector2(100f, 52f), new Vector2(-210f, 0f), "btn.move", () => app.Reposition(), new Color(0.10f, 0.42f, 0.40f, 0.95f));
            m_Alpha = Button("Alpha", m_RowPlacedA.transform, new Vector2(60f, 52f), new Vector2(-124f, 0f), null, () => app.ToggleRadiation(RadiationKind.Alpha), kButton);
            m_Alpha.GetComponentInChildren<TMP_Text>().text = "α";
            m_Beta = Button("Beta", m_RowPlacedA.transform, new Vector2(60f, 52f), new Vector2(-58f, 0f), null, () => app.ToggleRadiation(RadiationKind.Beta), kButton);
            m_Beta.GetComponentInChildren<TMP_Text>().text = "β";
            m_Gamma = Button("Gamma", m_RowPlacedA.transform, new Vector2(60f, 52f), new Vector2(8f, 0f), null, () => app.ToggleRadiation(RadiationKind.Gamma), kButton);
            m_Gamma.GetComponentInChildren<TMP_Text>().text = "γ";
            foreach (var b in new[] { m_Alpha, m_Beta, m_Gamma }) b.GetComponentInChildren<TMP_Text>().fontSizeMax = 30f;
            m_ComptonButton = Button("Compton", m_RowPlacedA.transform, new Vector2(110f, 52f), new Vector2(99f, 0f), "btn.compton", () => app.ToggleCompton(), kButton);
            Button("Info", m_RowPlacedA.transform, new Vector2(100f, 52f), new Vector2(210f, 0f), "btn.info", ToggleInfo, kButton);

            // Minimized pill
            m_PanelMini = Rect("Mini", m_Panel, new Vector2(330f, 52f), new Vector2(0f, -70f));
            Img("Border", m_PanelMini, new Vector2(334f, 56f), Vector2.zero, m_Rounded, new Color(kAccent.r, kAccent.g, kAccent.b, 0.45f));
            Img("Background", m_PanelMini, new Vector2(330f, 52f), Vector2.zero, m_Rounded, new Color(0.03f, 0.05f, 0.07f, 0.86f));
            m_MiniDot = Img("Dot", m_PanelMini, new Vector2(14f, 14f), new Vector2(-148f, 0f), m_Circle, Color.gray);
            m_MiniStatus = Text("Status", m_PanelMini, new Vector2(200f, 44f), new Vector2(-30f, 0f), 15f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, kSubtle);
            Button("Expand", m_PanelMini, new Vector2(84f, 40f), new Vector2(115f, 0f), "btn.menu", OnToggleMinimize, kButton);
            m_PanelMini.gameObject.SetActive(false);
        }

        void BuildInfoCard()
        {
            var canvas = CreateCanvas("RadLab Info Card", new Vector2(560f, 660f), infoScale);
            m_Info = (RectTransform)canvas.transform;
            Img("Border", m_Info, new Vector2(564f, 664f), Vector2.zero, m_Rounded, new Color(kAccent.r, kAccent.g, kAccent.b, 0.4f));
            Img("Background", m_Info, new Vector2(560f, 660f), Vector2.zero, m_Rounded, new Color(0.03f, 0.05f, 0.07f, 0.88f));
            var title = Text("Title", m_Info, new Vector2(500f, 44f), new Vector2(0f, 290f), 27f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, kText);
            m_Localized.Add((title, "info.title"));
            m_InfoBody = Text("Body", m_Info, new Vector2(510f, 540f), new Vector2(0f, -10f), 18.5f, FontStyles.Normal, TextAlignmentOptions.TopLeft, kText);
            Button("Close", m_Info, new Vector2(110f, 44f), new Vector2(205f, 290f), "btn.close", HideInfo, kButton);
            m_Info.gameObject.SetActive(false);
        }

        Canvas CreateCanvas(string name, Vector2 size, float scale)
        {
            // No GraphicRaycaster on purpose: LabUI's own pointer handles clicks (see class summary).
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            canvas.sortingOrder = 10;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * scale;
            return canvas;
        }

        static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        static Image Img(string name, Transform parent, Vector2 size, Vector2 pos, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent, size, pos);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        TMP_Text Text(string name, Transform parent, Vector2 size, Vector2 pos, float fontSize, FontStyles style, TextAlignmentOptions align, Color color)
        {
            var rt = Rect(name, parent, size, pos);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        Button Button(string name, Transform parent, Vector2 size, Vector2 pos, string key, UnityAction onClick, Color color)
        {
            var img = Img(name, parent, size, pos, m_Rounded, color);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.75f, 1f, 0.97f);
            colors.pressedColor = new Color(0.55f, 0.85f, 0.82f);
            colors.selectedColor = Color.white;
            colors.colorMultiplier = 1.6f;
            colors.fadeDuration = 0.08f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(onClick);
            m_Buttons.Add(b);
            var label = Text("Label", img.transform, size - new Vector2(8f, 4f), Vector2.zero, 19f, FontStyles.Bold, TextAlignmentOptions.Center, kText);
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = 20f;
            if (!string.IsNullOrEmpty(key)) m_Localized.Add((label, key));
            return b;
        }

        /// <summary>Anti-aliased rounded-rectangle sprite for 9-slicing (generated, no texture asset needed).</summary>
        static Sprite MakeSprite(int size, int radius, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        public void EditorConfigure(RadLabApp a, Camera h, TMP_FontAsset f)
        {
            app = a; head = h; font = f;
        }
    }
}
