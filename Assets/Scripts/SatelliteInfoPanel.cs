using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

// =====================================================================================
//  SatelliteInfoPanel — three floating panels around the satellite, turned to face you:
//
//        ┌──────── TIMING & PLAYBACK ────────┐        (above)
//        └───────────────────────────────────┘
//   ┌ POSITION & ATTITUDE ┐   [satellite]   ┌ EVENTS & SATELLITE ┐
//   │ r, v, lat/lon/alt   │                 │ status, deployment │
//   │ quaternion, rates   │                 │ breakpoints / log  │
//   └─────────────────────┘                 └────────────────────┘
//        ┌────────── GROUND TRACK ───────────┐        (below: world map, see GroundTrackMap)
//        └───────────────────────────────────┘
//
//  POWER DATA (pause menu > SETTINGS > POWER DATA, separate from PANEL INFO) adds a fifth panel,
//  POWER (channel 2 data, see PowerFeed, with its history graph, PowerGraph), and the five panels
//  are then spaced evenly around the satellite, one at each corner of a pentagon:
//
//                       TIMING & PLAYBACK
//        POSITION & ATTITUDE            EVENTS & SATELLITE
//                          [satellite]
//              GROUND TRACK          POWER
//
//  With POWER DATA off, the power panel goes away and the four panels return to the layout above.
//  Keys 5 = power panel, 6 = power history graph.
//
//  ORBIT view:   the panels sit around the satellite (10 units away) and turn to face you.
//  ONBOARD view: you are inside the satellite, so the panels move to a "cockpit" layout
//                around your eyes instead: position on the left, events on the right, timing
//                above, all facing you and leaving the view straight ahead (the Earth) clear.
//                They are fixed to the satellite, so turn your head (or the stick) to read them.
//                Untick "Show In Onboard View" to hide them there.
//  Toggles:  X (left controller) or I = all panels;  keys 1 / 2 / 3 / 4 = position / events / timing / map;
//            5 = power and 6 = its history graph (POWER DATA setting).
//  Moving:   headset: point either controller at a panel (a laser shows) and hold its trigger to carry it;
//            desktop: left-click a panel and drag. A moved panel keeps turning to face you and
//            stays where you put it around the satellite (or around you, on board).
//  Home:     H key, or hold X for a moment = every panel back to its starting place.
//  Built automatically at Play; text comes from VRLinkClient and follows English/French.
// =====================================================================================

[DefaultExecutionOrder(110)]   // after VRViewRig has placed the camera this frame
public class SatelliteInfoPanel : MonoBehaviour
{
    [Header("References")]
    public VRLinkClient link;
    public Transform satellite;
    public VRViewRig rig;                  // optional; used to know which view is active

    [Header("Behaviour")]
    public bool show = true;
    public bool showPositionPanel = true;
    public bool showEventsPanel = true;
    public bool showTimingPanel = true;
    public bool showMapPanel = true;
    public bool showPowerPanel = true;          // POWER DATA setting only
    public bool showInOnboardView = false;
    public float refreshSeconds = 0.25f;

    [Header("Layout (units, in the viewer's frame)")]
    public float sideGap = 1.3f;            // space between the satellite and the side panels
    public float sidePanelHeight = 0.3f;    // vertical centre of the side panels
    public float topPanelHeight = 2.7f;     // vertical centre of the timing panel
    public float sidePanelAngle = 18f;      // side panels turn in toward you (degrees)
    public float mapPanelDrop = 1.25f;      // gap between the satellite and the top of the map panel

    [Header("Power layout (five panels, evenly spaced)")]
    [Tooltip("Width / height of the oval the five panels sit on.")]
    public float fiveLayoutAspect = 1.35f;
    [Tooltip("Smallest gap between two panels, and between a panel and the satellite (units).")]
    public float fiveLayoutMargin = 0.35f;

    [Header("Onboard view layout (degrees from straight ahead)")]
    public float onboardDistance = 4f;      // units from your eyes
    [Range(0.2f, 1f)] public float onboardScale = 0.5f;   // panels are this much smaller on board
    public float onboardSideYaw = 55f;      // side panels: left / right, out toward the edges
    public float onboardSidePitch = -12f;   // side panels: a little below straight ahead
    public float onboardTopPitch = 40f;     // timing panel: high above straight ahead
    public float onboardMapPitch = -42f;    // map panel: low, below straight ahead

    [Header("Look")]
    public float unitsPerPixel = 0.005f;
    public Vector2 positionPanelPixels = new Vector2(580f, 540f);
    public Vector2 eventsPanelPixels = new Vector2(640f, 580f);
    public Vector2 timingPanelPixels = new Vector2(640f, 330f);
    public Vector2 mapPanelPixels = new Vector2(760f, 510f);
    public Vector2 powerPanelPixels = new Vector2(660f, 700f);
    public float powerGraphPixels = 270f;   // height of the history graph inside the power panel
    public float maxFontSize = 24f;

    [Header("Text size")]
    [Tooltip("Makes the panels this much bigger in the simulator view (text included).")]
    [Range(1f, 2f)] public float panelScale = 1.25f;
    public float textSizeMax = 36f;          // canvas pixels
    public float textSizeMin = 15f;
    [Tooltip("Long rows wrap onto a second line instead of shrinking all the text (off during the guided tour, which highlights whole rows).")]
    public bool wrapLongLines = true;

    float Upp { get { return unitsPerPixel * panelScale; } }
    public Color background = new Color(0.02f, 0.05f, 0.10f, 0.84f);
    public Color textColor = new Color(0.88f, 0.95f, 1f, 1f);
    public Color positionAccent = new Color(0.35f, 0.80f, 1.00f, 1f);
    public Color eventsAccent = new Color(1.00f, 0.80f, 0.25f, 1f);
    public Color timingAccent = new Color(0.45f, 1.00f, 0.55f, 1f);
    public Color mapAccent = new Color(0.75f, 0.60f, 1.00f, 1f);
    public Color powerAccent = new Color(1.00f, 0.55f, 0.25f, 1f);

    [Header("Moving the panels")]
    public bool allowGrab = true;
    public float grabRayLength = 80f;       // how far a controller can reach a panel
    public Color grabLaserColor = new Color(0.35f, 0.85f, 1f, 0.9f);
    public float grabLaserWidth = 0.006f;
    public float homeHoldSeconds = 0.8f;    // hold X this long to send the panels home

    class Panel
    {
        public Transform root;
        public Canvas canvas;
        public TextMeshProUGUI text;
        public string titleKey;
        public Color accent;                 // inspector colour (standard palette)
        public int index;                    // 0 position, 1 events, 2 timing, 3 map, 4 power
        public SatelliteInfoPanel owner;
        public Image outline, bar;
        public Func<string> body;
        public Vector3 orbitPos, homeOrbitPos;
        public Quaternion orbitRot, homeOrbitRot;
        public float onboardYaw, onboardPitch;
        public Vector3 standardPos;          // the four-panel (STANDARD) home, kept for switching back
        public Quaternion standardRot;
        public float standardYaw, standardPitch;
        public bool onboardMoved;            // false = onboard place comes from yaw / pitch
        public Vector3 onboardPos;
        public Quaternion onboardRot;
    }

    class Hand
    {
        public bool right;
        public InputAction grip, pos, rot, aimPos, aimRot;
        public LineRenderer laser;
        public Panel hover, held;
        public Vector3 heldOffset;           // panel position in the controller's frame
    }

    Transform group;
    Panel posPanel, evPanel, timePanel, mapPanel, powerPanel;
    Panel[] allPanels = new Panel[0];
    GroundTrackMap map;
    PowerGraph graph;
    bool fiveLayout;                         // the five-panel (POWER DATA) layout is in place
    float nextRefresh;
    InputAction toggleAll, toggleX, togglePos, toggleEv, toggleTime, toggleMap, togglePower, toggleGraph, homeKey;
    float xDownTime = -1f;
    bool xHomed;
    Hand leftHand, rightHand;
    Panel mouseHeld;
    float mouseDist;
    Vector3 mouseOffset;
    Material laserMat;
    static bool leftOnPanel, rightOnPanel;

    /// <summary>True while that controller points at or holds a panel, so its trigger moves the
    /// panel (the trigger is free otherwise).</summary>
    public static bool HandOnPanel(bool right) { return right ? rightOnPanel : leftOnPanel; }

    void Awake()
    {
        toggleAll = new InputAction("Toggle Info Panels", InputActionType.Button, "<Keyboard>/i");
        // X: a short press toggles the panels, holding it sends them home.
        toggleX = new InputAction("Toggle / Home Info Panels (X)", InputActionType.Button,
                                  "<XRController>{LeftHand}/{PrimaryButton}");
        togglePos = new InputAction("Toggle Position Panel", InputActionType.Button, "<Keyboard>/1");
        toggleEv = new InputAction("Toggle Events Panel", InputActionType.Button, "<Keyboard>/2");
        toggleTime = new InputAction("Toggle Timing Panel", InputActionType.Button, "<Keyboard>/3");
        toggleMap = new InputAction("Toggle Map Panel", InputActionType.Button, "<Keyboard>/4");
        togglePower = new InputAction("Toggle Power Panel", InputActionType.Button, "<Keyboard>/5");
        toggleGraph = new InputAction("Toggle Power Graph", InputActionType.Button, "<Keyboard>/6");
        homeKey = new InputAction("Info Panels Home", InputActionType.Button, "<Keyboard>/h");
        leftHand = MakeHand(false);
        rightHand = MakeHand(true);
    }

    Hand MakeHand(bool right)
    {
        string h = right ? "RightHand" : "LeftHand";
        var hand = new Hand { right = right };
        hand.grip = new InputAction("Panel Grab " + h, InputActionType.Button, "<XRController>{" + h + "}/{TriggerButton}");   // trigger (the grips zoom)
        hand.pos = new InputAction("Panel Hand Position " + h, InputActionType.Value,
                                   "<XRController>{" + h + "}/devicePosition", expectedControlType: "Vector3");
        hand.rot = new InputAction("Panel Hand Rotation " + h, InputActionType.Value,
                                   "<XRController>{" + h + "}/deviceRotation", expectedControlType: "Quaternion");
        hand.aimPos = new InputAction("Panel Aim Position " + h, InputActionType.Value,
                                      "<XRController>{" + h + "}/pointerPosition", expectedControlType: "Vector3");
        hand.aimRot = new InputAction("Panel Aim Rotation " + h, InputActionType.Value,
                                      "<XRController>{" + h + "}/pointerRotation", expectedControlType: "Quaternion");
        return hand;
    }

    InputAction[] Actions
    {
        get
        {
            return new[] { toggleAll, toggleX, togglePos, toggleEv, toggleTime, toggleMap, togglePower, toggleGraph, homeKey,
                           leftHand.grip, leftHand.pos, leftHand.rot, leftHand.aimPos, leftHand.aimRot,
                           rightHand.grip, rightHand.pos, rightHand.rot, rightHand.aimPos, rightHand.aimRot };
        }
    }

    void OnEnable() { foreach (InputAction a in Actions) a.Enable(); }

    void OnDisable()
    {
        foreach (InputAction a in Actions) a.Disable();
        ReleaseAll();
        leftOnPanel = rightOnPanel = false;
    }

    void OnDestroy()
    {
        foreach (InputAction a in Actions) a.Dispose();
        if (laserMat != null) Destroy(laserMat);
    }

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (satellite == null && link != null) satellite = link.satellite;
        if (rig == null) rig = VRViewRig.Instance;
        if (satellite == null || link == null)
        {
            Debug.LogError("SatelliteInfoPanel: assign the VRLinkClient and the satellite.");
            enabled = false;
            return;
        }

        group = new GameObject("Info Panels").transform;
        group.SetParent(transform, false);

        float posHalfW = positionPanelPixels.x * Upp * 0.5f;
        float evHalfW = eventsPanelPixels.x * Upp * 0.5f;
        float timeHalfW = timingPanelPixels.x * Upp * 0.5f;
        float timeHalfH = timingPanelPixels.y * Upp * 0.5f;
        float sideTop = sidePanelHeight +
                        Mathf.Max(positionPanelPixels.y, eventsPanelPixels.y) * Upp * 0.5f;

        // Keep the panels apart whatever sizes are set: the side panels start outside the
        // timing panel's and the map panel's width, and the timing panel sits above the side
        // panels' tops. The margin is generous because the side panels are turned toward you.
        const float margin = 0.7f;
        float mapHalfW = mapPanelPixels.x * Upp * 0.5f;
        float gap = Mathf.Max(sideGap, Mathf.Max(timeHalfW, mapHalfW) + margin);
        float topY = Mathf.Max(topPanelHeight, sideTop + margin + timeHalfH);

        posPanel = BuildPanel("Position & Attitude", "panel_pos", positionAccent, positionPanelPixels,
                              new Vector3(-(gap + posHalfW), sidePanelHeight, 0f), -sidePanelAngle,
                              link.GetPositionReadout);
        posPanel.index = 0;
        posPanel.onboardYaw = -onboardSideYaw; posPanel.onboardPitch = onboardSidePitch;
        evPanel = BuildPanel("Events & Satellite", "panel_events", eventsAccent, eventsPanelPixels,
                             new Vector3(gap + evHalfW, sidePanelHeight, 0f), sidePanelAngle,
                             link.GetEventsReadout);
        evPanel.index = 1;
        evPanel.onboardYaw = onboardSideYaw; evPanel.onboardPitch = onboardSidePitch;
        timePanel = BuildPanel("Timing & Playback", "panel_time", timingAccent, timingPanelPixels,
                               new Vector3(0f, topY, 0f), 0f,
                               link.GetTimingReadout);
        timePanel.index = 2;
        timePanel.onboardYaw = 0f; timePanel.onboardPitch = onboardTopPitch;

        // 4th panel: the ground track map, under the satellite between the side panels
        float mapHalfH = mapPanelPixels.y * Upp * 0.5f;
        mapPanel = BuildPanel("Ground Track", "panel_map", mapAccent, mapPanelPixels,
                              new Vector3(0f, -(mapPanelDrop + mapHalfH), 0f), 0f, null);
        mapPanel.index = 3;
        mapPanel.onboardYaw = 0f; mapPanel.onboardPitch = onboardMapPitch;
        map = mapPanel.root.gameObject.AddComponent<GroundTrackMap>();
        map.link = link;
        // header / three-line key / sides, all moved in past the sci-fi frame's inner line
        Vector4 mi = Insets(mapPanelPixels, true);     // the cut-corner panel
        map.Build((RectTransform)mapPanel.root, 92f + Mathf.Max(0f, mi.z - 24f), 96f + mi.w, Mathf.Max(22f, mi.x + 10f), mi.w);
        mapPanel.body = map.InfoLine;

        // 5th panel (POWER DATA only): power, with its history graph along the bottom
        powerPanel = BuildPanel("Power", "panel_power", powerAccent, powerPanelPixels, Vector3.zero, 0f, PowerFeed.Readout);
        powerPanel.index = 4;
        graph = powerPanel.root.gameObject.AddComponent<PowerGraph>();
        Vector4 pi = Insets(powerPanelPixels);
        graph.Build((RectTransform)powerPanel.root, (RectTransform)powerPanel.text.transform, powerGraphPixels,
                    Mathf.Max(26f, Mathf.Max(pi.x, pi.w) + 12f));

        allPanels = new[] { posPanel, evPanel, timePanel, mapPanel, powerPanel };
        foreach (Panel p in allPanels)
        {
            p.standardPos = p.homeOrbitPos;
            p.standardRot = p.homeOrbitRot;
            p.standardYaw = p.onboardYaw;
            p.standardPitch = p.onboardPitch;
        }
        ApplyLayout(PowerFeed.Active);

        laserMat = new Material(Shader.Find("Sprites/Default"));
        leftHand.laser = MakeLaser("Panel Grab Laser (left)");
        rightHand.laser = MakeLaser("Panel Grab Laser (right)");
    }

    LineRenderer MakeLaser(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = laserMat;
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.widthMultiplier = grabLaserWidth;
        lr.numCapVertices = 2;
        lr.startColor = grabLaserColor;
        lr.endColor = grabLaserColor;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.enabled = false;
        return lr;
    }

    Panel BuildPanel(string name, string titleKey, Color accent, Vector2 pixels, Vector3 localPos, float yaw,
                     Func<string> body)
    {
        var p = new Panel { titleKey = titleKey, accent = accent, body = body, owner = this };

        var canvasGo = new GameObject(name, typeof(RectTransform));
        canvasGo.transform.SetParent(group, false);
        canvasGo.transform.localPosition = localPos;
        canvasGo.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        p.orbitPos = p.homeOrbitPos = localPos;
        p.orbitRot = p.homeOrbitRot = canvasGo.transform.localRotation;
        p.root = canvasGo.transform;
        p.canvas = canvasGo.AddComponent<Canvas>();
        p.canvas.renderMode = RenderMode.WorldSpace;
        var rt = (RectTransform)canvasGo.transform;
        rt.sizeDelta = pixels;
        rt.localScale = Vector3.one * Upp;

        var bg = new GameObject("Background", typeof(RectTransform));
        bg.transform.SetParent(canvasGo.transform, false);
        Stretch((RectTransform)bg.transform, 0f);
        var bgImage = bg.AddComponent<Image>();
        bgImage.color = background;
        Color edge = accent; edge.a = 0.85f;
        bool sciFi = LeanSkin.SciFi;
        bool cut = LeanSkin.SciFiCut;                     // every panel: the cut-corner frame (like GROUND TRACK)
        if (sciFi)
        {
            // SCI FI UI Elements look: dark fill inside the frame, frame in the panel's colour (refreshed in Refresh)
            p.outline = cut ? LeanSkin.SciFiCutPanel(bgImage, edge) : LeanSkin.SciFiPanel(bgImage, edge);
        }
        else
        {
            // Lean GUI look: rounded panel, soft shadow, outline in the panel's colour
            LeanSkin.MakeRounded(bgImage, 22f);
            p.outline = LeanSkin.Decorate(bgImage, edge, 22f);
        }

        // coloured strip along the top so each panel is recognisable at a glance
        var bar = new GameObject("Accent", typeof(RectTransform));
        bar.transform.SetParent(canvasGo.transform, false);
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = new Vector2(0f, 1f);
        brt.anchorMax = new Vector2(1f, 1f);
        brt.pivot = new Vector2(0.5f, 1f);
        bool lean = LeanSkin.Available;
        brt.sizeDelta = lean ? new Vector2(-44f, 8f) : new Vector2(0f, 8f);   // inside the rounded corners
        brt.anchoredPosition = lean ? new Vector2(0f, -9f) : Vector2.zero;
        var barImage = bar.AddComponent<Image>();
        barImage.color = accent;
        p.bar = barImage;
        if (lean && UiTheme.Get().pill != null)
        {
            barImage.sprite = UiTheme.Get().pill;
            barImage.type = Image.Type.Sliced;
            barImage.pixelsPerUnitMultiplier = 52f / 4f;
        }
        if (sciFi) barImage.enabled = false;              // the frame's header tab marks the panel instead

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(canvasGo.transform, false);
        Stretch((RectTransform)textGo.transform, 26f);
        ((RectTransform)textGo.transform).offsetMax = new Vector2(-26f, -30f);   // below the strip
        if (sciFi)
        {
            Vector4 ins = Insets(pixels, cut);             // inside the frame's inner line
            ((RectTransform)textGo.transform).offsetMin = new Vector2(ins.x + 18f, ins.w + 14f);
            ((RectTransform)textGo.transform).offsetMax = new Vector2(-(ins.y + 18f), -(ins.z + 8f));
        }
        p.text = textGo.AddComponent<TextMeshProUGUI>();
        p.text.color = textColor;
        p.text.alignment = TextAlignmentOptions.TopLeft;
        p.text.enableAutoSizing = true;
        p.text.fontSizeMin = textSizeMin;
        p.text.fontSizeMax = Mathf.Max(maxFontSize, textSizeMax) * (sciFi ? 0.75f : 0.85f);   // a little smaller, with more room between lines (smaller again inside the sci-fi frame)
        p.text.richText = true;
        p.text.overflowMode = TextOverflowModes.Truncate;   // never spills out of the panel
        p.text.lineSpacing = 8f;
        p.text.textWrappingMode = TextWrappingModes.NoWrap;   // set per refresh (see Refresh)
        p.text.text = "";
        return p;
    }

    /// <summary>Space the sci-fi frame takes on each side (left, right, top, bottom; canvas pixels); zero for the Lean GUI look.</summary>
    static Vector4 Insets(Vector2 pixels, bool cut = true)
    {
        if (!LeanSkin.SciFi) return Vector4.zero;
        return cut && LeanSkin.SciFiCut ? LeanSkin.SciFiCutInsets(pixels) : LeanSkin.SciFiInsets(pixels);
    }

    static void Stretch(RectTransform r, float margin)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(margin, margin);
        r.offsetMax = new Vector2(-margin, -margin);
    }

    void LateUpdate()
    {
        if (group == null) return;
        if (toggleAll.WasPressedThisFrame()) show = !show;
        if (togglePos.WasPressedThisFrame()) showPositionPanel = !showPositionPanel;
        if (toggleEv.WasPressedThisFrame()) showEventsPanel = !showEventsPanel;
        if (toggleTime.WasPressedThisFrame()) showTimingPanel = !showTimingPanel;
        if (toggleMap.WasPressedThisFrame()) showMapPanel = !showMapPanel;
        if (togglePower.WasPressedThisFrame()) showPowerPanel = !showPowerPanel;
        if (toggleGraph.WasPressedThisFrame() && PowerFeed.Active) PowerFeed.ToggleGraph();
        if (homeKey.WasPressedThisFrame()) Home();
        UpdateXButton();

        // POWER DATA on/off (pause menu): five panels evenly spaced, or the usual four.
        bool advanced = PowerFeed.Active;
        if (advanced != fiveLayout) ApplyLayout(advanced);

        if (rig == null) rig = VRViewRig.Instance;
        bool onboard = rig != null && rig.CurrentView == VRViewRig.View.Onboard;
        bool visible = show && (!onboard || showInOnboardView);
        SetVisible(posPanel, visible && showPositionPanel);
        SetVisible(evPanel, visible && showEventsPanel);
        SetVisible(timePanel, visible && showTimingPanel);
        SetVisible(mapPanel, visible && showMapPanel);
        SetVisible(powerPanel, visible && showPowerPanel && fiveLayout);

        Camera cam = ViewFocus.Get(rig);
        bool cockpit = onboard && ViewFocus.Override == null && cam != null;
        if (visible)
        {
            if (cockpit)
            {
                // Cockpit layout: around the eye, in the satellite's mount frame (forward = imager).
                group.SetPositionAndRotation(cam.transform.position, rig.transform.rotation);
            }
            else
            {
                // The whole group sits on the satellite and turns to face the viewer.
                Vector3 up = rig != null ? rig.transform.up : Vector3.up;
                group.position = satellite.position;
                if (cam != null && !FreezeFacing)
                {
                    Vector3 away = group.position - cam.transform.position;   // canvases face the camera
                    if (away.sqrMagnitude > 1e-6f) group.rotation = Quaternion.LookRotation(away, up);
                }
            }
        }

        UpdateGrab(visible ? cam : null, cockpit);
        if (!visible) return;

        foreach (Panel p in allPanels) { if (cockpit) PlaceOnboard(p); else PlaceOrbit(p); }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + refreshSeconds;
            if (graph != null) graph.SetShown(PowerFeed.ShowGraph);
            foreach (Panel p in allPanels) Refresh(p);
            if (map != null && mapPanel.canvas.enabled) map.Redraw();
            if (graph != null && powerPanel.canvas.enabled) graph.Redraw(PowerFeed.Instance);
        }
    }

    /// <summary>0 = position & attitude, 1 = events & satellite, 2 = timing & playback, 3 = ground track map,
    /// 4 = power (POWER DATA setting only).</summary>
    Panel ByIndex(int i)
    {
        return i == 0 ? posPanel : i == 1 ? evPanel : i == 2 ? timePanel : i == 3 ? mapPanel : i == 4 ? powerPanel : null;
    }

    // ---- layouts ----------------------------------------------------------------------

    // Corner of the pentagon each panel takes in the five-panel layout (degrees, 90 = straight up):
    // timing on top, position and events either side, the map and power below.
    static readonly float[] PentagonAngle = { 162f, 18f, 90f, 234f, 306f };

    /// <summary>Switch between the usual four-panel layout and the five-panel one (POWER DATA on). Panels
    /// that were moved by hand go back to their places in the new layout.</summary>
    void ApplyLayout(bool five)
    {
        fiveLayout = five;
        if (allPanels.Length < 5) return;
        if (five)
        {
            Vector3[] pos = FiveLayoutPositions();
            for (int i = 0; i < 5; i++)
            {
                Panel p = allPanels[i];
                float a = PentagonAngle[i] * Mathf.Deg2Rad;
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                p.homeOrbitPos = pos[i];
                p.homeOrbitRot = Quaternion.Euler(0f, sidePanelAngle * cos, 0f);   // the side ones turn in toward you
                p.onboardYaw = onboardSideYaw * cos;
                p.onboardPitch = sin >= 0f ? onboardTopPitch * sin : Mathf.Abs(onboardMapPitch) * sin;
            }
        }
        else
        {
            foreach (Panel p in allPanels)
            {
                p.homeOrbitPos = p.standardPos;
                p.homeOrbitRot = p.standardRot;
                p.onboardYaw = p.standardYaw;
                p.onboardPitch = p.standardPitch;
            }
        }
        Home();
    }

    // Panel centres on an oval round the satellite, one per pentagon corner. The oval starts small and
    // grows until no two panels overlap and none covers the satellite, whatever the panel sizes are.
    Vector3[] FiveLayoutPositions()
    {
        var half = new Vector2[5];
        for (int i = 0; i < 5; i++)
        {
            RectTransform rt = (RectTransform)allPanels[i].root;
            half[i] = rt.sizeDelta * Upp * 0.5f;
        }
        float clear = Mathf.Max(1.3f, sideGap), m = fiveLayoutMargin;
        var c = new Vector2[5];
        float r = 1.5f;
        for (int iter = 0; iter < 300; iter++)
        {
            for (int i = 0; i < 5; i++)
            {
                float a = PentagonAngle[i] * Mathf.Deg2Rad;
                c[i] = new Vector2(Mathf.Cos(a) * r * fiveLayoutAspect, Mathf.Sin(a) * r);
            }
            bool ok = true;
            for (int i = 0; i < 5 && ok; i++)
            {
                if (Mathf.Abs(c[i].x) < half[i].x + clear && Mathf.Abs(c[i].y) < half[i].y + clear) ok = false;
                for (int j = i + 1; j < 5 && ok; j++)
                    if (Mathf.Abs(c[i].x - c[j].x) < half[i].x + half[j].x + m &&
                        Mathf.Abs(c[i].y - c[j].y) < half[i].y + half[j].y + m) ok = false;
            }
            if (ok) break;
            r *= 1.03f;
        }
        var pos = new Vector3[5];
        for (int i = 0; i < 5; i++) pos[i] = new Vector3(c[i].x, c[i].y, 0f);
        return pos;
    }

    void PlaceOnboard(Panel p)
    {
        if (p.onboardMoved)
        {
            p.root.localPosition = p.onboardPos;
            p.root.localRotation = p.onboardRot;
        }
        else
        {
            Quaternion r = Quaternion.Euler(-p.onboardPitch, p.onboardYaw, 0f);
            Vector3 dir = r * Vector3.forward;
            p.root.localPosition = dir * onboardDistance;
            p.root.localRotation = r;                 // faces away from the eye = readable from it
        }
        p.root.localScale = Vector3.one * Upp * onboardScale;
    }

    // ---- moving the panels ----------------------------------------------------------

    /// <summary>Put every panel back where it started (both the orbit and the onboard layout).</summary>
    public void Home()
    {
        ReleaseAll();
        foreach (Panel p in allPanels)
        {
            if (p == null) continue;
            p.orbitPos = p.homeOrbitPos;
            p.orbitRot = p.homeOrbitRot;
            p.onboardMoved = false;
        }
    }

    // X: a short press toggles the panels (on release); holding it sends them home.
    void UpdateXButton()
    {
        if (toggleX.WasPressedThisFrame()) { xDownTime = Time.unscaledTime; xHomed = false; }
        if (xDownTime < 0f) return;
        if (!xHomed && toggleX.IsPressed() && Time.unscaledTime - xDownTime >= homeHoldSeconds)
        {
            xHomed = true;
            show = true;
            Home();
        }
        if (toggleX.WasReleasedThisFrame() || !toggleX.IsPressed())
        {
            if (!xHomed) show = !show;
            xDownTime = -1f;
        }
    }

    bool GrabAllowed
    {
        get
        {
            if (!allowGrab || FreezeFacing) return false;                 // the tour frames the panels itself
            if (TutorialController.Instance != null) return false;        // tour mode: clicks go to the tour
            if (PauseMenu.Instance != null && PauseMenu.Instance.IsOpen) return false;
            return true;
        }
    }

    void ReleaseAll()
    {
        if (leftHand != null) leftHand.held = leftHand.hover = null;
        if (rightHand != null) rightHand.held = rightHand.hover = null;
        mouseHeld = null;
    }

    void UpdateGrab(Camera cam, bool cockpit)
    {
        bool allowed = cam != null && GrabAllowed;
        if (!allowed) ReleaseAll();
        bool xr = XRSettings.isDeviceActive;

        UpdateHand(leftHand, allowed && xr, cam, cockpit);
        UpdateHand(rightHand, allowed && xr, cam, cockpit);
        UpdateMouse(allowed && !xr, cam, cockpit);

        leftOnPanel = leftHand.hover != null || leftHand.held != null;
        rightOnPanel = rightHand.hover != null || rightHand.held != null;
    }

    void UpdateHand(Hand h, bool active, Camera cam, bool cockpit)
    {
        if (h.laser != null) h.laser.enabled = false;
        if (!active) { h.held = h.hover = null; return; }

        Ray ray;
        Vector3 handPos;
        Quaternion handRot;
        if (!HandPose(h, cam, out ray, out handPos, out handRot)) { h.held = h.hover = null; return; }

        if (h.held != null && !h.held.canvas.enabled) h.held = null;
        if (h.held != null && !h.grip.IsPressed()) h.held = null;

        float dist = 0f;
        h.hover = h.held == null ? Pick(ray, out dist) : null;

        if (h.held == null && h.hover != null && h.grip.WasPressedThisFrame() && !HeldByOther(h.hover, h))
        {
            h.held = h.hover;
            h.hover = null;
            h.heldOffset = Quaternion.Inverse(handRot) * (h.held.root.position - handPos);
        }

        Vector3 end = ray.GetPoint(dist);
        if (h.held != null)
        {
            Vector3 target = handPos + handRot * h.heldOffset;
            MovePanel(h.held, target, cam, cockpit);
            end = target;
        }

        if (h.laser != null && (h.held != null || h.hover != null))
        {
            h.laser.enabled = true;
            h.laser.SetPosition(0, ray.origin);
            h.laser.SetPosition(1, end);
        }
    }

    // Controller pose in world space. The controllers share the head camera's tracking space
    // (the camera's parent), so their poses are turned into world space with it.
    bool HandPose(Hand h, Camera cam, out Ray ray, out Vector3 pos, out Quaternion rot)
    {
        ray = default(Ray); pos = Vector3.zero; rot = Quaternion.identity;
        Transform space = cam.transform.parent;
        if (space == null || h.pos.activeControl == null || h.rot.activeControl == null) return false;

        pos = space.TransformPoint(VRViewRig.HandPoint(h.pos.ReadValue<Vector3>()));
        rot = space.rotation * h.rot.ReadValue<Quaternion>();
        Vector3 aimPos = pos;
        Quaternion aimRot = rot;
        if (h.aimPos.activeControl != null && h.aimRot.activeControl != null)
        {
            aimPos = space.TransformPoint(VRViewRig.HandPoint(h.aimPos.ReadValue<Vector3>()));
            aimRot = space.rotation * h.aimRot.ReadValue<Quaternion>();
        }
        ray = new Ray(aimPos, aimRot * Vector3.forward);
        return true;
    }

    void UpdateMouse(bool active, Camera cam, bool cockpit)
    {
        Mouse m = Mouse.current;
        if (!active || m == null) { mouseHeld = null; return; }
        if (mouseHeld != null && (!m.leftButton.isPressed || !mouseHeld.canvas.enabled)) mouseHeld = null;

        Ray ray = cam.ScreenPointToRay(m.position.ReadValue());
        if (mouseHeld == null && m.leftButton.wasPressedThisFrame)
        {
            float dist;
            Panel p = Pick(ray, out dist);
            if (p != null)
            {
                mouseHeld = p;
                mouseDist = dist;
                mouseOffset = p.root.position - ray.GetPoint(dist);
            }
        }
        if (mouseHeld != null) MovePanel(mouseHeld, ray.GetPoint(mouseDist) + mouseOffset, cam, cockpit);
    }

    bool HeldByOther(Panel p, Hand h)
    {
        Hand other = h == leftHand ? rightHand : leftHand;
        return other.held == p || mouseHeld == p;
    }

    // Closest visible panel the ray passes through.
    Panel Pick(Ray ray, out float dist)
    {
        Panel best = null;
        dist = grabRayLength;
        foreach (Panel p in allPanels)
        {
            float d;
            if (HitPanel(p, ray, out d) && d < dist) { best = p; dist = d; }
        }
        return best;
    }

    bool HitPanel(Panel p, Ray ray, out float dist)
    {
        dist = 0f;
        if (p == null || !p.canvas.enabled) return false;
        Transform t = p.root;
        var plane = new Plane(t.forward, t.position);
        if (!plane.Raycast(ray, out dist) || dist > grabRayLength) return false;
        Vector3 local = t.InverseTransformPoint(ray.GetPoint(dist));
        return ((RectTransform)t).rect.Contains(new Vector2(local.x, local.y));
    }

    // Put a panel at a world position, turned to face the viewer, and remember it in the
    // layout that is showing (around the satellite, or the onboard cockpit).
    void MovePanel(Panel p, Vector3 worldPos, Camera cam, bool cockpit)
    {
        Vector3 up = rig != null ? rig.transform.up : Vector3.up;
        Vector3 away = worldPos - cam.transform.position;
        Quaternion worldRot = away.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(away, up) : p.root.rotation;
        Vector3 localPos = group.InverseTransformPoint(worldPos);
        Quaternion localRot = Quaternion.Inverse(group.rotation) * worldRot;
        if (cockpit)
        {
            p.onboardMoved = true;
            p.onboardPos = localPos;
            p.onboardRot = localRot;
        }
        else
        {
            p.orbitPos = localPos;
            p.orbitRot = localRot;
        }
    }

    void PlaceOrbit(Panel p)
    {
        p.root.localPosition = p.orbitPos;
        p.root.localRotation = p.orbitRot;
        p.root.localScale = Vector3.one * Upp;
    }

    /// <summary>True while the panels stay turned the way FaceAndFreeze left them (the tutorial uses this,
    /// so its camera, which frames the panels, doesn't chase them round in circles).</summary>
    public bool FreezeFacing { get; private set; }

    /// <summary>Turn the panels to face a point once, then keep them still until Unfreeze.</summary>
    public void FaceAndFreeze(Vector3 viewer)
    {
        FreezeFacing = true;
        if (group == null || satellite == null) return;
        Vector3 up = rig != null ? rig.transform.up : (VRViewRig.Instance != null ? VRViewRig.Instance.transform.up : Vector3.up);
        group.position = satellite.position;
        Vector3 away = group.position - viewer;
        if (away.sqrMagnitude < 1e-6f) return;
        // Keep the panels' up as close to the rig's up as possible (never turned on their side).
        Vector3 upFlat = Vector3.ProjectOnPlane(up, away.normalized);
        if (upFlat.sqrMagnitude < 1e-4f) upFlat = Vector3.ProjectOnPlane(Vector3.forward, away.normalized);
        group.rotation = Quaternion.LookRotation(away, upFlat);
    }

    public void Unfreeze() { FreezeFacing = false; }

    /// <summary>The trailer recorder: move panel i to a world position, as a controller grab would.</summary>
    public void VideoMove(int i, Vector3 worldPos, Camera cam)
    {
        Panel p = ByIndex(i);
        if (p == null || cam == null || group == null) return;
        MovePanel(p, worldPos, cam, false);
    }

    public RectTransform GetPanelRect(int i)
    {
        Panel p = ByIndex(i);
        return p != null ? (RectTransform)p.root : null;
    }

    public TMP_Text GetPanelText(int i)
    {
        Panel p = ByIndex(i);
        return p != null ? p.text : null;
    }

    static void SetVisible(Panel p, bool on)
    {
        if (p != null && p.canvas.enabled != on) p.canvas.enabled = on;
    }

    static void Refresh(Panel p)
    {
        if (p == null || !p.canvas.enabled) return;
        // Wrap long rows so the text can be big; the guided tour needs one row per line.
        bool tour = TutorialController.Instance != null;
        if (p.owner != null)
        {
            // the tour highlights whole rows, so it needs one row per line, except on the power panel (shown whole)
            bool rows = tour && p.index != 4;
            p.text.textWrappingMode = p.owner.wrapLongLines && !rows && p.index != 3   // the map's header is one line above the map
                ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            p.text.fontSizeMin = rows ? 8f : p.owner.textSizeMin * (LeanSkin.SciFi ? 0.8f : 1f);   // the sci-fi frame leaves a little less room
        }
        Color accent = Palette.PanelAccent(p.index, p.accent);   // standard or colour-blind safe
        if (p.bar != null) p.bar.color = accent;
        if (p.outline != null) { Color e = accent; e.a = 0.85f; p.outline.color = e; }
        string title = "<b><color=#" + ColorUtility.ToHtmlStringRGB(accent) + ">" + Loc.T(p.titleKey) + "</color></b>";
        string body;
        try { body = p.body(); }
        catch (Exception e) { body = e.Message; }
        p.text.text = title + "\n" + body;
    }
}
