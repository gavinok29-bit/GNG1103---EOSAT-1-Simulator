using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

// =====================================================================================
//  MoonPlacer — puts the Moon where it really is, at its real size and distance compared
//  with the scene's Earth.
//
//  Simulator (any scene with a VRLinkClient): the Moon's direction is worked out from the
//  mission's date and time (the recording's sim_time, e.g. 2026-08-20T12:00Z) with the low-precision
//  lunar formulas of the Astronomical Almanac (good to a fraction of a degree, plenty here), in
//  the same ECI frame as the Earth and the Sun, so it sits in the right part of the sky, with the
//  right phase from the scene's sunlight, and drifts slowly as the mission time runs.
//  Size and distance are to scale with the Earth: radius 1737 km (0.273 x Earth's) about
//  384,000 km away (about 60 Earth radii), i.e. 174 units across ~38,400 units at 10 km per unit.
//  It is drawn 15x its true size (sizeMultiplier) so it can be seen: about 7.5 degrees across instead
//  of the real half degree. Its position, distance and phase are still true.
//
//  Start screen: not used there. Its Moon stays where it was placed (behind the title), with its
//  own procedural material.
//
//  It's drawn for each camera a few thousand units out along its true line of sight and shrunk in
//  the same ratio (the true distance is too far for the depth buffer with the headset's 5 cm near
//  plane), so every camera sees it exactly as big and in the same place as the real Moon.
//  It is lit from the Sun's true direction by its own shader (EOSAT/Moon), so its phase is right and
//  it stays sunlit while the satellite is in Earth's shadow.
//  Nothing needs setting up: it attaches to the object named "Moon" (or "... Moon") on scene load.
// =====================================================================================

[DefaultExecutionOrder(150)]          // after VRLinkClient (50) and VRViewRig (100) have placed things this frame
public class MoonPlacer : MonoBehaviour
{
    const double EarthRadiusKm = 6371.0, MoonRadiusKm = 1737.4;

    [Tooltip("The scene's Earth. Found by name if left empty.")]
    public Transform earth;
    [Tooltip("1 = true size (a half-degree dot, easy to miss). Drawn 15x by default so it reads as a Moon; its position, distance and phase stay true.")]
    public float sizeMultiplier = 15f;

    VRLinkClient link;
    Renderer rend;
    float meshRadius;                 // the mesh's radius at scale 1
    Vector3 fixedDirection;           // start screen: the direction it was given
    double epochUtcDays = double.NaN; // sim_time of the frame we parsed, as days since J2000
    double epochMet;

    // ---------------------------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => Attach(s);
        for (int i = 0; i < SceneManager.sceneCount; i++) Attach(SceneManager.GetSceneAt(i));
    }

    static void Attach(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        // Simulator scenes only (they have the mission data). The start screen's Moon stays exactly
        // where and how it was placed there, as part of the title backdrop.
        bool simulator = false;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<VRLinkClient>(true) != null) { simulator = true; break; }
        if (!simulator) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if ((t.name == "Moon" || t.name.EndsWith(" Moon")) && t.GetComponent<Renderer>() != null
                    && t.GetComponent<MoonPlacer>() == null)
                    t.gameObject.AddComponent<MoonPlacer>();
    }

    void Start()
    {
        rend = GetComponent<Renderer>();
        link = FindInScene<VRLinkClient>();
        if (earth == null) earth = link != null ? link.earth : FindEarth();
        if (earth == null || rend == null) { enabled = false; return; }

        float s = Mathf.Max(1e-6f, transform.lossyScale.x);
        meshRadius = rend.bounds.extents.x / s;
        if (meshRadius <= 1e-6f) meshRadius = 0.5f;
        fixedDirection = (transform.position - earth.position).normalized;
        if (fixedDirection.sqrMagnitude < 0.5f) fixedDirection = Vector3.up;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Lit by the Sun's direction (EOSAT/Moon), not the scene light, which the simulator dims while the
        // satellite is in Earth's shadow: the real Moon stays sunlit, with its true phase.
        foreach (Behaviour b in GetComponents<Behaviour>())
        {
            string n = b.GetType().Name;
            if (n == "Outline") Destroy(b);                       // a white ring round a half-degree Moon
            else if (n == "ProceduralMoonLite") b.enabled = false;
        }
        Material m = Resources.Load<Material>("EOSAT_Moon");
        if (m != null)
        {
            moonMat = new Material(m);
            // the same surface as the authored procedural Moon material (both scenes use "Procedural Moon Lite")
            Material authored = rend.sharedMaterial;
            if (authored != null)
                foreach (string p in new[] { "_Color_Gradient_Texture", "_Color_Saturation", "_Surface_Noise_Scale",
                                             "_Randomization_Offset", "_Filtering_Detail_Level" })
                {
                    if (!authored.HasProperty(p) || !moonMat.HasProperty(p)) continue;
                    if (p == "_Color_Gradient_Texture") { Texture t = authored.GetTexture(p); if (t != null) moonMat.SetTexture(p, t); }
                    else if (p == "_Randomization_Offset") moonMat.SetVector(p, authored.GetVector(p));
                    else moonMat.SetFloat(p, authored.GetFloat(p));
                }
            rend.sharedMaterials = new[] { moonMat };
        }
        if (link == null) sunSource = FindSun();
        LateUpdate();
    }

    Material moonMat;
    Transform sunSource;              // start screen: the Sun object (or its light)
    static readonly int SunDirId = Shader.PropertyToID("_SunDir");

    Transform FindSun()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if ((t.name == "Sun" || t.name.EndsWith(" Sun")) && t.GetComponent<Renderer>() != null) return t;
        return null;
    }

    // The Sun is so far away that its direction is the same from everywhere. (The scene's Sun object is
    // only a few thousand units out, so the direction to it is taken from the scene centre, not the Moon.)
    Vector3 SunDirection()
    {
        if (link != null && link.sun != null)
            return (link.sun.position - (link.satellite != null ? link.satellite.position : Vector3.zero)).normalized;
        Light l = RenderSettings.sun;
        if (l != null && l.type == LightType.Directional) return -l.transform.forward;
        if (sunSource != null) return (sunSource.position - earth.position).normalized;
        return Vector3.up;
    }

    T FindInScene<T>() where T : Component
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            T c = root.GetComponentInChildren<T>(true);
            if (c != null) return c;
        }
        return null;
    }

    Transform FindEarth()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if ((t.name == "Earth" || t.name.EndsWith(" Earth")) && t.GetComponentInChildren<Renderer>() != null) return t;
        return null;
    }

    // ---------------------------------------------------------------------------------

    void LateUpdate()
    {
        if (earth == null) return;

        // Earth's radius in scene units
        float earthR;
        if (link != null) earthR = (float)(EarthRadiusKm / Mathf.Max(0.001f, link.kmPerUnit));
        else
        {
            Renderer er = earth.GetComponentInChildren<Renderer>();
            earthR = er != null ? er.bounds.extents.x : 1f;
        }
        float unitsPerKm = (float)(earthR / EarthRadiusKm);

        Vector3 dir = fixedDirection;
        double distKm = 384400.0;
        if (link != null)
        {
            double days;
            if (UtcDays(out days)) dir = MoonDirection(days, out distKm);
        }

        truePos = earth.position + dir * (float)(distKm * unitsPerKm);
        trueRadius = (float)(MoonRadiusKm * unitsPerKm) * Mathf.Max(0.01f, sizeMultiplier);
        earthRadius = earthR;
        Place(truePos, trueRadius);                 // where it really is (between camera renders)

        if (moonMat != null) moonMat.SetVector(SunDirId, SunDirection());
    }

    // ---------------------------------------------------------------------------------
    //  Drawing it for each camera
    //  At its true distance (tens of thousands of units) the depth buffer can't separate it from the
    //  sky behind it with the headset's 5 cm near plane, so each camera sees it drawn closer, along
    //  the same line and shrunk in the same ratio: exactly the same size and direction from there,
    //  and still beyond the Earth, so the Earth hides it when it's behind it.
    // ---------------------------------------------------------------------------------

    Vector3 truePos;
    float trueRadius, earthRadius;

    void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera; }
    void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeCamera; }

    void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == null || earth == null || trueRadius <= 0f) return;
        if ((cam.cullingMask & (1 << gameObject.layer)) == 0 || cam.farClipPlane < 2900f) return;   // monitors, the room
        Vector3 eye = cam.transform.position;
        Vector3 toMoon = truePos - eye;
        float trueDist = toMoon.magnitude;
        if (trueDist < 1e-3f) return;
        // just past the far side of the Earth from this camera (and never past the far plane)
        float d = Mathf.Max(3000f, Vector3.Distance(eye, earth.position) + earthRadius * 1.25f);
        d = Mathf.Min(d, cam.farClipPlane * 0.9f, trueDist);
        Place(eye + toMoon * (d / trueDist), trueRadius * d / trueDist);
    }

    void Place(Vector3 pos, float radius)
    {
        transform.position = pos;
        transform.localScale = Vector3.one * (radius / meshRadius) /
                               (transform.parent != null ? Mathf.Max(1e-6f, transform.parent.lossyScale.x) : 1f);
    }

    // ---------------------------------------------------------------------------------
    //  Time: the recording's UTC (sim_time), moved on smoothly with the mission clock
    // ---------------------------------------------------------------------------------

    bool UtcDays(out double days)
    {
        days = 0;
        VRState f = link.LatestFrame;
        if (f != null && !string.IsNullOrEmpty(f.sim_time) && (double.IsNaN(epochUtcDays) || Math.Abs(f.met_s - epochMet) > 3600))
        {
            DateTime t;
            if (DateTime.TryParse(f.sim_time, CultureInfo.InvariantCulture,
                                  DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
            {
                epochUtcDays = (t - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
                epochMet = f.met_s;
            }
        }
        if (double.IsNaN(epochUtcDays)) return false;
        days = epochUtcDays + (link.SimTime - epochMet) / 86400.0;
        return true;
    }

    /// <summary>The Moon's direction from the Earth (unit vector, scene axes) and distance in km,
    /// for a time in days since J2000 (Astronomical Almanac low-precision formulas).</summary>
    public static Vector3 MoonDirection(double daysSinceJ2000, out double distanceKm)
    {
        double T = daysSinceJ2000 / 36525.0;
        double lambda = 218.32 + 481267.881 * T
                      + 6.29 * S(135.0 + 477198.87 * T) - 1.27 * S(259.3 - 413335.36 * T)
                      + 0.66 * S(235.7 + 890534.22 * T) + 0.21 * S(269.9 + 954397.74 * T)
                      - 0.19 * S(357.5 + 35999.05 * T) - 0.11 * S(186.5 + 966404.03 * T);
        double beta = 5.13 * S(93.3 + 483202.02 * T) + 0.28 * S(228.2 + 960400.89 * T)
                    - 0.28 * S(318.3 + 6003.15 * T) - 0.17 * S(217.6 - 407332.21 * T);
        double parallax = 0.9508 + 0.0518 * C(135.0 + 477198.87 * T) + 0.0095 * C(259.3 - 413335.36 * T)
                        + 0.0078 * C(235.7 + 890534.22 * T) + 0.0028 * C(269.9 + 954397.74 * T);
        double eps = 23.439 - 0.0130 * T;
        distanceKm = 6378.14 / S(parallax);

        // ecliptic -> equatorial (ECI)
        double x = C(beta) * C(lambda);
        double y = C(eps) * C(beta) * S(lambda) - S(eps) * S(beta);
        double z = S(eps) * C(beta) * S(lambda) + C(eps) * S(beta);
        return new Vector3((float)x, (float)z, (float)y).normalized;   // ECI -> scene, as VRLinkClient.ToUnity
    }

    static double S(double deg) { return Math.Sin(deg * Math.PI / 180.0); }
    static double C(double deg) { return Math.Cos(deg * Math.PI / 180.0); }
}
