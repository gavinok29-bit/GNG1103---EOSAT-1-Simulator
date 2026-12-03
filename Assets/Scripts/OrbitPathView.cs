using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// =====================================================================================
//  OrbitPathView — the mission control room's window (VIEW FROM ORBIT): the whole Earth seen
//  from far out in space, with
//    * a bright marker and an EOSAT-1 label on the satellite (it's far too small to see otherwise)
//    * its predicted path for the next orbit: orange in sunlight, blue in the Earth's shadow,
//      fading out towards the end of the orbit so you can see which way it's going
//
//  The path is predicted the same way as the GROUND TRACK map's expected track: a two-body orbit
//  from the current position and velocity. It's drawn in space (not on the map), so it's a
//  ring around the Earth that the Earth turns underneath.
//
//  The camera sits above the orbit, slightly towards the satellite's side, and far enough out that
//  the Earth and the whole orbit fit the window; it moves round smoothly as the satellite goes.
//  North is always up, like a map.
//  Everything it adds is on its own layer (25), seen only by the window's camera.
//  MissionControl creates it; nothing needs setting up.
// =====================================================================================

public class OrbitPathView : MonoBehaviour
{
    public const int Layer = 25;

    [Tooltip("How much room to leave around the orbit (1 = the orbit just touches the window's edges).")]
    public float margin = 1.25f;
    [Tooltip("How far above the orbit the camera looks from (0 = edge-on, larger = more from above).")]
    public float overhead = 0.75f;
    public float followSpeed = 1.5f;
    public float lineWidth = 0.0045f;         // as a fraction of the camera's distance
    public float markerSize = 0.016f;         // as a fraction of the camera's distance
    public Color sunlitColor = new Color(1.00f, 0.70f, 0.15f, 1f);
    public Color eclipseColor = new Color(0.30f, 0.55f, 1.00f, 1f);
    public Color markerColor = Color.white;
    public float refreshSeconds = 0.25f;

    const double MU = 398600.4418;            // km^3/s^2
    const double EARTH_RADIUS_KM = 6371.0;

    VRLinkClient link;
    Camera cam;
    Transform pathRoot, marker, label;
    TextMeshPro labelText;
    readonly List<LineRenderer> lines = new List<LineRenderer>();
    readonly List<Vector3> points = new List<Vector3>();     // Unity axes, km from the Earth's centre
    readonly List<bool> shadow = new List<bool>();
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    Material lineMat, markerMat;
    Vector3 normal = Vector3.up;              // the orbit's plane (Unity axes)
    float nextRefresh, distance = 1000f;
    bool placed;

    public static OrbitPathView Create(Transform parent, VRLinkClient link, Camera windowCam)
    {
        var go = new GameObject("Orbit Path View");
        go.transform.SetParent(parent, false);
        var v = go.AddComponent<OrbitPathView>();
        v.link = link;
        v.cam = windowCam;
        v.Build();
        return v;
    }

    void OnDestroy()
    {
        if (pathRoot != null) Destroy(pathRoot.gameObject);
        foreach (UnityEngine.Object o in owned) if (o != null) Destroy(o);
    }

    void Build()
    {
        lineMat = new Material(Shader.Find("Sprites/Default"));
        owned.Add(lineMat);
        markerMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        markerMat.SetColor("_BaseColor", markerColor); markerMat.color = markerColor;
        owned.Add(markerMat);

        // Not under the room: the path follows the Earth around the scene (the satellite stays at the origin).
        pathRoot = new GameObject("Orbit Path (window)").transform;
        pathRoot.gameObject.layer = Layer;

        GameObject m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        m.name = "Satellite Marker";
        Destroy(m.GetComponent<Collider>());
        m.layer = Layer;
        var mr = m.GetComponent<MeshRenderer>();
        mr.sharedMaterial = markerMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        marker = m.transform;
        marker.SetParent(pathRoot, false);

        var lg = new GameObject("Satellite Label");
        lg.layer = Layer;
        lg.transform.SetParent(pathRoot, false);
        labelText = lg.AddComponent<TextMeshPro>();
        labelText.text = "EOSAT-1";
        labelText.alignment = TextAlignmentOptions.Bottom;
        labelText.enableAutoSizing = true;
        labelText.fontSizeMin = 1f;
        labelText.fontSizeMax = 100000f;
        labelText.textWrappingMode = TextWrappingModes.NoWrap;
        labelText.fontStyle = FontStyles.Bold;
        labelText.color = markerColor;
        labelText.outlineWidth = 0.2f;
        labelText.outlineColor = new Color32(0, 0, 0, 220);
        label = lg.transform;
    }

    LineRenderer Line(int i)
    {
        while (lines.Count <= i)
        {
            var go = new GameObject("Path Segment " + lines.Count);
            go.layer = Layer;
            go.transform.SetParent(pathRoot, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = true;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lines.Add(lr);
        }
        return lines[i];
    }

    Color Sunlit { get { return ColourSettings.ColourBlind ? Palette.Sunlit : sunlitColor; } }
    Color Eclipse { get { return ColourSettings.ColourBlind ? Palette.Eclipse : eclipseColor; } }

    // ---------------------------------------------------------------------------------
    //  Every frame (called by MissionControl after the simulator has moved things)
    // ---------------------------------------------------------------------------------

    public void PlaceCamera()
    {
        if (link == null || link.earth == null || link.satellite == null || cam == null) return;
        float kmPerUnit = Mathf.Max(1e-3f, link.kmPerUnit);
        Vector3 earth = link.earth.position;
        Vector3 sat = link.satellite.position;
        Vector3 satRel = sat - earth;
        float r = satRel.magnitude;
        if (r < 1e-3f) return;

        if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + refreshSeconds; Predict(); }

        // Far enough out that the orbit (radius r) fits the window's height, a bit above its plane.
        float half = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float want = r * margin / Mathf.Tan(half) + r * 0.3f;
        Vector3 n = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
        Vector3 dir = (satRel / r + n * overhead).normalized;
        Vector3 pos = earth + dir * want;
        Vector3 look = earth + satRel * 0.1f;
        // North up, like a map: the Earth's axis is the scene's Y (VRLinkClient turns the Earth about it).
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, look - pos);
        if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(n, look - pos);   // looking straight down a pole
        if (up.sqrMagnitude < 1e-6f) up = Vector3.forward;
        Quaternion rot = Quaternion.LookRotation(look - pos, up.normalized);

        // The scene moves with the satellite every frame (it's always at the origin), so follow in
        // the Earth's frame: smooth the camera's offset from the Earth, not its world position.
        float k = placed ? 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime) : 1f;
        Vector3 offset = placed ? Vector3.Lerp(cam.transform.position - lastEarth, pos - earth, k) : pos - earth;
        cam.transform.SetPositionAndRotation(earth + offset, placed ? Quaternion.Slerp(cam.transform.rotation, rot, k) : rot);
        lastEarth = earth;
        placed = true;
        distance = offset.magnitude;
        cam.farClipPlane = Mathf.Max(cam.farClipPlane, distance * 4f);

        // The path is around the Earth's centre (the orbit doesn't turn with the Earth).
        DrawPath(earth, kmPerUnit);

        // Marker and label: a fixed size on the window, whatever the distance.
        float worldSize = distance * markerSize;
        marker.position = sat;
        marker.localScale = Vector3.one * worldSize;
        label.position = sat + cam.transform.up * worldSize * 1.2f;
        label.rotation = cam.transform.rotation;
        labelText.rectTransform.sizeDelta = new Vector2(worldSize * 9f, worldSize * 2.2f);
    }

    Vector3 lastEarth;

    void DrawPath(Vector3 earth, float kmPerUnit)
    {
        int n = points.Count;
        if (n < 2) { foreach (LineRenderer l in lines) l.enabled = false; return; }
        float width = distance * lineWidth;
        // Runs of sunlit / shadow points, each its own line, joined end to end.
        int seg = 0, start = 0;
        for (int i = 1; i <= n; i++)
        {
            if (i < n && shadow[i] == shadow[start]) continue;
            int end = Mathf.Min(i, n - 1);                                 // share the next run's first point
            LineRenderer lr = Line(seg++);
            lr.enabled = true;
            lr.positionCount = end - start + 1;
            for (int j = start; j <= end; j++) lr.SetPosition(j - start, earth + points[j] / kmPerUnit);
            Color c = shadow[start] ? Eclipse : Sunlit;
            float a0 = Fade(start, n), a1 = Fade(end, n);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a1, 1f) });
            lr.colorGradient = g;
            lr.widthMultiplier = width;
            start = i;
        }
        for (int i = seg; i < lines.Count; i++) lines[i].enabled = false;
    }

    // Bright at the satellite, fading towards a full orbit ahead: shows which way it's going.
    static float Fade(int i, int n) { return Mathf.Lerp(1f, 0.25f, i / (float)(n - 1)); }

    // ---------------------------------------------------------------------------------
    //  Prediction: two-body orbit (RK4) from the current position and velocity, one orbit ahead
    // ---------------------------------------------------------------------------------

    void Predict()
    {
        points.Clear();
        shadow.Clear();
        VRState f = link.LatestFrame;
        if (f == null || f.orbit == null || f.orbit.pos_eci_km == null || f.orbit.pos_eci_km.Length < 3 ||
            f.orbit.vel_eci_km_s == null || f.orbit.vel_eci_km_s.Length < 3) return;
        double[] s = { f.orbit.pos_eci_km[0], f.orbit.pos_eci_km[1], f.orbit.pos_eci_km[2],
                       f.orbit.vel_eci_km_s[0], f.orbit.vel_eci_km_s[1], f.orbit.vel_eci_km_s[2] };
        Vector3 sun = f.sun != null && f.sun.dir_eci != null && f.sun.dir_eci.Length == 3
            ? new Vector3(f.sun.dir_eci[0], f.sun.dir_eci[1], f.sun.dir_eci[2]).normalized : Vector3.zero;

        // one orbital period (vis-viva), capped so a bad frame can't run away
        double r = Math.Sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]);
        double v2 = s[3] * s[3] + s[4] * s[4] + s[5] * s[5];
        double a = 1.0 / (2.0 / r - v2 / MU);
        double period = a > 0 ? 2 * Math.PI * Math.Sqrt(a * a * a / MU) : 5700.0;
        period = Math.Min(Math.Max(period, 3000.0), 12000.0);

        Vector3 rU = ToUnity(s[0], s[1], s[2]), vU = ToUnity(s[3], s[4], s[5]);
        Vector3 nrm = Vector3.Cross(rU, vU);
        if (nrm.sqrMagnitude > 1e-6f) normal = nrm.normalized;

        // start exactly at the satellite as drawn (between recording frames), then the prediction
        Vector3 now = (link.satellite.position - link.earth.position) * link.kmPerUnit;
        points.Add(now);
        shadow.Add(InShadow(s, sun));

        const double h = 20.0;                                            // seconds per step
        for (double t = h; t <= period; t += h)
        {
            Rk4(s, h);
            points.Add(ToUnity(s[0], s[1], s[2]));
            shadow.Add(InShadow(s, sun));
        }
    }

    // ECI (right-handed, Z north) -> Unity (left-handed, Y up), as VRLinkClient does
    static Vector3 ToUnity(double x, double y, double z) { return new Vector3((float)x, (float)z, (float)y); }

    static bool InShadow(double[] s, Vector3 sun)
    {
        if (sun == Vector3.zero) return false;
        double along = s[0] * sun.x + s[1] * sun.y + s[2] * sun.z;
        if (along > 0) return false;                                       // on the day side
        double px = s[0] - along * sun.x, py = s[1] - along * sun.y, pz = s[2] - along * sun.z;
        return px * px + py * py + pz * pz < EARTH_RADIUS_KM * EARTH_RADIUS_KM;   // inside the Earth's shadow cylinder
    }

    static void Rk4(double[] s, double h)
    {
        double[] k1 = Deriv(s), k2 = Deriv(Add(s, k1, h / 2)), k3 = Deriv(Add(s, k2, h / 2)), k4 = Deriv(Add(s, k3, h));
        for (int i = 0; i < 6; i++) s[i] += h / 6.0 * (k1[i] + 2 * k2[i] + 2 * k3[i] + k4[i]);
    }

    static double[] Add(double[] s, double[] k, double h)
    {
        var r = new double[6];
        for (int i = 0; i < 6; i++) r[i] = s[i] + k[i] * h;
        return r;
    }

    static double[] Deriv(double[] s)
    {
        double r2 = s[0] * s[0] + s[1] * s[1] + s[2] * s[2];
        double a = -MU / (r2 * Math.Sqrt(r2));
        return new[] { s[3], s[4], s[5], a * s[0], a * s[1], a * s[2] };
    }
}
