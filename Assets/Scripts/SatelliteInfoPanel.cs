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
//  ORBIT view:   the panels sit around the satellite (10 units away) and turn to face you.
//  ONBOARD view: you are inside the satellite, so the panels move to a "cockpit" layout
//                around your eyes instead: position on the left, events on the right, timing
//                above, all facing you and leaving the view straight ahead (the Earth) clear.
//                They are fixed to the satellite, so turn your head (or the stick) to read them.
//                Untick "Show In Onboard View" to hide them there.
//  Toggles:  X (left controller) or I = all panels;  keys 1 / 2 / 3 / 4 = position / events / timing / map.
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
    public bool showInOnboardView = false;
    public float refreshSeconds = 0.25f;

    [Header("Layout (units, in the viewer's frame)")]
    public float sideGap = 1.3f;            // space between the satellite and the side panels
    public float sidePanelHeight = 0.3f;    // vertical centre of the side panels
    public float topPanelHeight = 2.7f;     // vertical centre of the timing panel
    public float sidePanelAngle = 18f;      // side panels turn in toward you (degrees)
    public float mapPanelDrop = 1.25f;      // gap between the satellite and the top of the map panel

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
        public int index;                    // 0 position, 1 events, 2 timing, 3 map
        public SatelliteInfoPanel owner;
        public Image outline, bar;
        public Func<string> body;
        public Vector3 orbitPos, homeOrbitPos;
        public Quaternion orbitRot, homeOrbitRot;
        public float onboardYaw, onboardPitch;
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
    Panel posPanel, evPanel, timePanel, mapPanel;
    GroundTrackMap map;
    float nextRefresh;
    InputAction toggleAll, toggleX, togglePos, toggleEv, toggleTime, toggleMap, homeKey;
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
            return new[] { toggleAll, toggleX, togglePos, toggleEv, toggleTime, toggleMap, homeKey,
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
        map.Build((RectTransform)mapPanel.root, 92f, 96f, 22f);   // header / three-line key / sides
        mapPanel.body = map.InfoLine;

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
        // Lean GUI look: rounded panel, soft shadow, outline in the panel's colour
        LeanSkin.MakeRounded(bgImage, 22f);
        Color edge = accent; edge.a = 0.85f;
        p.outline = LeanSkin.Decorate(bgImage, edge, 22f);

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

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(canvasGo.transform, false);
        Stretch((RectTransform)textGo.transform, 26f);
        ((RectTransform)textGo.transform).offsetMax = new Vector2(-26f, -30f);   // below the strip
        p.text = textGo.AddComponent<TextMeshProUGUI>();
        p.text.color = textColor;
        p.text.alignment = TextAlignmentOptions.TopLeft;
        p.text.enableAutoSizing = true;
        p.text.fontSizeMin = textSizeMin;
        p.text.fontSizeMax = Mathf.Max(maxFontSize, textSizeMax) * 0.85f;   // a little smaller, with more room between lines
        p.text.richText = true;
        p.text.overflowMode = TextOverflowModes.Truncate;   // never spills out of the panel
        p.text.lineSpacing = 8f;
        p.text.textWrappingMode = TextWrappingModes.NoWrap;   // set per refresh (see Refresh)
        p.text.text = "";
        return p;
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
        if (homeKey.WasPressedThisFrame()) Home();
        UpdateXButton();

        if (rig == null) rig = VRViewRig.Instance;
        bool onboard = rig != null && rig.CurrentView == VRViewRig.View.Onboard;
        bool visible = show && (!onboard || showInOnboardView);
        SetVisible(posPanel, visible && showPositionPanel);
        SetVisible(evPanel, visible && showEventsPanel);
        SetVisible(timePanel, visible && showTimingPanel);
        SetVisible(mapPanel, visible && showMapPanel);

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

        if (cockpit) { PlaceOnboard(posPanel); PlaceOnboard(evPanel); PlaceOnboard(timePanel); PlaceOnboard(mapPanel); }
        else { PlaceOrbit(posPanel); PlaceOrbit(evPanel); PlaceOrbit(timePanel); PlaceOrbit(mapPanel); }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + refreshSeconds;
            Refresh(posPanel);
            Refresh(evPanel);
            Refresh(timePanel);
            Refresh(mapPanel);
            if (map != null && mapPanel.canvas.enabled) map.Redraw();
        }
    }

    /// <summary>0 = position & attitude, 1 = events & satellite, 2 = timing & playback, 3 = ground track map.</summary>
    Panel ByIndex(int i) { return i == 0 ? posPanel : i == 1 ? evPanel : i == 2 ? timePanel : i == 3 ? mapPanel : null; }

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
        foreach (Panel p in new[] { posPanel, evPanel, timePanel, mapPanel })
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

        pos = space.TransformPoint(h.pos.ReadValue<Vector3>());
        rot = space.rotation * h.rot.ReadValue<Quaternion>();
        Vector3 aimPos = pos;
        Quaternion aimRot = rot;
        if (h.aimPos.activeControl != null && h.aimRot.activeControl != null)
        {
            aimPos = space.TransformPoint(h.aimPos.ReadValue<Vector3>());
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
        foreach (Panel p in new[] { posPanel, evPanel, timePanel, mapPanel })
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
            p.text.textWrappingMode = p.owner.wrapLongLines && !tour && p.index != 3   // the map's header is one line above the map
                ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            p.text.fontSizeMin = tour ? 8f : p.owner.textSizeMin;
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
