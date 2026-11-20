using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// =====================================================================================
//  SunEarthIndicators — dotted lines from the satellite to the Sun, to the Earth and to the
//  ground station it is talking to, each with a small label.
//
//  Toggle:  tap Y on the left controller,  or the L key (all lines at once).
//  * The Earth line hides itself in the onboard view (you are looking straight at the Earth)
//    and in the PANELS FIXED and SATELLITE FIXED cameras.
//  * The green ground station line only appears while the satellite is in contact. It ends on
//    a pulsing marker on the station, and the label says which station and CONNECTED.
//    Station positions come from the Ground Stations list below (name, latitude, longitude):
//    add a row there if the simulator reports a station that isn't listed.
//  * The magenta velocity arrow points the way the satellite is travelling (from the
//    simulator's ECI velocity). It has its own toggle: V key, or hold Y on the left controller.
//    It is also hidden whenever L / Y hides all lines.
//  Sun, Earth and velocity are short, thin direction arrows (Direction Length, ~10 units out).
//  The ground station line still runs all the way to the station and gets wider toward the
//  far end so it stays visible hundreds of units away.
//  * Satellite axes: three short solid arrows (STANDARD and ADVANCED info alike),
//    half the length of the others, show which way the satellite points: orange = imager (body +Z), red = body +X, white = body +Y. Hidden on board
//    and with L / Y.
// =====================================================================================

[DefaultExecutionOrder(110)]   // after VRLinkClient (50) and VRViewRig (100)
public class SunEarthIndicators : MonoBehaviour
{
    [Header("References")]
    public Transform satellite;
    public Transform earth;
    public Transform sun;
    public VRLinkClient link;              // optional: altitude / eclipse in the labels
    public VRViewRig rig;                  // optional: which camera the labels face

    [Header("Behaviour")]
    public bool show = true;
    public bool showLabels = true;
    public bool stopAtEarthSurface = true;
    public bool stopAtSunSurface = true;
    public bool hideEarthLineOnboard = true;   // the onboard camera already looks at the Earth
    public bool hideEarthLinePanelsFixed = true;   // no Earth arrow in the PANELS FIXED camera
    public bool hideEarthLineSatelliteFixed = true;   // ...nor in SATELLITE FIXED (it looks straight down at the Earth)

    [System.Serializable]
    public class GroundStation
    {
        public string name;
        public float latDeg, lonDeg;            // north + / east +
        public GroundStation(string n, float lat, float lon) { name = n; latDeg = lat; lonDeg = lon; }
    }

    [Header("Ground stations (line shown only while in contact)")]
    public bool showStationLine = true;
    public Color stationColor = new Color(0.40f, 1.00f, 0.50f, 1f);
    public float stationMarkerSize = 0.02f;     // fraction of the distance to the station
    public GroundStation[] stations =
    {
        new GroundStation("Iqaluit", 63.75f, -68.52f),
        new GroundStation("Inuvik", 68.32f, -133.55f),
        new GroundStation("O'Higgins", -63.32f, -57.90f),
        new GroundStation("Troll", -72.01f, 2.54f),
        new GroundStation("Svalbard", 78.23f, 15.39f),
        new GroundStation("Saskatoon", 52.13f, -106.63f),
        new GroundStation("Gatineau", 45.58f, -75.81f),
        new GroundStation("Kiruna", 67.86f, 20.96f),
    };

    [Header("Velocity (direction of travel)")]
    public bool showVelocity = true;
    public Color velocityColor = new Color(1f, 0.35f, 0.85f, 1f);
    public float arrowHeadLength = 0.6f;
    public float arrowHeadWidth = 0.25f;

    [Header("Direction arrows (Sun, Earth, velocity)")]
    public float directionLength = 10f;     // units out from the satellite; they show direction only
    public float directionLineWidth = 0.02f;

    [Header("Look")]
    public Material lineMaterial;          // Sprites/Default is fine
    public Color sunColor = new Color(1f, 0.82f, 0.2f, 1f);
    public Color earthColor = new Color(0.35f, 0.75f, 1f, 1f);
    public float lineWidth = 0.05f;        // width next to the satellite
    public float maxWidthGrowth = 60f;     // far end can be up to this many times wider
    public float dashLength = 0.4f;        // length of one dash (the gap is the same)
    public float startOffset = 0.8f;       // start the line just outside the satellite box
    public float labelDistance = 6f;       // labels sit this far from the satellite along each line
    public float labelFontSize = 4f;

    [Header("Satellite axes (standard info only)")]
    public bool showBodyAxes = true;
    [Range(0.1f, 1f)] public float bodyAxisLengthFraction = 0.5f;   // of Direction Length
    public Color imagerAxisColor = new Color(1f, 0.55f, 0.25f, 1f);
    public Color xAxisColor = new Color(1f, 0.33f, 0.33f, 1f);
    public Color yAxisColor = new Color(0.9f, 0.9f, 0.9f, 1f);

    LineRenderer[] axisLines, axisHeads;
    TextMeshPro[] axisLabels;

    LineRenderer sunLine, earthLine, stationLine, velocityLine, velocityHead;
    TextMeshPro sunLabel, earthLabel, stationLabel, velocityLabel;
    Transform stationMarker;
    Material markerMat, headMat;
    string warnedStation;
    InputAction toggleAction, velocityToggleAction, yButton;
    float yDownTime = -1f;
    bool yHeld;
    [Tooltip("Hold Y this long to toggle the velocity arrow instead of the Sun / Earth lines.")]
    public float velocityHoldSeconds = 0.6f;
    Vector3 lastEarthPos, lastVelDir;
    bool haveLastEarth;
    Material runtimeMat;
    Texture2D dashTexture;

    public Transform SunLabel { get { return sunLabel != null ? sunLabel.transform : null; } }
    public Transform EarthLabel { get { return earthLabel != null ? earthLabel.transform : null; } }

    /// <summary>The station the satellite is talking to right now, or null.</summary>
    public string ConnectedStation
    {
        get
        {
            VRState f = link != null ? link.LatestFrame : null;
            return f != null && f.mission != null && f.mission.in_contact && !string.IsNullOrEmpty(f.mission.ground_station)
                ? f.mission.ground_station : null;
        }
    }

    void Awake()
    {
        toggleAction = new InputAction("Toggle Sun/Earth Lines", InputActionType.Button);
        toggleAction.AddBinding("<Keyboard>/l");

        velocityToggleAction = new InputAction("Toggle Velocity Arrow", InputActionType.Button);
        velocityToggleAction.AddBinding("<Keyboard>/v");

        // Y (left controller): tap = Sun / Earth lines, hold = velocity arrow.
        yButton = new InputAction("Vectors (Y)", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
    }

    void OnEnable() { toggleAction.Enable(); velocityToggleAction.Enable(); yButton.Enable(); }
    void OnDisable() { toggleAction.Disable(); velocityToggleAction.Disable(); yButton.Disable(); yDownTime = -1f; }

    // Y: a short press toggles the Sun / Earth lines (on release); holding it toggles the velocity arrow.
    void UpdateYButton()
    {
        if (yButton.WasPressedThisFrame()) { yDownTime = Time.unscaledTime; yHeld = false; }
        if (yDownTime < 0f) return;
        if (!yHeld && yButton.IsPressed() && Time.unscaledTime - yDownTime >= velocityHoldSeconds)
        {
            yHeld = true;
            showVelocity = !showVelocity;
        }
        if (yButton.WasReleasedThisFrame() || !yButton.IsPressed())
        {
            if (!yHeld) show = !show;
            yDownTime = -1f;
        }
    }

    void OnDestroy()
    {
        toggleAction.Dispose();
        velocityToggleAction.Dispose();
        yButton.Dispose();
        if (runtimeMat != null) Destroy(runtimeMat);
        if (dashTexture != null) Destroy(dashTexture);
        if (markerMat != null) Destroy(markerMat);
        if (headMat != null) Destroy(headMat);
    }

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (link != null)
        {
            if (satellite == null) satellite = link.satellite;
            if (earth == null) earth = link.earth;
            if (sun == null) sun = link.sun;
        }
        if (satellite == null || earth == null || sun == null)
        {
            Debug.LogError("SunEarthIndicators: assign satellite, earth and sun.");
            enabled = false;
            return;
        }

        // Half-on / half-off texture tiled along the line = dashes.
        dashTexture = new Texture2D(16, 2, TextureFormat.RGBA32, false);
        dashTexture.wrapModeU = TextureWrapMode.Repeat;
        dashTexture.wrapModeV = TextureWrapMode.Clamp;
        dashTexture.filterMode = FilterMode.Bilinear;
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 2; y++)
                dashTexture.SetPixel(x, y, x < 8 ? Color.white : new Color(1f, 1f, 1f, 0f));
        dashTexture.Apply();

        runtimeMat = new Material(lineMaterial != null ? lineMaterial : new Material(Shader.Find("Sprites/Default")));
        runtimeMat.mainTexture = dashTexture;

        sunLine = MakeLine("Sun Line", sunColor);
        earthLine = MakeLine("Earth Line", earthColor);
        sunLabel = MakeLabel("Sun Label", sunColor);
        earthLabel = MakeLabel("Earth Label", earthColor);
        stationLine = MakeLine("Ground Station Line", stationColor);
        stationLabel = MakeLabel("Ground Station Label", stationColor);

        velocityLine = MakeLine("Velocity Line", velocityColor);
        velocityLabel = MakeLabel("Velocity Label", velocityColor);
        // Arrow head: a solid line that tapers from full width to a point.
        velocityHead = MakeLine("Velocity Arrow Head", velocityColor);
        headMat = new Material(Shader.Find("Sprites/Default"));
        velocityHead.sharedMaterial = headMat;
        velocityHead.textureMode = LineTextureMode.Stretch;
        velocityHead.startWidth = arrowHeadWidth;
        velocityHead.endWidth = 0f;

        // Satellite body axes: solid lines with arrow heads.
        Color[] axisColors = { imagerAxisColor, xAxisColor, yAxisColor };
        string[] axisNames = { "Imager", "+X", "+Y" };
        axisLines = new LineRenderer[3];
        axisHeads = new LineRenderer[3];
        axisLabels = new TextMeshPro[3];
        for (int i = 0; i < 3; i++)
        {
            axisLines[i] = MakeLine("Body Axis " + axisNames[i], axisColors[i]);
            axisLines[i].sharedMaterial = headMat;
            axisLines[i].textureMode = LineTextureMode.Stretch;
            axisHeads[i] = MakeLine("Body Axis Head " + axisNames[i], axisColors[i]);
            axisHeads[i].sharedMaterial = headMat;
            axisHeads[i].textureMode = LineTextureMode.Stretch;
            axisLabels[i] = MakeLabel("Body Axis Label " + axisNames[i], axisColors[i]);
            axisLabels[i].fontSize = labelFontSize * 0.6f;
        }

        GameObject m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        m.name = "Ground Station Marker";
        Destroy(m.GetComponent<Collider>());
        m.transform.SetParent(transform, false);
        markerMat = new Material(Shader.Find("Sprites/Default"));
        markerMat.color = stationColor;
        var mr = m.GetComponent<MeshRenderer>();
        mr.sharedMaterial = markerMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        stationMarker = m.transform;
        stationMarker.gameObject.SetActive(false);
    }

    LineRenderer MakeLine(string name, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.sharedMaterial = runtimeMat;
        lr.textureMode = LineTextureMode.Tile;
        lr.textureScale = new Vector2(1f / (2f * dashLength), 1f);   // one dash + one gap per 2*dashLength
        lr.startColor = c;
        lr.endColor = c;
        lr.alignment = LineAlignment.View;
        lr.numCapVertices = 0;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    TextMeshPro MakeLabel(string name, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = labelFontSize;
        t.color = c;
        t.alignment = TextAlignmentOptions.Center;
        t.rectTransform.sizeDelta = new Vector2(8f, 2f);
        t.text = "";
        return t;
    }

    int paletteVersion = -1;

    // Colours from the inspector, or the colour-blind safe palette (ColourSettings). In that mode the
    // Sun and Earth arrows also get different dash lengths, so they differ by more than colour.
    void ApplyPalette()
    {
        paletteVersion = ColourSettings.Version;
        bool cb = ColourSettings.ColourBlind;
        Paint(sunLine, sunLabel, cb ? Palette.Sun : sunColor);
        Paint(earthLine, earthLabel, cb ? Palette.Earth : earthColor);
        Paint(stationLine, stationLabel, cb ? Palette.Station : stationColor);
        Paint(velocityLine, velocityLabel, cb ? Palette.Velocity : velocityColor);
        Paint(velocityHead, null, cb ? Palette.Velocity : velocityColor);
        if (markerMat != null) markerMat.color = cb ? Palette.Station : stationColor;
        Color[] axis = { cb ? Palette.Imager : imagerAxisColor, cb ? Palette.AxisX : xAxisColor, cb ? Palette.AxisY : yAxisColor };
        for (int i = 0; axisLines != null && i < axisLines.Length; i++)
        {
            Paint(axisLines[i], axisLabels[i], axis[i]);
            Paint(axisHeads[i], null, axis[i]);
        }
        sunLine.textureScale = new Vector2(1f / (2f * (cb ? dashLength * 2f : dashLength)), 1f);     // long dashes
        earthLine.textureScale = new Vector2(1f / (2f * (cb ? dashLength * 0.35f : dashLength)), 1f); // short dots
    }

    static void Paint(LineRenderer lr, TextMeshPro label, Color c)
    {
        if (lr != null) { lr.startColor = c; lr.endColor = c; }
        if (label != null) label.color = c;
    }

    void LateUpdate()
    {
        if (sunLine == null) return;
        if (paletteVersion != ColourSettings.Version) ApplyPalette();
        if (toggleAction.WasPressedThisFrame()) show = !show;
        if (velocityToggleAction.WasPressedThisFrame()) showVelocity = !showVelocity;
        UpdateYButton();

        if (rig == null) rig = VRViewRig.Instance;
        bool onboard = rig != null && rig.CurrentView == VRViewRig.View.Onboard;
        bool panelsFixed = rig != null && rig.CurrentView == VRViewRig.View.PanelsFixed;
        bool satFixed = rig != null && rig.CurrentView == VRViewRig.View.SatelliteFixed;
        bool showEarth = show && !(onboard && hideEarthLineOnboard) && !(panelsFixed && hideEarthLinePanelsFixed)
                         && !(satFixed && hideEarthLineSatelliteFixed);

        sunLine.enabled = show;
        earthLine.enabled = showEarth;
        bool labels = show && showLabels;
        sunLabel.gameObject.SetActive(labels);
        earthLabel.gameObject.SetActive(labels && showEarth);

        Vector3 s = satellite.position;
        UpdateStation(s, labels);
        UpdateVelocity(s, labels);
        UpdateBodyAxes(s, labels, onboard);
        if (!show) return;

        Vector3 earthEnd = showEarth ? UpdateDirection(earthLine, s, earth, stopAtEarthSurface) : earth.position;
        Vector3 sunEnd = UpdateDirection(sunLine, s, sun, stopAtSunSurface);

        if (labels)
        {
            VRState f = link != null ? link.LatestFrame : null;
            earthLabel.text = Loc.T("earth");
            sunLabel.text = f != null && f.sun.in_eclipse
                ? Loc.T("sun") + "\n<size=70%>" + Loc.T("in_eclipse") + "</size>"
                : Loc.T("sun");
            if (showEarth) PlaceLabelAtTip(earthLabel, s, earthEnd);
            PlaceLabelAtTip(sunLabel, s, sunEnd);
        }
    }

    // ---- velocity (direction of travel) ---------------------------------------------

    void UpdateVelocity(Vector3 sat, bool labels)
    {
        Vector3 dir = VelocityDirection();
        bool on = show && showVelocity && dir != Vector3.zero;
        velocityLine.enabled = on;
        velocityHead.enabled = on;
        velocityLabel.gameObject.SetActive(on && labels);
        if (!on) return;

        Vector3 tip = sat + dir * Mathf.Max(directionLength, startOffset + arrowHeadLength + 0.1f);
        Vector3 headBase = tip - dir * arrowHeadLength;
        UpdateLineTo(velocityLine, sat, headBase);
        velocityLine.startWidth = directionLineWidth;   // fixed-length arrow: no far-end widening
        velocityLine.endWidth = directionLineWidth;
        velocityHead.SetPosition(0, headBase);
        velocityHead.SetPosition(1, tip);
        velocityHead.startWidth = arrowHeadWidth;
        velocityHead.endWidth = 0f;

        if (labels)
        {
            velocityLabel.text = Loc.T("velocity");
            PlaceLabelAtTip(velocityLabel, sat, tip);
        }
    }

    // ---- satellite body axes (standard info) -----------------------------------------

    void UpdateBodyAxes(Vector3 sat, bool labels, bool onboard)
    {
        bool on = show && showBodyAxes && !onboard;     // in STANDARD and ADVANCED info alike
        // Unity local +Y = body +Z (imager), local +X = body +X, local +Z = body +Y.
        Vector3[] dirs = { satellite.up, satellite.right, satellite.forward };
        float length = Mathf.Max(directionLength * bodyAxisLengthFraction, startOffset + arrowHeadLength + 0.1f);
        for (int i = 0; i < 3; i++)
        {
            axisLines[i].enabled = on;
            axisHeads[i].enabled = on;
            axisLabels[i].gameObject.SetActive(on && labels);
            if (!on) continue;

            Vector3 tip = sat + dirs[i] * length;
            Vector3 headBase = tip - dirs[i] * arrowHeadLength;
            UpdateLineTo(axisLines[i], sat, headBase);
            axisLines[i].startWidth = directionLineWidth;
            axisLines[i].endWidth = directionLineWidth;
            axisHeads[i].SetPosition(0, headBase);
            axisHeads[i].SetPosition(1, tip);
            axisHeads[i].startWidth = arrowHeadWidth;
            axisHeads[i].endWidth = 0f;
            if (labels)
            {
                axisLabels[i].text = i == 0 ? Loc.T("axis_imager") : i == 1 ? "+X" : "+Y";
                PlaceLabelAtTip(axisLabels[i], sat, tip);
            }
        }
    }

    // Unit direction of travel in Unity space, or zero if unknown.
    // The scene is satellite-centred with ECI axes (ECI x,y,z -> Unity x,z,y), so the ECI
    // velocity maps straight across. Without it, fall back to the Earth's apparent motion.
    Vector3 VelocityDirection()
    {
        VRState f = link != null ? link.LatestFrame : null;
        double[] v = f != null && f.orbit != null ? f.orbit.vel_eci_km_s : null;
        Vector3 earthPos = earth.position;
        if (v != null && v.Length >= 3)
        {
            Vector3 d = new Vector3((float)v[0], (float)v[2], (float)v[1]);
            if (d.sqrMagnitude > 1e-12f) lastVelDir = d.normalized;
        }
        else if (haveLastEarth)
        {
            Vector3 d = lastEarthPos - earthPos;   // Earth moves backwards past a fixed satellite
            if (d.sqrMagnitude > 1e-10f) lastVelDir = d.normalized;
        }
        lastEarthPos = earthPos;
        haveLastEarth = true;
        return lastVelDir;
    }

    // ---- ground station -------------------------------------------------------------

    void UpdateStation(Vector3 sat, bool labels)
    {
        string name = show && showStationLine ? ConnectedStation : null;
        GroundStation g = name != null ? FindStation(name) : null;
        bool on = g != null;
        stationLine.enabled = on;
        stationMarker.gameObject.SetActive(on);
        stationLabel.gameObject.SetActive(on && labels);
        if (!on) return;

        Vector3 end = StationPosition(g);
        UpdateLineTo(stationLine, sat, end);

        // pulsing marker on the station, sized so it stays visible from far away
        float dist = Vector3.Distance(sat, end);
        float pulse = 1f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
        stationMarker.position = end;
        stationMarker.localScale = Vector3.one * Mathf.Max(0.3f, dist * stationMarkerSize) * pulse;

        if (labels)
        {
            stationLabel.text = g.name.ToUpperInvariant() + "\n<size=70%>" + Loc.T("station_connected") + "</size>";
            PlaceLabel(stationLabel, sat, end, 1.6f, -0.4f);
        }
    }

    GroundStation FindStation(string name)
    {
        if (stations != null)
        {
            foreach (GroundStation g in stations)
                if (g != null && string.Equals(g.name, name, System.StringComparison.OrdinalIgnoreCase)) return g;
            foreach (GroundStation g in stations)   // e.g. "Iqaluit GS" or "IQALUIT-1"
                if (g != null && !string.IsNullOrEmpty(g.name) &&
                    name.IndexOf(g.name, System.StringComparison.OrdinalIgnoreCase) >= 0) return g;
        }
        if (warnedStation != name)
        {
            warnedStation = name;
            Debug.LogWarning("SunEarthIndicators: ground station '" + name + "' is not in the Ground Stations list, " +
                             "so no line is drawn. Add it with its latitude and longitude.");
        }
        return null;
    }

    // Latitude / longitude on the Earth model, turned with the Earth (same axes as VRLinkClient).
    Vector3 StationPosition(GroundStation g)
    {
        float lat = g.latDeg * Mathf.Deg2Rad, lon = g.lonDeg * Mathf.Deg2Rad;
        // ECEF (x, y, z) -> Unity (x, z, y)
        Vector3 ecef = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
        float offset = link != null ? link.earthTextureOffsetDeg : 0f;
        Quaternion spin = earth.rotation * Quaternion.Euler(0f, -offset, 0f);   // just the Earth's real rotation
        float radius = link != null ? 6371f / link.kmPerUnit : Radius(earth);
        return earth.position + spin * ecef * radius;
    }

    // A short, thin line pointing at the target: Direction Length units long, or shorter if the
    // target's surface is closer than that.
    Vector3 UpdateDirection(LineRenderer lr, Vector3 from, Transform target, bool stopAtSurface)
    {
        Vector3 to = target.position;
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 1e-4f) { lr.enabled = false; return to; }
        Vector3 dir = d / dist;

        float reach = dist;
        if (stopAtSurface)
        {
            float r = Radius(target);
            if (dist > r + startOffset) reach = dist - r;
        }
        to = from + dir * Mathf.Min(directionLength, reach);
        UpdateLineTo(lr, from, to);
        lr.startWidth = directionLineWidth;
        lr.endWidth = directionLineWidth;
        return to;
    }

    Vector3 UpdateLineTo(LineRenderer lr, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 1e-4f) { lr.enabled = false; return to; }
        Vector3 dir = d / dist;
        Vector3 start = from + dir * Mathf.Min(startOffset, dist * 0.5f);
        lr.SetPosition(0, start);
        lr.SetPosition(1, to);

        float len = Vector3.Distance(start, to);
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth * Mathf.Clamp(len / 10f, 1f, maxWidthGrowth);
        return to;
    }

    void PlaceLabel(TextMeshPro label, Vector3 from, Vector3 to, float distanceScale = 1f, float lift = 0.4f)
    {
        Vector3 dir = (to - from).normalized;
        float along = Mathf.Min(labelDistance * distanceScale, Vector3.Distance(from, to) * 0.5f);
        Camera cam = ViewFocus.Get(rig);
        Vector3 up = rig != null ? rig.transform.up : (VRViewRig.Instance != null ? VRViewRig.Instance.transform.up : Vector3.up);

        label.transform.position = from + dir * along + up * lift;
        if (cam != null)
        {
            Vector3 away = label.transform.position - cam.transform.position;
            if (away.sqrMagnitude > 1e-6f) label.transform.rotation = Quaternion.LookRotation(away, up);
        }
    }

    // Label just past the end of a direction arrow.
    void PlaceLabelAtTip(TextMeshPro label, Vector3 from, Vector3 tip)
    {
        Vector3 dir = (tip - from).normalized;
        Camera cam = ViewFocus.Get(rig);
        Vector3 up = rig != null ? rig.transform.up : (VRViewRig.Instance != null ? VRViewRig.Instance.transform.up : Vector3.up);

        label.transform.position = tip + dir * 0.8f + up * 0.3f;
        if (cam != null)
        {
            Vector3 away = label.transform.position - cam.transform.position;
            if (away.sqrMagnitude > 1e-6f) label.transform.rotation = Quaternion.LookRotation(away, up);
        }
    }

    static float Radius(Transform t)
    {
        Renderer r = t.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.extents.x : 0f;
    }
}
