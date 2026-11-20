using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

// =====================================================================================
//  TutorialController — the guided tour, started by the TUTORIAL button on the intro screen.
//
//  It runs inside the real simulator scene ("tour mode"), so what you see is always what the
//  simulator really looks like:
//    * the recording is paused at a moment where everything is deployed
//    * a second camera takes a live "screenshot" of the scene and shows it on a big screen
//      in front of you; each step keeps one thing sharp (an object, a panel, or single lines
//      of a panel) and blurs + darkens the rest, with a pulsing yellow outline
//    * a caption under the screen explains it in plain words (English or French)
//
//  Next:  A / right trigger, or Right arrow / Space / Enter / left click
//  Back:  X / left trigger, or Left arrow / Backspace
//  Leave: menu button (left) or Esc         Re-centre the screen: left stick click or C
//
//  Nothing needs setting up: it creates itself when the simulator scene loads in tour mode.
// =====================================================================================

[DefaultExecutionOrder(105)]   // after VRLinkClient/VRViewRig, before the panels turn to face the camera
public partial class TutorialController : MonoBehaviour   // the step texts are in TutorialSteps.cs
{
    public static TutorialController Instance { get; private set; }

    public string introScene = "StartingScreen";
    public double tourTime = 1480;            // T+0:24:40: wings and antenna out, next event coming up
    public float screenDistance = 2.8f;
    public float screenWidth = 3.4f;
    public Color highlightColor = new Color(1f, 0.82f, 0.2f, 1f);

    const int UiLayer = 5;                    // the built-in "UI" layer: seen by you, hidden from the screenshot camera

    enum Shot { Wide, Satellite, Earth, Sun, Panels, PanelPos, PanelEvents, PanelTime, PanelMap }
    enum Target { None, Page, Object, Panel, Lines }

    class Step
    {
        public Shot shot;
        public Target target;
        public string titleEn, bodyEn, titleFr, bodyFr;
        public string obj;                    // satellite / earth / sun / sunLabel
        public bool ellipse;
        public int panel = -1, first, last, page = -1;
    }

    VRLinkClient link;
    VRViewRig rig;
    SatelliteInfoPanel panels;
    SunEarthIndicators indicators;
    PlaybackController playback;

    Camera cap;
    RenderTexture rt;
    Material screenMat;
    Transform ui;
    TextMeshPro pageText, titleText, bodyText, footerText;
    List<Step> steps;
    int index = -1;
    bool ready, shotPlaced;
    readonly List<Outline> hiddenOutlines = new List<Outline>();
    InputAction next, back, leave, recenter;

    // ---------------------------------------------------------------------------------
    //  Start automatically when the simulator scene loads in tour mode
    // ---------------------------------------------------------------------------------

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => TryStart();
        TryStart();
    }

    static void TryStart()
    {
        if (!LaunchSettings.TutorialMode || Instance != null) return;
        var l = FindAnyObjectByType<VRLinkClient>();
        if (l == null) return;
        var go = new GameObject("Tutorial (tour mode)");
        go.AddComponent<TutorialController>().link = l;
    }

    void Awake()
    {
        Instance = this;
        next = Btn("Tour Next", "<Keyboard>/rightArrow", "<Keyboard>/space", "<Keyboard>/enter", "<Mouse>/leftButton",
                   "<XRController>{RightHand}/{PrimaryButton}", "<XRController>{RightHand}/{TriggerButton}");
        back = Btn("Tour Back", "<Keyboard>/leftArrow", "<Keyboard>/backspace",
                   "<XRController>{LeftHand}/{PrimaryButton}", "<XRController>{LeftHand}/{TriggerButton}");
        leave = Btn("Tour Leave", "<Keyboard>/escape", "<XRController>{LeftHand}/{MenuButton}");
        recenter = Btn("Tour Recenter", "<Keyboard>/c", "<XRController>{LeftHand}/{Primary2DAxisClick}");
    }

    static InputAction Btn(string name, params string[] bindings)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string b in bindings) a.AddBinding(b);
        a.Enable();
        return a;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (ViewFocus.Override == cap) ViewFocus.Override = null;
        if (panels != null) panels.Unfreeze();
        foreach (Outline o in hiddenOutlines) if (o != null) o.enabled = true;
        foreach (var a in new[] { next, back, leave, recenter }) if (a != null) a.Dispose();
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (screenMat != null) Destroy(screenMat);
    }

    IEnumerator Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        panels = FindAnyObjectByType<SatelliteInfoPanel>();
        indicators = FindAnyObjectByType<SunEarthIndicators>();
        playback = FindAnyObjectByType<PlaybackController>();

        // The tour drives everything: no time controls, no flying around.
        if (playback != null) playback.enabled = false;
        if (rig != null) rig.enabled = false;

        // No white outline around the satellite during the tour (QuickOutline).
        if (link != null && link.satellite != null)
            foreach (Outline o in link.satellite.GetComponentsInChildren<Outline>(true))
                if (o.enabled) { o.enabled = false; hiddenOutlines.Add(o); }

        float wait = 0f;
        while ((link == null || !link.IsFilePlayback) && wait < 5f) { wait += Time.unscaledDeltaTime; yield return null; }
        if (link != null && link.IsFilePlayback)
        {
            link.SeekTo(tourTime, false);
            link.SetPaused(true);
        }

        steps = BuildSteps();
        CreateCaptureCamera();
        PlaceViewer();
        yield return new WaitForSecondsRealtime(0.4f);   // let the headset report its position
        BuildUi();

        // Turn the info panels toward the panel overview shot once and keep them there.
        // (They normally turn to face the camera; the camera frames the panels, so both would
        // keep chasing each other and the view would circle round the Earth.)
        PlaceShot(Shot.Panels);
        if (panels != null) panels.FaceAndFreeze(cap.transform.position);

        ready = true;
        Show(0);
    }

    // ---------------------------------------------------------------------------------
    //  Cameras and the floating screen
    // ---------------------------------------------------------------------------------

    void CreateCaptureCamera()
    {
        var go = new GameObject("Tutorial Screenshot Camera");
        go.transform.SetParent(transform, false);
        cap = go.AddComponent<Camera>();
        Camera src = rig != null && rig.viewCamera != null ? rig.viewCamera : Camera.main;
        if (src != null) cap.CopyFrom(src);
        cap.stereoTargetEye = StereoTargetEyeMask.None;
        cap.fieldOfView = 60f;
        cap.nearClipPlane = 0.1f;
        cap.farClipPlane = 20000f;
        cap.cullingMask &= ~(1 << UiLayer);
        rt = new RenderTexture(1920, 1080, 24) { name = "Tutorial Screenshot", useMipMap = true, autoGenerateMips = true };
        rt.Create();
        cap.targetTexture = rt;
        var data = cap.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;
        ViewFocus.Override = cap;     // panels and labels turn toward the screenshot
    }

    // Put the viewer a little way from the satellite, looking at it, with the screen in between.
    void PlaceViewer()
    {
        if (rig == null || link == null || link.satellite == null) return;
        Vector3 sat = link.satellite.position;
        Vector3 dE = link.earth != null ? (link.earth.position - sat).normalized : Vector3.forward;
        Vector3 flat = new Vector3(-dE.x, 0f, -dE.z);
        if (flat.sqrMagnitude < 1e-4f) flat = Vector3.back;
        Vector3 pos = sat + flat.normalized * 26f;
        Vector3 toSat = sat - pos; toSat.y = 0f;
        rig.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(toSat.normalized, Vector3.up));
        if (rig.lookPivot != null)
        {
            rig.lookPivot.localRotation = Quaternion.identity;
            rig.lookPivot.localPosition = XRSettings.isDeviceActive && rig.viewCamera != null
                ? -rig.viewCamera.transform.localPosition : Vector3.zero;
        }
    }

    void BuildUi()
    {
        ui = new GameObject("Tutorial Screen").transform;
        ui.SetParent(transform, false);
        float w = screenWidth, h = screenWidth * 9f / 16f;

        // the "screenshot"
        Shader sh = Shader.Find("EOSAT/TutorialScreen");
        if (sh == null) Debug.LogError("Tutorial: shader EOSAT/TutorialScreen not found (Assets/EOSAT/Resources).");
        screenMat = new Material(sh != null ? sh : Shader.Find("Universal Render Pipeline/Unlit"));
        screenMat.mainTexture = rt;
        screenMat.SetTexture("_BaseMap", rt);
        screenMat.SetFloat("_Aspect", 16f / 9f);
        screenMat.SetColor("_BorderColor", highlightColor);
        Quad("Screenshot", new Vector3(0f, 0.5f, 0f), new Vector2(w, h), screenMat);
        if (LeanSkin.Available)   // Lean GUI look: rounded frame and caption card
            LeanSkin.Card(ui, "Frame", new Vector3(0f, 0.5f, 0.01f), new Vector2(w + 0.08f, h + 0.08f),
                          new Color(0.03f, 0.06f, 0.11f, 1f), new Color(0.35f, 0.75f, 1f), 0.05f, true, 19, false, false);   // keeps the rounded look
        else
            Quad("Frame", new Vector3(0f, 0.5f, 0.01f), new Vector2(w + 0.06f, h + 0.06f), Unlit(new Color(0.35f, 0.75f, 1f)));

        // text shown on the screen for the controls pages
        pageText = Text("Page", new Vector3(0f, 0.5f, -0.01f), new Vector2(w * 0.9f, h * 0.88f), 6f, TextAlignmentOptions.TopLeft);
        pageText.color = Color.white;
        pageText.textWrappingMode = TextWrappingModes.NoWrap;   // the controls pages: one line per row
        pageText.lineSpacing = 14f;

        // caption under the screen
        float ch = 1.0f, cy = 0.5f - h / 2f - 0.08f - ch / 2f;
        if (LeanSkin.Available)
            LeanSkin.Card(ui, "Caption Card", new Vector3(0f, cy, 0f), new Vector2(w, ch), new Color(0.03f, 0.06f, 0.11f, 0.97f), highlightColor, 0.05f, true, 19, false, false);   // keeps the rounded look
        else
        {
            Quad("Caption Card", new Vector3(0f, cy, 0f), new Vector2(w, ch), Unlit(new Color(0.03f, 0.06f, 0.11f)));
            Quad("Caption Strip", new Vector3(0f, cy + ch / 2f - 0.01f, -0.003f), new Vector2(w, 0.02f), Unlit(highlightColor));
        }
        titleText = Text("Title", new Vector3(0f, cy + ch / 2f - 0.12f, -0.01f), new Vector2(w - 0.2f, 0.16f), 3f, TextAlignmentOptions.Left);
        titleText.color = highlightColor;
        titleText.fontStyle = FontStyles.Bold;
        bodyText = Text("Body", new Vector3(0f, cy - 0.04f, -0.01f), new Vector2(w - 0.2f, ch - 0.38f), 2.2f, TextAlignmentOptions.TopLeft);
        bodyText.color = Color.white;
        footerText = Text("Footer", new Vector3(0f, cy - ch / 2f + 0.07f, -0.01f), new Vector2(w - 0.2f, 0.1f), 1.4f, TextAlignmentOptions.Left);
        footerText.color = new Color(0.6f, 0.75f, 0.9f);

        SetLayer(ui, UiLayer);
        PlaceUi();
    }

    void PlaceUi()
    {
        Transform head = rig != null && rig.viewCamera != null ? rig.viewCamera.transform
                       : Camera.main != null ? Camera.main.transform : null;
        if (head == null || ui == null) return;
        Vector3 f = head.forward; f.y = 0f;
        if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
        f.Normalize();
        ui.SetPositionAndRotation(head.position + f * screenDistance, Quaternion.LookRotation(f, Vector3.up));
    }

    GameObject Quad(string name, Vector3 pos, Vector2 size, Material mat)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(ui, false);
        q.transform.localPosition = pos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return q;
    }

    static Material Unlit(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", c);
        return m;
    }

    TextMeshPro Text(string name, Vector3 pos, Vector2 size, float maxFont, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(ui, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = maxFont;
        t.alignment = align;
        t.richText = true;
        t.sortingOrder = 20;
        return t;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    // ---------------------------------------------------------------------------------
    //  Steps
    // ---------------------------------------------------------------------------------

    void Show(int i)
    {
        index = Mathf.Clamp(i, 0, steps.Count - 1);
        Step s = steps[index];
        bool fr = Loc.IsFrench;
        titleText.text = fr ? s.titleFr : s.titleEn;
        bodyText.text = fr ? s.bodyFr : s.bodyEn;
        footerText.text = (fr ? "Étape " : "Step ") + (index + 1) + " / " + steps.Count + "      " +
            (fr ? "Suivant : A, gâchette droite, flèche droite      Retour : X, gâchette gauche, flèche gauche      Quitter : bouton menu, Échap"
                : "Next: A, right trigger, Right arrow      Back: X, left trigger, Left arrow      Leave: menu button, Esc");
        bool page = s.target == Target.Page;
        pageText.gameObject.SetActive(page);
        if (page) pageText.text = s.page == 0 ? PageVr(fr) : PageKeyboard(fr);
        screenMat.SetFloat("_ShowImage", page ? 0f : 1f);
        shotPlaced = false;                       // LateUpdate places the camera once for this step
    }

    void Update()
    {
        if (!ready) return;
        if (leave.WasPressedThisFrame()) { Leave(); return; }
        if (recenter.WasPressedThisFrame()) PlaceUi();
        if (next.WasPressedThisFrame())
        {
            if (index >= steps.Count - 1) { Leave(); return; }
            Show(index + 1);
        }
        if (back.WasPressedThisFrame() && index > 0) Show(index - 1);
    }

    void LateUpdate()
    {
        if (!ready || index < 0) return;
        Step s = steps[index];

        bool panelShot = s.shot >= Shot.Panels;
        if (panels != null) panels.show = panelShot;
        if (indicators != null) { indicators.show = true; indicators.showLabels = true; }
        if (link != null && link.IsFilePlayback && !link.IsPaused) link.SetPaused(true);

        // One fixed camera position per step, so the picture stays still while you read.
        if (!shotPlaced) { PlaceShot(s.shot); shotPlaced = true; }

        Rect r = new Rect();
        bool focus = s.target != Target.None && s.target != Target.Page && Highlight(s, out r);
        screenMat.SetFloat("_Focus", focus ? 1f : 0f);
        if (focus)
        {
            screenMat.SetVector("_Center", new Vector4(r.center.x, r.center.y, 0f, 0f));
            screenMat.SetVector("_HalfSize", new Vector4(r.width / 2f, r.height / 2f, 0f, 0f));
            screenMat.SetFloat("_Shape", s.ellipse ? 1f : 0f);
        }
    }

    void Leave()
    {
        LaunchSettings.TutorialMode = false;
        ViewFocus.Override = null;
        if (Application.CanStreamedLevelBeLoaded(introScene)) SceneManager.LoadScene(introScene);
        else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // Where the screenshot camera stands for each kind of shot.
    void PlaceShot(Shot shot)
    {
        if (link == null || link.satellite == null) return;
        Vector3 sat = link.satellite.position, up = Vector3.up;
        Vector3 dE = link.earth != null ? (link.earth.position - sat).normalized : Vector3.down;
        Vector3 dS = link.sun != null ? (link.sun.position - sat).normalized : Vector3.right;
        Vector3 side = Vector3.Cross(up, dE);
        side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
        Vector3 sideS = Vector3.Cross(up, dS);
        sideS = sideS.sqrMagnitude < 1e-4f ? Vector3.right : sideS.normalized;

        // For the satellite: look away from both the Earth and the Sun, so it is lit from behind
        // the camera and stands out against black space.
        Vector3 away = -(dE + dS);
        if (away.sqrMagnitude < 0.05f) away = Vector3.Cross(dE, up).sqrMagnitude > 1e-4f ? Vector3.Cross(dE, up) : Vector3.right;
        away.Normalize();
        Vector3 awaySide = Vector3.Cross(up, away);
        awaySide = awaySide.sqrMagnitude < 1e-4f ? Vector3.right : awaySide.normalized;

        Vector3 pos, look;
        Vector3 camUp = up;
        switch (shot)
        {
            case Shot.Satellite: pos = sat - away * 3.0f + awaySide * 1.2f + up * 0.6f; look = sat; break;
            case Shot.Earth: pos = sat - dE * 7f + up * 2f; look = sat + dE * 60f; break;
            // Sun: from the side, so the satellite, the whole yellow Sun line and the Sun are all in view.
            case Shot.Sun: pos = sat + sideS * 5.5f - dS * 3f + up * 1.0f; look = sat + dS * 6f; break;
            // Panels overview: looking out into black space (away from the Earth and the Sun), upright.
            case Shot.Panels:
                pos = sat - away * 12.5f + up * 0.9f; look = sat + up * 0.9f;
                RectTransform top = panels != null ? panels.GetPanelRect(2) : null;   // the timing panel isn't turned
                if (top != null) camUp = top.up;
                break;
            case Shot.PanelPos: FramePanel(0, 3.3f, sat - dE, out pos, out look, ref camUp); break;
            case Shot.PanelEvents: FramePanel(1, 3.5f, sat - dE, out pos, out look, ref camUp); break;
            case Shot.PanelTime: FramePanel(2, 2.7f, sat - dE, out pos, out look, ref camUp); break;
            case Shot.PanelMap: FramePanel(3, 3.6f, sat - dE, out pos, out look, ref camUp); break;
            default: pos = sat - dE * 9f + up * 2.5f + side * 3f; look = sat + dE * 3f; break;   // Wide
        }
        Vector3 dir = look - pos;
        if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
        cap.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, camUp));
    }

    // Straight in front of a panel, with the camera's up matching the panel's up so the text is level.
    void FramePanel(int i, float distance, Vector3 fallbackPos, out Vector3 pos, out Vector3 look, ref Vector3 camUp)
    {
        RectTransform rt2 = panels != null ? panels.GetPanelRect(i) : null;
        if (rt2 == null) { pos = fallbackPos; look = link.satellite.position; return; }
        var c = new Vector3[4];
        rt2.GetWorldCorners(c);
        Vector3 center = (c[0] + c[1] + c[2] + c[3]) / 4f;
        Vector3 normal = -rt2.forward;                         // the side the text is readable from
        pos = center + normal * distance;
        look = center;
        camUp = rt2.up;
    }

    // ---------------------------------------------------------------------------------
    //  Working out the highlight rectangle on the screenshot
    // ---------------------------------------------------------------------------------

    bool Highlight(Step s, out Rect r)
    {
        r = new Rect();
        switch (s.target)
        {
            case Target.Object:
            {
                Bounds b;
                if (!ObjectBounds(s.obj, out b)) return false;
                return Project(Corners(b), 0.015f, out r);
            }
            case Target.Panel:
            {
                RectTransform pr = panels != null ? panels.GetPanelRect(s.panel) : null;
                if (pr == null) return false;
                var c = new Vector3[4];
                pr.GetWorldCorners(c);
                return Project(c, 0.008f, out r);
            }
            case Target.Lines:
            {
                TMP_Text t = panels != null ? panels.GetPanelText(s.panel) : null;
                if (t == null) return false;
                t.ForceMeshUpdate();
                TMP_TextInfo ti = t.textInfo;
                if (ti == null || ti.lineCount == 0) return false;
                int a = Mathf.Clamp(s.first, 0, ti.lineCount - 1), z = Mathf.Clamp(s.last, a, ti.lineCount - 1);
                float top = ti.lineInfo[a].ascender, bottom = ti.lineInfo[z].descender;
                Rect tr = t.rectTransform.rect;
                Vector3[] c =
                {
                    t.transform.TransformPoint(new Vector3(tr.xMin - 6f, bottom - 3f, 0f)),
                    t.transform.TransformPoint(new Vector3(tr.xMax + 6f, bottom - 3f, 0f)),
                    t.transform.TransformPoint(new Vector3(tr.xMin - 6f, top + 3f, 0f)),
                    t.transform.TransformPoint(new Vector3(tr.xMax + 6f, top + 3f, 0f)),
                };
                return Project(c, 0.004f, out r);
            }
        }
        return false;
    }

    bool ObjectBounds(string name, out Bounds b)
    {
        b = new Bounds();
        Transform t = null;
        if (name == "satellite") t = link.satellite;
        else if (name == "earth") t = link.earth;
        else if (name == "sun") t = link.sun;
        else if (name == "sunLabel" && indicators != null) t = indicators.SunLabel;
        if (t == null) return false;
        bool any = false;
        foreach (Renderer rr in t.GetComponentsInChildren<Renderer>())
        {
            if (!rr.enabled) continue;
            if (!any) { b = rr.bounds; any = true; } else b.Encapsulate(rr.bounds);
        }
        if (!any) b = new Bounds(t.position, Vector3.one);
        if (name == "satellite") b.Expand(0.6f);
        if (name == "sunLabel") b.Expand(0.4f);
        return true;
    }

    static Vector3[] Corners(Bounds b)
    {
        Vector3 mn = b.min, mx = b.max;
        return new[]
        {
            new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z), new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z),
            new Vector3(mn.x, mn.y, mx.z), new Vector3(mx.x, mn.y, mx.z), new Vector3(mn.x, mx.y, mx.z), new Vector3(mx.x, mx.y, mx.z),
        };
    }

    bool Project(Vector3[] pts, float pad, out Rect r)
    {
        float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f;
        bool any = false;
        foreach (Vector3 p in pts)
        {
            Vector3 v = cap.WorldToViewportPoint(p);
            if (v.z <= 0f) continue;
            any = true;
            x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y);
            x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y);
        }
        r = new Rect();
        if (!any) return false;
        x0 = Mathf.Clamp01(x0 - pad); y0 = Mathf.Clamp01(y0 - pad * 16f / 9f);
        x1 = Mathf.Clamp01(x1 + pad); y1 = Mathf.Clamp01(y1 + pad * 16f / 9f);
        if (x1 - x0 < 0.01f || y1 - y0 < 0.01f) return false;
        r = Rect.MinMaxRect(x0, y0, x1, y1);
        return true;
    }

    // ---------------------------------------------------------------------------------
    //  Controls pages
    // ---------------------------------------------------------------------------------

    // Two columns, one line per row: the text is never wrapped, so auto-size shrinks it until the
    // longest row fits the box, and nothing (French especially) runs into the other column.
    // The texts showing these pages use NoWrap and extra line spacing (PauseMenu, the tour page).
    static string Row(string what, string how)
    {
        return what + "<pos=45%><color=#FFD040>" + how + "</color>\n";
    }

    public static string PageVr(bool fr)
    {
        if (fr)
            return "<size=130%><b>COMMANDES : CASQUE RV</b></size>\n\n" +
                   Row("Regarder autour", "Tournez la tête") +
                   Row("Choisir une caméra (roue)", "Maintenir B, viser, relâcher B") +
                   Row("Tourner autour du satellite", "Joystick gauche gauche / droite") +
                   Row("Passer dessus / dessous (sans limite)", "Joystick gauche haut / bas") +
                   Row("Zoom avant / arrière", "Poignée gauche / poignée droite") +
                   Row("Caméra à sa position de départ", "Appuyer sur un joystick") +
                   Row("Pause / lecture, valider", "A (manette droite)") +
                   Row("Plus lent / plus rapide", "Joystick droit gauche / droite") +
                   Row("Événement suivant / précédent", "Joystick droit haut / bas") +
                   Row("Lignes Soleil et Terre", "Y (manette gauche)") +
                   Row("Flèche de vitesse", "Maintenir Y") +
                   Row("Panneaux d'information", "X (manette gauche)") +
                   Row("Reculer / avancer de 60 s", "Gâchette gauche / droite") +
                   Row("Déplacer un panneau", "Viser le panneau + maintenir la gâchette") +
                   Row("Panneaux à leur place", "Maintenir X") +
                   Row("Centre de contrôle", "Viser le bouton du satellite + gâchette / A") +
                   Row("Commandes vocales", "Dites « ordinateur », puis p. ex. « plus vite » (« aide »)") +
                   Row("Menu pause", "Bouton menu (manette gauche)");
        return "<size=130%><b>CONTROLS: VR HEADSET</b></size>\n\n" +
               Row("Look around", "Turn your head") +
               Row("Choose a camera (wheel)", "Hold B, point, let go of B") +
               Row("Revolve around the satellite", "Left thumbstick left / right") +
               Row("Go over / under it (no limit)", "Left thumbstick up / down") +
               Row("Zoom in / out", "Left grip / right grip") +
               Row("Camera back to home position", "Press either thumbstick down") +
               Row("Pause / play, accept", "A (right controller)") +
               Row("Slower / faster", "Right thumbstick left / right") +
               Row("Next / previous event", "Right thumbstick up / down") +
               Row("Sun and Earth lines", "Y (left controller)") +
               Row("Velocity arrow", "Hold Y") +
               Row("Information panels", "X (left controller)") +
               Row("Jump back / ahead 60 s", "Left / right trigger") +
               Row("Move a panel", "Point at it + hold the trigger") +
               Row("Panels back to their places", "Hold X") +
               Row("Mission control room", "Aim at the satellite's button + trigger / A") +
               Row("Voice commands", "Say \"computer\", then e.g. \"speed up\" (\"help\" lists them)") +
               Row("Pause menu", "Menu button (left controller)");
    }

    public static string PageKeyboard(bool fr)
    {
        if (fr)
            return "<size=130%><b>COMMANDES : CLAVIER ET SOURIS</b></size>\n\n" +
                   Row("Regarder / tourner autour", "Clic droit + glisser, ou W A S D") +
                   Row("Zoom avant / arrière", "Molette, ou Q / Z") +
                   Row("Choisir une caméra (roue)", "Maintenir E + souris, relâcher E") +
                   Row("Pause / lecture", "Espace") +
                   Row("Plus lent / plus rapide", "- / =") +
                   Row("Reculer / avancer de 60 s", "Flèche gauche / droite") +
                   Row("Événement précédent / suivant", "P / N") +
                   Row("Retour au début", "R") +
                   Row("Lignes Soleil et Terre", "L") +
                   Row("Panneaux d'information", "I  (1, 2, 3, 4 : un seul panneau)") +
                   Row("Déplacer un panneau", "Clic gauche + glisser") +
                   Row("Panneaux à leur place", "H") +
                   Row("Centre de contrôle", "Clic gauche sur le bouton du satellite") +
                   Row("Recentrer la vue", "C") +
                   Row("Menu pause", "Échap");
        return "<size=130%><b>CONTROLS: KEYBOARD AND MOUSE</b></size>\n\n" +
               Row("Look / fly around", "Hold right mouse + drag, or W A S D") +
               Row("Zoom in / out", "Mouse wheel, or Q / Z") +
               Row("Choose a camera (wheel)", "Hold E + move the mouse, let go of E") +
               Row("Pause / play", "Space") +
               Row("Slower / faster", "- / =") +
               Row("Jump back / ahead 60 s", "Left / Right arrow") +
               Row("Previous / next event", "P / N") +
               Row("Back to the start", "R") +
               Row("Sun and Earth lines", "L") +
               Row("Information panels", "I  (1, 2, 3, 4: one panel)") +
               Row("Move a panel", "Left-click + drag") +
               Row("Panels back to their places", "H") +
               Row("Mission control room", "Left-click the button on the satellite") +
               Row("Re-centre the view", "C") +
               Row("Pause menu", "Esc");
    }

    // ---------------------------------------------------------------------------------
    //  The tour script. Panel line numbers count the panel's title as line 0.
    // ---------------------------------------------------------------------------------

    static Step S(Shot shot, Target target, string tEn, string bEn, string tFr, string bFr)
    {
        return new Step { shot = shot, target = target, titleEn = tEn, bodyEn = bEn, titleFr = tFr, bodyFr = bFr };
    }

    static Step Obj(Shot shot, string obj, bool ellipse, string tEn, string bEn, string tFr, string bFr)
    {
        Step s = S(shot, Target.Object, tEn, bEn, tFr, bFr);
        s.obj = obj; s.ellipse = ellipse;
        return s;
    }

    static Step Lines(int panel, int first, int last, string tEn, string bEn, string tFr, string bFr)
    {
        Shot shot = panel == 0 ? Shot.PanelPos : panel == 1 ? Shot.PanelEvents : Shot.PanelTime;
        Step s = S(shot, Target.Lines, tEn, bEn, tFr, bFr);
        s.panel = panel; s.first = first; s.last = last;
        return s;
    }

    static Step WholePanel(int panel, string tEn, string bEn, string tFr, string bFr)
    {
        Step s = S(Shot.Panels, Target.Panel, tEn, bEn, tFr, bFr);
        s.panel = panel;
        return s;
    }

    static Step Map(string tEn, string bEn, string tFr, string bFr)
    {
        Step s = S(Shot.PanelMap, Target.Panel, tEn, bEn, tFr, bFr);
        s.panel = 3;
        return s;
    }

    static Step Page(int page, string tEn, string bEn, string tFr, string bFr)
    {
        Step s = S(Shot.Wide, Target.Page, tEn, bEn, tFr, bFr);
        s.page = page;
        return s;
    }
}
