using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Camara Compton AR — demo para profesor
/// XREAL SDK v2.x (XR Interaction / XROrigin)
///
/// La escena completa flota frente al usuario como una maqueta:
///   - centrada en Z=2.5m (a 2.5m frente al usuario)
///   - elevada a Y=1.4m (altura de ojos)
///   - el usuario la ve desde afuera, como en el script original de PC
///   - puede caminar alrededor 360 grados
///
/// Escala reducida x0.4 respecto al original para que quepa en el campo visual.
/// </summary>
public class ComptonReconstruccionAR : MonoBehaviour
{
    // ============================================================ PARAMETROS
    [Header("Fuente gamma (Cs-137)")]
    public float e0keV = 662f;

    [Header("Simulacion")]
    public float eventsPerSecond = 4f;
    public int   maxEvents       = 200;
    public int   conesShown      = 60;

    [Header("Ruido del detector")]
    public float energyRes = 0.02f;
    public float posNoise  = 0.02f;

    [Header("Particulas de radiacion")]
    public int   particleCount = 70;
    public float particleSpeed = 0.4f;
    public float particleLife  = 1.6f;

    // ============================================================ ESCENA
    // Todo el experimento flota en este punto del mundo AR
    // Ajusta sceneCenter si necesitas moverlo
    static readonly Vector3 sceneCenter = new Vector3(0f, 1.4f, 2.5f);
    const float SCALE = 0.38f; // escala respecto al original

    // Posicion de la fuente RELATIVA al centro de la escena (igual que original)
    static readonly Vector3 sourcePosLocal = new Vector3(1.2f, 3.2f, 1.4f);

    // Detectores (coordenadas locales, igual que original)
    const float scY    =  0f;    const float scHalf  = 1f;
    const float abY    = -1.5f;  const float abHalf  = 1.5f;

    // ============================================================ CONSTANTES FISICAS
    const float ME = 511f;

    // ============================================================ GRILLA
    const int N = 22;
    readonly Vector3 gMinLocal = new Vector3(-3f,  0.6f, -1.5f);
    readonly Vector3 gMaxLocal = new Vector3( 3f,  5f,    4.5f);
    Vector3[] centers;
    float[]   score;
    float bestScore = -1f;
    int   bestIdx   = -1;

    // ============================================================ ESTADO
    Vector3 sourcePos; // posicion MUNDIAL calculada en Start
    Material   lineMat;
    Material   glowMat;
    Transform  sourceObj, estimateObj, hit1Obj, hit2Obj;
    LineRenderer[] conePool;
    LineRenderer   lrMeasured, lrTrue;
    int nextSlot = 0;

    int   events = 0;
    float timer  = 0f;
    bool  paused     = false;
    bool  showSource = false;
    float lastThetaDeg = 0f, lastE1 = 0f, lastE2 = 0f;

    // ============================================================ PARTICULAS
    struct Particle { public Transform tr; public Vector3 dir; public float age; }
    Particle[] particles;

    // ============================================================ UI
    GameObject uiPanel;
    Text txtEvents, txtLastEvent, txtEstimate;

    // ============================================================ START
    void Start()
    {
        // shader seguro URP
        Shader shUnlit = Shader.Find("Universal Render Pipeline/Unlit")
                      ?? Shader.Find("Unlit/Color")
                      ?? Shader.Find("Sprites/Default");
        lineMat = new Material(shUnlit);
        glowMat = new Material(shUnlit);

        // posicion mundial de la fuente
        sourcePos = sceneCenter + sourcePosLocal * SCALE;

        BuildDetectors();
        BuildSourceCube();
        BuildReferenceObjects();
        BuildLines();
        BuildParticles();
        BuildGrid();
        SetupUI();
        ResetAll();
    }

    // ============================================================ ESCENA
    // convierte coordenada local del experimento a posicion mundial AR
    Vector3 W(Vector3 local) => sceneCenter + local * SCALE;
    Vector3 W(float x, float y, float z) => W(new Vector3(x, y, z));

    void BuildDetectors()
    {
        // plano dispersor — azul semitransparente
        MakeBox("Dispersor",
            W(0f, scY, 0f),
            new Vector3(scHalf * 2f, 0.05f, scHalf * 2f) * SCALE,
            new Color(0.25f, 0.6f, 1f, 0.75f));

        // plano absorbedor — naranja semitransparente
        MakeBox("Absorbedor",
            W(0f, abY, 0f),
            new Vector3(abHalf * 2f, 0.08f, abHalf * 2f) * SCALE,
            new Color(1f, 0.42f, 0.1f, 0.75f));

        // etiquetas pegadas a cada detector
        FloatLabel("DISPERSOR",  W(-scHalf, scY + 0.18f, -scHalf), new Color(0.5f, 0.8f, 1f));
        FloatLabel("ABSORBEDOR", W(-abHalf, abY + 0.18f, -abHalf), new Color(1f, 0.65f, 0.25f));
    }

    void BuildSourceCube()
    {
        // cubo que representa la fuente radiactiva (amarillo brillante)
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "FuenteCubo";
        go.transform.position   = sourcePos;
        go.transform.localScale = Vector3.one * 0.18f; // cubo pequeno visible
        Destroy(go.GetComponent<Collider>());
        var rend = go.GetComponent<Renderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (sh != null) rend.material = new Material(sh);
        rend.material.color = new Color(1f, 0.88f, 0.1f);

        // segundo cubo mas grande transparente — efecto "aura" de radiacion
        var aura = GameObject.CreatePrimitive(PrimitiveType.Cube);
        aura.name = "FuenteAura";
        aura.transform.position   = sourcePos;
        aura.transform.localScale = Vector3.one * 0.30f;
        Destroy(aura.GetComponent<Collider>());
        var ar = aura.GetComponent<Renderer>();
        ar.material = new Material(glowMat);
        ar.material.color = new Color(1f, 0.7f, 0f, 0.18f);
    }

    void BuildReferenceObjects()
    {
        // esfera verde = estimacion de la fuente
        estimateObj = MakeSphere("Estimacion",    Vector3.zero,
                                 0.13f * SCALE, new Color(0.1f, 1f, 0.3f));
        // esfera amarilla = fuente real (oculta al inicio)
        sourceObj   = MakeSphere("Fuente real",   sourcePos,
                                 0.11f * SCALE, new Color(1f, 0.95f, 0.2f));
        // puntos de interaccion
        hit1Obj = MakeSphere("Hit1", Vector3.zero, 0.07f * SCALE, Color.white);
        hit2Obj = MakeSphere("Hit2", Vector3.zero, 0.07f * SCALE, Color.cyan);
    }

    void BuildLines()
    {
        lrMeasured = MakeLine("FotonDisp",    new Color(1f, 0.55f, 0.1f), 2, 0.012f);
        lrTrue     = MakeLine("FotonReal",    Color.yellow,                2, 0.009f);

        conePool = new LineRenderer[conesShown];
        for (int i = 0; i < conesShown; i++)
        {
            conePool[i] = MakeLine("Cono" + i,
                new Color(0.05f, 0.9f, 1f, 0.14f), 41, 0.007f);
            conePool[i].enabled = false;
        }
    }

    void BuildParticles()
    {
        particles = new Particle[particleCount];
        for (int i = 0; i < particleCount; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "P" + i;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().material = new Material(glowMat);
            go.transform.localScale = Vector3.one * 0.025f;
            particles[i] = new Particle
            {
                tr  = go.transform,
                dir = Random.onUnitSphere,
                age = Random.value * particleLife
            };
            TickParticle(ref particles[i]);
        }
    }

    void BuildGrid()
    {
        centers = new Vector3[N * N * N];
        score   = new float  [N * N * N];
        int k = 0;
        for (int ix = 0; ix < N; ix++)
            for (int iy = 0; iy < N; iy++)
                for (int iz = 0; iz < N; iz++)
                    centers[k++] = W(
                        Mathf.Lerp(gMinLocal.x, gMaxLocal.x, (ix + 0.5f) / N),
                        Mathf.Lerp(gMinLocal.y, gMaxLocal.y, (iy + 0.5f) / N),
                        Mathf.Lerp(gMinLocal.z, gMaxLocal.z, (iz + 0.5f) / N));
    }

    // ============================================================ UPDATE
    void Update()
    {
        if (!paused && events < maxEvents)
        {
            timer += Time.deltaTime;
            float step = 1f / Mathf.Max(0.1f, eventsPerSecond);
            while (timer >= step && events < maxEvents)
            { timer -= step; EmitEvent(); }
        }

        sourceObj.position = sourcePos;
        sourceObj.gameObject.SetActive(showSource);
        lrTrue.enabled = showSource && events > 0;
        estimateObj.gameObject.SetActive(bestIdx >= 0);
        if (bestIdx >= 0) estimateObj.position = centers[bestIdx];

        // particulas
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].age += Time.deltaTime;
            if (particles[i].age >= particleLife)
            { particles[i].dir = Random.onUnitSphere; particles[i].age = 0f; }
            TickParticle(ref particles[i]);
        }

        // panel UI siempre mira al usuario (billboard)
        if (uiPanel != null)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 d = cam.transform.position - uiPanel.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.001f)
                    uiPanel.transform.rotation = Quaternion.LookRotation(-d);
            }
        }

        UpdateUI();
    }

    void TickParticle(ref Particle p)
    {
        float t     = p.age / particleLife;
        float reach = particleSpeed * particleLife * SCALE;
        p.tr.position = sourcePos + p.dir * (t * reach);
        float alpha = Mathf.Clamp01(1f - t * t) * 0.9f;
        p.tr.GetComponent<Renderer>().material.color =
            new Color(1f, Mathf.Lerp(0.2f, 0.9f, 1f - t), 0.05f, alpha);
        p.tr.localScale = Vector3.one * Mathf.Lerp(0.025f, 0.006f, t);
    }

    // ============================================================ UI BILLBOARD
    void SetupUI()
    {
        // panel flotante a la derecha de la escena, a altura de ojos
        uiPanel = new GameObject("ComptonUI");
        var canvas = uiPanel.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        uiPanel.AddComponent<CanvasScaler>();
        uiPanel.AddComponent<GraphicRaycaster>();
        uiPanel.transform.position   = sceneCenter + new Vector3(1.6f, 0.3f, 0f);
        uiPanel.transform.localScale = Vector3.one * 0.003f;

        var rt = uiPanel.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(580f, 260f);

        // fondo oscuro
        var bg = new GameObject("BG");
        bg.transform.SetParent(uiPanel.transform, false);
        bg.AddComponent<Image>().color = new Color(0f, 0f, 0.08f, 0.7f);
        var brt = bg.GetComponent<RectTransform>();
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
        brt.offsetMin = brt.offsetMax = Vector2.zero;

        // titulo
        MakeUIText("Titulo", new Vector2(0, 100), 23, Color.cyan, true).text =
            "Camara Compton — Efecto Compton AR";

        // datos
        txtEvents    = MakeUIText("Ev",   new Vector2(0,  60), 20, Color.white, false);
        txtLastEvent = MakeUIText("Last", new Vector2(0,  22), 18,
                           new Color(1f, 0.78f, 0.2f), false);
        txtEstimate  = MakeUIText("Est",  new Vector2(0, -16), 18,
                           new Color(0.3f, 1f, 0.45f), false);

        // leyenda
        MakeUIText("L1", new Vector2(0, -52), 15, new Color(0.5f, 0.78f, 1f), false).text =
            "Azul=dispersor  |  Naranja=absorbedor  |  Cyan=conos";
        MakeUIText("L2", new Vector2(0, -76), 15, new Color(0.5f, 1f, 0.5f), false).text =
            "Verde=estimacion fuente  |  Amarillo=fuente real";

        // botones
        MakeUIButton("Pausa / Play",    new Vector2(-145f, -115f), TogglePause);
        MakeUIButton("Reiniciar",       new Vector2(   0f, -115f), ResetAll);
        MakeUIButton("Nueva fuente",    new Vector2( 145f, -115f), NewSource);
        MakeUIButton("Ver fuente real", new Vector2(   0f, -150f), ToggleSource);
    }

    Text MakeUIText(string name, Vector2 pos, int size, Color col, bool bold)
    {
        var go = new GameObject(name);
        go.transform.SetParent(uiPanel.transform, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(560f, 32f);
        var t = go.AddComponent<Text>();
        t.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize  = size;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.color     = col;
        t.alignment = TextAnchor.MiddleCenter;
        t.text      = "";
        return t;
    }

    void MakeUIButton(string label, Vector2 pos, UnityEngine.Events.UnityAction cb)
    {
        var go = new GameObject("B_" + label);
        go.transform.SetParent(uiPanel.transform, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(138f, 28f);
        go.AddComponent<Image>().color = new Color(0.1f, 0.12f, 0.35f, 0.92f);
        go.AddComponent<Button>().onClick.AddListener(cb);
        var tgo = new GameObject("L");
        tgo.transform.SetParent(go.transform, false);
        var trt = tgo.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
        var txt = tgo.AddComponent<Text>();
        txt.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.fontSize  = 14; txt.color = Color.white;
        txt.alignment = TextAnchor.MiddleCenter; txt.text = label;
    }

    void UpdateUI()
    {
        if (txtEvents != null)
            txtEvents.text = $"Eventos: {events} / {maxEvents}" +
                             (paused ? "  [PAUSA]" : "");
        if (txtLastEvent != null && lastE1 > 0f)
            txtLastEvent.text =
                $"E1={lastE1:F0} keV   E2={lastE2:F0} keV   θ={lastThetaDeg:F1}°";
        if (txtEstimate != null && bestIdx >= 0)
        {
            Vector3 e = centers[bestIdx];
            string dist = showSource
                ? $"   Δ={Vector3.Distance(e, sourcePos):F2}m"
                : "";
            txtEstimate.text = $"Estimada: ({e.x:F2}, {e.y:F2}, {e.z:F2}){dist}";
        }
    }

    // ============================================================ ETIQUETA 3D
    void FloatLabel(string text, Vector3 worldPos, Color color)
    {
        var go     = new GameObject("Lbl_" + text);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode   = RenderMode.WorldSpace;
        go.transform.position   = worldPos;
        go.transform.localScale = Vector3.one * 0.0018f;
        go.GetComponent<RectTransform>().sizeDelta = new Vector2(340f, 44f);
        var tgo = new GameObject("T");
        tgo.transform.SetParent(go.transform, false);
        var trt = tgo.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
        var txt = tgo.AddComponent<Text>();
        txt.font      = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.fontSize  = 30; txt.fontStyle = FontStyle.Bold;
        txt.color     = color; txt.alignment = TextAnchor.MiddleLeft;
        txt.text      = text;
    }

    // ============================================================ BOTONES
    public void TogglePause()  => paused = !paused;
    public void ToggleSource() => showSource = !showSource;

    public void NewSource()
    {
        // nueva fuente dentro del volumen del experimento
        Vector3 newLocal = new Vector3(
            Random.Range(-1.8f, 1.8f),
            Random.Range( 1.5f, 4.0f),
            Random.Range( 0.0f, 3.0f));
        sourcePos = W(newLocal);
        ResetAll();
    }

    public void ResetAll()
    {
        events = 0; timer = 0f; nextSlot = 0;
        bestScore = -1f; bestIdx = -1;
        if (score    != null) System.Array.Clear(score, 0, score.Length);
        if (conePool != null) foreach (var lr in conePool) lr.enabled = false;
        if (lrMeasured  != null) lrMeasured.enabled = false;
        if (hit1Obj     != null) hit1Obj.gameObject.SetActive(false);
        if (hit2Obj     != null) hit2Obj.gameObject.SetActive(false);
        if (txtEstimate  != null) txtEstimate.text  = "";
        if (txtLastEvent != null) txtLastEvent.text = "";
    }

    // ============================================================ FISICA COMPTON
    void EmitEvent()
    {
        Vector3 dispersorWorld  = W(0f, scY,  0f);
        Vector3 absorbedorWorld = W(0f, abY,  0f);
        float   scHalfW = scHalf  * SCALE;
        float   abHalfW = abHalf  * SCALE;
        float   scYW    = dispersorWorld.y;
        float   abYW    = absorbedorWorld.y;

        for (int tries = 0; tries < 80; tries++)
        {
            Vector3 P1 = dispersorWorld + new Vector3(
                Random.Range(-scHalfW, scHalfW), 0f,
                Random.Range(-scHalfW, scHalfW));
            Vector3 vin = (P1 - sourcePos).normalized;

            float   theta = Random.Range(25f, 75f) * Mathf.Deg2Rad;
            float   phi   = Random.Range(0f, 2f * Mathf.PI);
            Vector3 refV  = Mathf.Abs(vin.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u     = Vector3.Cross(vin, refV).normalized;
            Vector3 w     = Vector3.Cross(vin, u);
            Vector3 vout  = vin * Mathf.Cos(theta)
                          + (u * Mathf.Cos(phi) + w * Mathf.Sin(phi)) * Mathf.Sin(theta);
            if (vout.y > -0.1f) continue;

            float   t2 = (abYW - P1.y) / vout.y;
            Vector3 P2 = P1 + vout * t2;
            if (Mathf.Abs(P2.x - absorbedorWorld.x) > abHalfW) continue;
            if (Mathf.Abs(P2.z - absorbedorWorld.z) > abHalfW) continue;

            float cosT = Mathf.Clamp(Vector3.Dot(vin, vout), -1f, 1f);
            float e2   = e0keV / (1f + (e0keV / ME) * (1f - cosT));
            float e1   = e0keV - e2;
            float e1m  = e1 * (1f + energyRes * Gauss());
            float e2m  = e2 * (1f + energyRes * Gauss());
            if (e1m <= 1f || e2m <= 1f) continue;

            Vector3 P1m    = P1 + new Vector3(Gauss(), 0f, Gauss()) * posNoise * SCALE;
            Vector3 P2m    = P2 + new Vector3(Gauss(), 0f, Gauss()) * posNoise * SCALE;
            float   cosRec = 1f - ME * (1f / e2m - 1f / (e1m + e2m));
            if (cosRec < -1f || cosRec > 1f) continue;
            float thRec = Mathf.Acos(cosRec);

            Vector3 axis = (P1m - P2m).normalized;

            DrawCone(conePool[nextSlot % conesShown], P1m, axis, thRec);
            nextSlot++;
            AddToGrid(P1m, axis, thRec);
            events++;

            lrMeasured.enabled = true;
            lrMeasured.SetPosition(0, P1m); lrMeasured.SetPosition(1, P2m);
            lrTrue.SetPosition(0, sourcePos); lrTrue.SetPosition(1, P1);
            hit1Obj.gameObject.SetActive(true); hit1Obj.position = P1m;
            hit2Obj.gameObject.SetActive(true); hit2Obj.position = P2m;
            lastThetaDeg = thRec * Mathf.Rad2Deg;
            lastE1 = e1m; lastE2 = e2m;
            return;
        }
    }

    void DrawCone(LineRenderer lr, Vector3 apex, Vector3 axis, float th)
    {
        const int ring = 24;
        float len = 3.5f * SCALE;
        Quaternion rot = Quaternion.FromToRotation(Vector3.forward, axis);
        Vector3 a = rot * Vector3.right, b = rot * Vector3.up;
        var pts = new Vector3[ring + 1];
        for (int i = 0; i <= ring; i++)
        {
            float   p   = (i % ring) * 2f * Mathf.PI / ring;
            Vector3 dir = axis * Mathf.Cos(th)
                        + (a * Mathf.Cos(p) + b * Mathf.Sin(p)) * Mathf.Sin(th);
            pts[i] = apex + dir * len;
        }
        lr.positionCount = 41; int k = 0;
        for (int i = 0; i <= ring; i++) lr.SetPosition(k++, pts[i]);
        for (int s = 0; s < 8; s++)
        { lr.SetPosition(k++, apex); lr.SetPosition(k++, pts[s * 3]); }
        lr.enabled = true;
    }

    void AddToGrid(Vector3 apex, Vector3 axis, float th)
    {
        float sig = 4f * Mathf.Deg2Rad;
        float inv = 1f / (2f * sig * sig);
        for (int i = 0; i < centers.Length; i++)
        {
            Vector3 d = centers[i] - apex; float dist = d.magnitude;
            if (dist < 1e-4f) continue;
            float cosA = Mathf.Clamp(Vector3.Dot(d, axis) / dist, -1f, 1f);
            float diff = Mathf.Acos(cosA) - th;
            score[i] += Mathf.Exp(-diff * diff * inv);
            if (score[i] > bestScore) { bestScore = score[i]; bestIdx = i; }
        }
    }

    float Gauss()
    {
        float u1 = 1f - Random.value, u2 = Random.value;
        return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
    }

    // ============================================================ HELPERS
    void MakeBox(string n, Vector3 pos, Vector3 scale, Color c)
    {
        var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
        o.name = n; o.transform.position = pos; o.transform.localScale = scale;
        Destroy(o.GetComponent<Collider>());
        var rend = o.GetComponent<Renderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (sh != null) rend.material = new Material(sh);
        rend.material.color = c;
    }

    Transform MakeSphere(string n, Vector3 pos, float size, Color c)
    {
        var o = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        o.name = n; o.transform.position = pos;
        o.transform.localScale = Vector3.one * size;
        Destroy(o.GetComponent<Collider>());
        var rend = o.GetComponent<Renderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (sh != null) rend.material = new Material(sh);
        rend.material.color = c;
        return o.transform;
    }

    LineRenderer MakeLine(string n, Color c, int points, float width)
    {
        var o = new GameObject(n); o.transform.SetParent(transform);
        var lr = o.AddComponent<LineRenderer>();
        lr.material = lineMat; lr.useWorldSpace = true;
        lr.positionCount = points; lr.startWidth = lr.endWidth = width;
        lr.startColor = lr.endColor = c; return lr;
    }
}
