using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

// Week 1 playback: reads sample_vr_frames.csv and moves your satellite, Earth and Sun objects.
// No lights, ambient settings or materials are touched.
// Put this on an always-active empty GameObject (e.g. "PlaybackManager").
//
// Two views (press M to switch):
//   Data view (default): satellite sits at the origin, Earth and Sun are placed from the CSV.
//   Sun-orbit view: your RotateAroundPoint script moves the Earth around the Sun, and the
//                   satellite follows the Earth. This view is decorative, not data-accurate.
[DefaultExecutionOrder(50)]   // run after RotateAroundPoint so the satellite follows the Earth's new position
public class CsvPlayback : MonoBehaviour
{
    [Header("Data")]
    public TextAsset csvFile;          // drag sample_vr_frames.csv into your Assets, then into this slot
    public bool loop = true;
    public float fallbackStepSeconds = 5f;   // used only if the CSV has no met_s column

    [Header("Your scene objects")]
    public Transform satellite;        // see note below about model axes
    public Transform earth;
    public Transform sun;              // any object, placed in the Sun's direction
    // The CSV has no Moon data, so the Moon is not driven by this script.

    [Header("Sun-orbit view (optional)")]
    public Behaviour sunOrbitScript;   // drag the RotateAroundPoint component (on your Earth) here
    public bool sunOrbitView = false;  // press M to toggle while playing

    [Header("Scale")]
    public float kmPerUnit = 10f;
    public bool resizeEarthToScale = true;     // sizes your Earth so its radius is 6371 km / kmPerUnit
    public bool setSatelliteScale = false;     // leave off to keep your own satellite size
    public float satelliteScale = 5f;          // only used if setSatelliteScale is on
    public float sunDistanceUnits = 2000f;     // keep below your camera far clip

    [Header("Playback (sim seconds per real second)")]
    public float playbackSpeed = 30f;
    public bool paused = false;

    [Header("Earth texture")]
    public float earthTextureOffsetDeg = 0f;   // tweak until continents line up with your texture

    const float EARTH_RADIUS_KM = 6371f;

    struct Frame
    {
        public float t;            // mission elapsed time, s
        public Vector3 posKm;      // Earth centre is origin, already in Unity axes
        public Quaternion q;       // already in Unity axes
        public Vector3 sunDir;     // already in Unity axes
        public float gmst;         // deg
        public float sunFraction;  // 0..1, shown in the readout only
    }

    readonly List<Frame> frames = new List<Frame>();
    float simTime;
    int index;
    float lastSunFraction = 1f;

    void Start()
    {
        if (csvFile == null || satellite == null || earth == null || sun == null)
        {
            Debug.LogError("CsvPlayback: assign csvFile, satellite, earth and sun in the Inspector.");
            enabled = false;
            return;
        }

        LoadCsv();
        if (frames.Count < 2)
        {
            Debug.LogError("CsvPlayback: fewer than 2 usable rows loaded.");
            enabled = false;
            return;
        }

        satellite.position = Vector3.zero;
        if (setSatelliteScale) satellite.localScale = Vector3.one * satelliteScale;

        if (resizeEarthToScale)
        {
            // Measure your Earth's current size so this works with any sphere or mesh.
            float targetDiameter = 2f * EARTH_RADIUS_KM / kmPerUnit;
            Renderer r = earth.GetComponentInChildren<Renderer>();
            float currentDiameter = r != null ? r.bounds.size.x : 1f;
            if (currentDiameter > 0.0001f) earth.localScale *= targetDiameter / currentDiameter;
        }

        if (sunOrbitScript == null)
            Debug.LogWarning("CsvPlayback: no Sun-orbit script assigned. If RotateAroundPoint is on your Earth, drag it into 'Sun Orbit Script' or it will fight this script.");

        SetSunOrbitView(sunOrbitView);

        simTime = frames[0].t;
        index = 0;
    }

    // Turns your RotateAroundPoint on only while the sun-orbit view is active.
    void SetSunOrbitView(bool on)
    {
        sunOrbitView = on;
        if (sunOrbitScript != null) sunOrbitScript.enabled = on;
    }

    // ECI (right-handed, Z north) -> Unity (left-handed, Y up). From the ICD:
    // vectors (x, y, z) -> (x, z, y), quaternions (x, y, z, w) -> (-x, -z, -y, w).
    static Vector3 ToUnity(float x, float y, float z) { return new Vector3(x, z, y); }
    static Quaternion ToUnityQ(float x, float y, float z, float w) { return new Quaternion(-x, -z, -y, w); }

    void LoadCsv()
    {
        string[] lines = csvFile.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return;

        string[] header = lines[0].Split(',');
        var col = new Dictionary<string, int>();
        for (int i = 0; i < header.Length; i++) col[header[i].Trim()] = i;

        int px = Find(col, "orbit_pos_eci_km_x", true);
        int py = Find(col, "orbit_pos_eci_km_y", true);
        int pz = Find(col, "orbit_pos_eci_km_z", true);
        int qx = Find(col, "attitude_q_body_to_eci_x", true);
        int qy = Find(col, "attitude_q_body_to_eci_y", true);
        int qz = Find(col, "attitude_q_body_to_eci_z", true);
        int qw = Find(col, "attitude_q_body_to_eci_w", true);
        int sx = Find(col, "sun_dir_eci_x", true);
        int sy = Find(col, "sun_dir_eci_y", true);
        int sz = Find(col, "sun_dir_eci_z", true);

        int tCol = Find(col, "met_s", false);
        int gmstCol = Find(col, "earth_gmst_deg", false);
        int fracCol = Find(col, "sun_sun_fraction", false);
        int eclCol = Find(col, "sun_in_eclipse", false);

        if (px < 0 || py < 0 || pz < 0 || qx < 0 || qy < 0 || qz < 0 || qw < 0 || sx < 0 || sy < 0 || sz < 0)
        {
            Debug.LogError("CsvPlayback: a required column is missing.");
            return;
        }

        int maxCol = Mathf.Max(px, py, pz, qx, qy, qz, qw, sx, sy, sz);
        int skipped = 0;

        for (int r = 1; r < lines.Length; r++)
        {
            string[] c = lines[r].Split(',');
            if (c.Length <= maxCol) { skipped++; continue; }

            try
            {
                var f = new Frame();
                f.t = tCol >= 0 ? P(c[tCol]) : (r - 1) * fallbackStepSeconds;
                f.posKm = ToUnity(P(c[px]), P(c[py]), P(c[pz]));
                f.q = ToUnityQ(P(c[qx]), P(c[qy]), P(c[qz]), P(c[qw]));
                f.sunDir = ToUnity(P(c[sx]), P(c[sy]), P(c[sz])).normalized;
                f.gmst = gmstCol >= 0 ? P(c[gmstCol]) : 0f;
                f.sunFraction = fracCol >= 0 ? P(c[fracCol])
                              : (eclCol >= 0 ? 1f - P(c[eclCol]) : 1f);
                frames.Add(f);
            }
            catch (FormatException)
            {
                skipped++;
            }
        }

        Debug.Log("CsvPlayback: loaded " + frames.Count + " frames, skipped " + skipped + ".");
    }

    static float P(string s)
    {
        return float.Parse(s.Trim(), CultureInfo.InvariantCulture);
    }

    static int Find(Dictionary<string, int> col, string name, bool required)
    {
        int i;
        if (col.TryGetValue(name, out i)) return i;
        Debug.LogWarning("CsvPlayback: column '" + name + "' not found" + (required ? " (required)." : ", using a default."));
        return -1;
    }

    void Update()
    {
        HandleKeys();

        float start = frames[0].t;
        float end = frames[frames.Count - 1].t;

        if (!paused) simTime += Time.deltaTime * playbackSpeed;

        if (simTime >= end)
        {
            if (loop) simTime = start;
            else { simTime = end; paused = true; }
        }
        if (simTime < start) simTime = start;

        while (index < frames.Count - 2 && frames[index + 1].t <= simTime) index++;
        while (index > 0 && frames[index].t > simTime) index--;

        Frame a = frames[index];
        Frame b = frames[index + 1];
        float u = Mathf.InverseLerp(a.t, b.t, simTime);

        Apply(a, b, u);
    }

    void Apply(Frame a, Frame b, float u)
    {
        Vector3 posKm = Vector3.Lerp(a.posKm, b.posKm, u);
        Quaternion q = Quaternion.Slerp(a.q, b.q, u);
        Vector3 sunDir = Vector3.Slerp(a.sunDir, b.sunDir, u);
        float gmst = Mathf.LerpAngle(a.gmst, b.gmst, u);
        lastSunFraction = Mathf.Lerp(a.sunFraction, b.sunFraction, u);

        satellite.rotation = q;

        // ECI +gmst about the pole becomes -gmst about Unity Y (the handedness flip negates angles).
        // This also replaces any spin RotateAround added to the Earth's rotation.
        earth.rotation = Quaternion.Euler(0f, -gmst + earthTextureOffsetDeg, 0f);

        if (!sunOrbitView)
        {
            // Data view: satellite stays at the origin; Earth's centre is at minus the spacecraft position.
            satellite.position = Vector3.zero;
            earth.position = -posKm / kmPerUnit;

            // The Sun is so far away that its direction is the same from the satellite and from Earth's centre.
            sun.position = sunDir * sunDistanceUnits;
        }
        else
        {
            // Sun-orbit view: RotateAroundPoint moves the Earth, so the satellite follows it.
            // The Sun is left where it is, since it is the pivot.
            satellite.position = earth.position + posKm / kmPerUnit;
        }
    }

    void HandleKeys()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.spaceKey.wasPressedThisFrame) paused = !paused;
        if (kb.rKey.wasPressedThisFrame) { simTime = frames[0].t; index = 0; paused = false; }
        if (kb.mKey.wasPressedThisFrame) SetSunOrbitView(!sunOrbitView);
        if (kb.rightArrowKey.wasPressedThisFrame) simTime += 30f;
        if (kb.leftArrowKey.wasPressedThisFrame) simTime -= 30f;
        if (kb.upArrowKey.wasPressedThisFrame) playbackSpeed *= 2f;
        if (kb.downArrowKey.wasPressedThisFrame) playbackSpeed = Mathf.Max(0.25f, playbackSpeed * 0.5f);
    }

    // On-screen readout in the Game view. After t = 1200 s the "imager alignment" should be about 1.00.
    void OnGUI()
    {
        if (frames.Count < 2) return;
        // same font as the rest of the project (the TextMesh Pro default, Conthrax)
        TMPro.TMP_FontAsset fa = TMPro.TMP_Settings.defaultFontAsset;
        if (fa != null && fa.sourceFontFile != null) GUI.skin.font = fa.sourceFontFile;

        Vector3 toEarth = (earth.position - satellite.position).normalized;
        // Body +Z (imager) is the model's local +Y after the axis swap.
        float align = Vector3.Dot(satellite.up, toEarth);

        GUI.Label(new Rect(10, 10, 560, 110),
            "t = " + simTime.ToString("F0") + " s   speed x" + playbackSpeed.ToString("0.##") +
            (paused ? "   [PAUSED]" : "") + "\n" +
            "view: " + (sunOrbitView ? "sun orbit (decorative)" : "data") + "   (M to switch)\n" +
            "sun fraction = " + lastSunFraction.ToString("F2") + "\n" +
            "imager alignment = " + align.ToString("F3") + "  (expect ~1.000 after 1200 s)\n" +
            "Space pause, R restart, arrows: +/-30 s and speed");
    }
}
