using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace RadiationLab
{
    /// <summary>
    /// Discreet world-space interface for XREAL glasses, built at runtime with uGUI + TextMeshPro:
    ///  - a compact control panel that lazily follows the user's gaze, below eye level, and can be minimized;
    ///  - an information card that appears next to the exhibit (world-locked, turns only to stay readable).
    /// Buttons are operated with the XREAL controller ray (XR Interaction Toolkit UI module).
    /// </summary>
    public class LabUI : MonoBehaviour
    {
        [SerializeField] RadLabApp app;
        [SerializeField] Camera head;
        [SerializeField] TMP_FontAsset font;

        [Header("Panel placement")]
        [SerializeField] float panelDistance = 0.78f;
        [SerializeField] float panelDrop = 0.24f;
        [Tooltip("Horizontal offset of the panel to the left of the view direction (degrees).")]
        [SerializeField] float panelYawOffset = 25f;
        [SerializeField] float followAngle = 22f;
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
        Button m_Alpha, m_Beta, m_Gamma;
        TMP_Text m_ManualLabel, m_ScaleLabel;
        RectTransform m_Info;
        TMP_Text m_InfoBody;
        bool m_Minimized, m_InfoVisible, m_Following, m_PanelPlaced;
        readonly List<(TMP_Text text, string key)> m_Localized = new List<(TMP_Text, string)>();

        public bool InfoVisible => m_InfoVisible;
        public RectTransform PanelTransform => m_Panel;

        void Awake()
        {
            if (app == null) app = FindObjectOfType<RadLabApp>();
            if (head == null) head = Camera.main;
            if (font == null) font = TMP_Settings.defaultFontAsset;
            m_Rounded = MakeSprite(64, 22, 24);
            m_Circle = MakeSprite(64, 32, 31);
            BuildPanel();
            BuildInfoCard();
        }

        void OnEnable()
        {
            Localization.Changed += RefreshTexts;
            if (app != null) app.StateChanged += RefreshTexts;
        }

        void OnDisable()
        {
            Localization.Changed -= RefreshTexts;
            if (app != null) app.StateChanged -= RefreshTexts;
        }

        void Start() => RefreshTexts();

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            if (head == null) return;
            UpdateFollow();
            UpdateStatus();
            UpdateHint();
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
            float angle = Vector3.Angle(fwd, flat);
            float distErr = Mathf.Abs(flat.magnitude - panelDistance);
            float heightErr = Mathf.Abs(m_Panel.position.y - desired.y);
            if (angle > followAngle || distErr > 0.3f || heightErr > 0.25f) m_Following = true;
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
            m_MiniStatus.text = label;
            m_Dot.color = c;
            m_MiniDot.color = c;
        }

        void UpdateHint()
        {
            if (app == null) return;
            string hint;
            var tr = app.Tracking;
            if (tr != null && tr.Quality == TrackingQuality.OrientationOnly) hint = Localization.T("hint.3dof");
            else if (app.State == AppState.Placed)
                hint = app.Exhibit.IsDegraded ? Localization.T("hint.degraded") : Localization.T("hint.placed");
            else
            {
                var pl = app.Placement;
                if (pl.ManualMode) hint = Localization.T("hint.manual");
                else if (pl.Current.valid)
                    hint = Localization.T("hint.found", Localization.T(pl.Current.kind == SurfaceKind.Floor ? "kind.floor" : "kind.table"));
                else if (pl.SecondsWithoutSurface > 8f) hint = Localization.T("hint.noplanes");
                else hint = Localization.T("hint.scan");
            }
            m_Hint.text = hint;

            bool placing = app.State == AppState.Placing;
            m_RowPlacing.SetActive(placing);
            m_RowPlacedA.SetActive(!placing);
            m_RowPlacedB.SetActive(!placing);
            m_HeightButtons.SetActive(placing && app.Placement.ManualMode);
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
            var canvas = CreateCanvas("RadLab Control Panel", new Vector2(500f, 270f), panelScale);
            m_Panel = (RectTransform)canvas.transform;

            // Full panel
            m_PanelFull = Rect("Full", m_Panel, new Vector2(500f, 270f), Vector2.zero);
            Img("Border", m_PanelFull, new Vector2(504f, 274f), Vector2.zero, m_Rounded, new Color(kAccent.r, kAccent.g, kAccent.b, 0.45f));
            Img("Background", m_PanelFull, new Vector2(500f, 270f), Vector2.zero, m_Rounded, new Color(0.03f, 0.05f, 0.07f, 0.86f));

            m_Dot = Img("StatusDot", m_PanelFull, new Vector2(16f, 16f), new Vector2(-226f, 110f), m_Circle, Color.gray);
            m_Status = Text("Status", m_PanelFull, new Vector2(320f, 34f), new Vector2(-48f, 110f), 19f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, kSubtle);
            Button("Lang", m_PanelFull, new Vector2(64f, 36f), new Vector2(170f, 110f), "btn.lang", Localization.Toggle, kButton);
            Button("Minimize", m_PanelFull, new Vector2(42f, 36f), new Vector2(225f, 110f), null, OnToggleMinimize, kButton).GetComponentInChildren<TMP_Text>().text = "–";

            m_Title = Text("Title", m_PanelFull, new Vector2(470f, 36f), new Vector2(0f, 70f), 24f, FontStyles.Bold, TextAlignmentOptions.Center, kText);
            m_Localized.Add((m_Title, "title"));
            m_Hint = Text("Hint", m_PanelFull, new Vector2(470f, 60f), new Vector2(0f, 24f), 18.5f, FontStyles.Normal, TextAlignmentOptions.Center, kSubtle);

            // Placing row
            m_RowPlacing = Rect("RowPlacing", m_PanelFull, new Vector2(480f, 50f), new Vector2(0f, -42f)).gameObject;
            Button("Place", m_RowPlacing.transform, new Vector2(150f, 48f), new Vector2(-160f, 0f), "btn.place", () => app.ConfirmPlacement(), new Color(0.10f, 0.42f, 0.40f, 0.95f));
            m_ManualLabel = Button("Manual", m_RowPlacing.transform, new Vector2(150f, 48f), new Vector2(0f, 0f), null, () => app.ToggleManualMode(), kButton).GetComponentInChildren<TMP_Text>();
            m_HeightButtons = Rect("Height", m_RowPlacing.transform, new Vector2(170f, 48f), new Vector2(160f, 0f)).gameObject;
            Button("Up", m_HeightButtons.transform, new Vector2(80f, 48f), new Vector2(-43f, 0f), "btn.up", () => app.AdjustManualHeight(0.03f), kButton);
            Button("Down", m_HeightButtons.transform, new Vector2(80f, 48f), new Vector2(43f, 0f), "btn.down", () => app.AdjustManualHeight(-0.03f), kButton);

            // Placed rows
            m_RowPlacedA = Rect("RowPlacedA", m_PanelFull, new Vector2(480f, 50f), new Vector2(0f, -42f)).gameObject;
            m_Alpha = Button("Alpha", m_RowPlacedA.transform, new Vector2(72f, 48f), new Vector2(-170f, 0f), null, () => app.ToggleRadiation(RadiationKind.Alpha), kButton);
            m_Alpha.GetComponentInChildren<TMP_Text>().text = "α";
            m_Beta = Button("Beta", m_RowPlacedA.transform, new Vector2(72f, 48f), new Vector2(-90f, 0f), null, () => app.ToggleRadiation(RadiationKind.Beta), kButton);
            m_Beta.GetComponentInChildren<TMP_Text>().text = "β";
            m_Gamma = Button("Gamma", m_RowPlacedA.transform, new Vector2(72f, 48f), new Vector2(-10f, 0f), null, () => app.ToggleRadiation(RadiationKind.Gamma), kButton);
            m_Gamma.GetComponentInChildren<TMP_Text>().text = "γ";
            foreach (var b in new[] { m_Alpha, m_Beta, m_Gamma }) b.GetComponentInChildren<TMP_Text>().fontSize = 28f;
            m_ScaleLabel = Button("Scale", m_RowPlacedA.transform, new Vector2(160f, 48f), new Vector2(130f, 0f), null, () => app.CycleScale(), kButton).GetComponentInChildren<TMP_Text>();

            m_RowPlacedB = Rect("RowPlacedB", m_PanelFull, new Vector2(480f, 50f), new Vector2(0f, -98f)).gameObject;
            Button("Reposition", m_RowPlacedB.transform, new Vector2(148f, 48f), new Vector2(-158f, 0f), "btn.reposition", () => app.Reposition(), kButton);
            Button("Info", m_RowPlacedB.transform, new Vector2(148f, 48f), new Vector2(0f, 0f), "btn.info", ToggleInfo, kButton);
            Button("Reset", m_RowPlacedB.transform, new Vector2(148f, 48f), new Vector2(158f, 0f), "btn.reset", () => { HideInfo(); app.ResetExperience(); }, kButton);

            // Minimized pill
            m_PanelMini = Rect("Mini", m_Panel, new Vector2(330f, 52f), new Vector2(0f, -100f));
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
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(TrackedDeviceGraphicRaycaster));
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
