using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
//  GroundTrackMap — the 4th info panel: a flat world map with the satellite's ground track.
//
//    * white marker + arrow     where the satellite is right now and which way it is heading
//    * orange line              where it is expected to go (sunlit part of the next orbit)
//    * blue dashed line         the expected track while it will be in eclipse
//    * grey dashed line         where it has been (last 90 min)
//    * dark overlay             the night side of the Earth
//    * blue dots                ground stations; green (with a line to the satellite) while connected
//
//  Past track: from the recording (file) or remembered as frames arrive (live).
//  Expected track: predicted from the current position and velocity (two-body orbit), so it
//  always starts at the satellite and runs a full orbit ahead, even past the end of a recording.
//  (Checked against the recording: it matches to 0.01° half an orbit ahead.)
//
//  Built by SatelliteInfoPanel; ground stations come from SunEarthIndicators' list.
//  The map image is taken from the Earth model's material (or set Map Texture yourself).
// =====================================================================================

public class GroundTrackMap : MonoBehaviour
{
    public VRLinkClient link;
    public SunEarthIndicators indicators;

    [Header("Map")]
    public Texture mapTexture;                       // equirectangular, -180° at the left edge
    public float mapLonOffsetDeg = 0f;               // shift if your texture starts elsewhere
    public Color mapTint = new Color(0.62f, 0.70f, 0.82f, 1f);   // darkens the map so the lines stand out
    public int overlayWidth = 1024, overlayHeight = 512;

    [Header("Track")]
    public float pastMinutes = 90f;
    public float futureMinutes = 95f;                // about one orbit ahead
    public float sampleSeconds = 30f;

    [Header("Colours")]
    public Color sunlitColor = new Color(1.00f, 0.70f, 0.15f, 1f);
    public Color eclipseColor = new Color(0.30f, 0.55f, 1.00f, 1f);
    public Color pastColor = new Color(0.55f, 0.60f, 0.68f, 0.9f);
    public Color stationColor = new Color(0.30f, 0.65f, 1.00f, 1f);
    public Color connectedColor = new Color(0.40f, 1.00f, 0.50f, 1f);
    public Color craftColor = Color.white;

    // the inspector colours, or the colour-blind safe palette (ColourSettings)
    Color SunlitCol { get { return ColourSettings.ColourBlind ? Palette.Sunlit : sunlitColor; } }
    Color EclipseCol { get { return ColourSettings.ColourBlind ? Palette.Eclipse : eclipseColor; } }
    Color StationCol { get { return ColourSettings.ColourBlind ? Palette.MapStation : stationColor; } }
    Color Connected { get { return ColourSettings.ColourBlind ? Palette.Station : connectedColor; } }

    // Colour key under the map. The line styles (solid / dashed) are named too, so the key
    // doesn't rely on colour alone.
    string Legend()
    {
        string solid = " (" + Loc.T("lg_solid") + ")", dashed = " (" + Loc.T("lg_dashed") + ")";
        // three fixed lines (no wrapping), shrunk together until the widest one fits
        return Palette.Tag(craftColor) + Loc.T("lg_craft") + "</color>      " +
               Palette.Tag(StationCol) + Loc.T("lg_gs") + "</color>      " +
               Palette.Tag(Connected) + Loc.T("lg_connected") + "</color>\n" +
               Palette.Tag(SunlitCol) + Loc.T("lg_sunlit") + solid + "</color>      " +
               Palette.Tag(EclipseCol) + Loc.T("lg_eclipse") + dashed + "</color>\n" +
               Palette.Tag(pastColor) + Loc.T("lg_past") + dashed + "</color>      " +
               "<color=#7A8599>" + Loc.T("lg_night") + "</color>";
    }
    public Color nightColor = new Color(0.00f, 0.01f, 0.05f, 0.82f);   // alpha = how dark the night side is
    [Range(1f, 20f)] public float terminatorSharpness = 8f;              // higher = harder day/night edge

    struct TrackPoint { public double t; public float lat, lon; public bool eclipse; }

    const double MU = 398600.4418;                   // km^3/s^2
    const double EARTH_RADIUS_KM = 6371.0;
    const double GMST_RATE_DEG_S = 360.98564736629 / 86400.0;

    RectTransform mapRect;
    Texture2D overlay, night;
    Color32[] pix, nightPix;
    TextMeshProUGUI legend;
    readonly List<TextMeshProUGUI> stationLabels = new List<TextMeshProUGUI>();
    readonly List<TrackPoint> past = new List<TrackPoint>(), future = new List<TrackPoint>();
    readonly List<TrackPoint> liveHistory = new List<TrackPoint>();
    double lastLiveT = double.NaN;

    // ---------------------------------------------------------------------------------
    //  Building (called once by SatelliteInfoPanel)
    // ---------------------------------------------------------------------------------

    /// <summary>Lay the map out inside a panel canvas. topPx / bottomPx leave room for the header and legend;
    /// bottomMarginPx keeps the legend clear of the panel's frame (it is part of bottomPx).</summary>
    public void Build(RectTransform panel, float topPx, float bottomPx, float sidePx, float bottomMarginPx = 0f)
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (indicators == null) indicators = FindAnyObjectByType<SunEarthIndicators>();
        if (mapTexture == null) mapTexture = FindEarthTexture();

        // keep the map 2:1 inside the space left over
        Vector2 size = panel.sizeDelta;
        float w = size.x - 2f * sidePx, h = size.y - topPx - bottomPx;
        if (w > 2f * h) w = 2f * h; else h = w / 2f;

        mapRect = NewRect("Map", panel);
        mapRect.anchorMin = mapRect.anchorMax = new Vector2(0.5f, 1f);
        mapRect.pivot = new Vector2(0.5f, 1f);
        mapRect.sizeDelta = new Vector2(w, h);
        mapRect.anchoredPosition = new Vector2(0f, -topPx);

        var bg = mapRect.gameObject.AddComponent<RawImage>();
        bg.texture = mapTexture;
        bg.color = mapTexture != null ? mapTint : new Color(0.05f, 0.10f, 0.18f, 1f);
        bg.uvRect = new Rect(mapLonOffsetDeg / 360f, 0f, 1f, 1f);

        night = new Texture2D(256, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        nightPix = new Color32[night.width * night.height];
        Layer("Night Side", night);

        overlay = new Texture2D(overlayWidth, overlayHeight, TextureFormat.RGBA32, false)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        pix = new Color32[overlayWidth * overlayHeight];
        Layer("Track", overlay);

        // a thin frame around the map
        var frame = NewRect("Frame", panel);
        frame.anchorMin = frame.anchorMax = mapRect.anchorMin;
        frame.pivot = mapRect.pivot;
        frame.sizeDelta = mapRect.sizeDelta + new Vector2(4f, 4f);
        frame.anchoredPosition = mapRect.anchoredPosition + new Vector2(0f, 2f);
        frame.SetSiblingIndex(mapRect.GetSiblingIndex());
        var frameImage = frame.gameObject.AddComponent<Image>();
        frameImage.color = new Color(0.35f, 0.45f, 0.60f, 0.6f);
        LeanSkin.MakeRounded(frameImage, 4f);   // Lean GUI rounded corners

        // station names
        if (indicators != null && indicators.stations != null)
            foreach (var g in indicators.stations)
            {
                var t = Label("Station " + g.name, mapRect, 17f);
                t.text = g.name;
                stationLabels.Add(t);
            }

        // legend under the map
        var lr = NewRect("Legend", panel);
        lr.anchorMin = new Vector2(0f, 0f);
        lr.anchorMax = new Vector2(1f, 0f);
        lr.pivot = new Vector2(0.5f, 0f);
        lr.sizeDelta = new Vector2(-2f * sidePx, bottomPx - 6f - bottomMarginPx);
        lr.anchoredPosition = new Vector2(0f, 4f + bottomMarginPx);
        legend = lr.gameObject.AddComponent<TextMeshProUGUI>();
        legend.fontSize = 20f;
        legend.enableAutoSizing = true;
        legend.fontSizeMin = 6f;
        legend.fontSizeMax = 20f;
        legend.alignment = TextAlignmentOptions.Left;
        legend.textWrappingMode = TextWrappingModes.NoWrap;   // its own three lines; auto-size keeps them inside the panel
        legend.overflowMode = TextOverflowModes.Truncate;
        legend.lineSpacing = 4f;
        legend.richText = true;
    }

    void OnDestroy()
    {
        if (overlay != null) Destroy(overlay);
        if (night != null) Destroy(night);
    }

    void Layer(string name, Texture tex)
    {
        var r = NewRect(name, mapRect);
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        var img = r.gameObject.AddComponent<RawImage>();
        img.texture = tex;
        img.raycastTarget = false;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static TextMeshProUGUI Label(string name, Transform parent, float size)
    {
        var r = NewRect(name, parent);
        r.anchorMin = r.anchorMax = Vector2.zero;
        r.pivot = new Vector2(0f, 0.5f);
        r.sizeDelta = new Vector2(190f, 24f);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Left;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }

    Texture FindEarthTexture()
    {
        if (link == null || link.earth == null) return null;
        string[] props = { "_DiffuseTex", "_BaseMap", "_MainTex", "_BaseColorMap" };
        foreach (Renderer r in link.earth.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                foreach (string p in props)
                    if (m.HasProperty(p) && m.GetTexture(p) != null) return m.GetTexture(p);
            }
        return null;
    }

    // ---------------------------------------------------------------------------------
    //  Header line (shown under the panel title)
    // ---------------------------------------------------------------------------------

    public string InfoLine()
    {
        VRState f = link != null ? link.LatestFrame : null;
        if (f == null) return Loc.T("waiting");
        string lat = Loc.N(Mathf.Abs(f.orbit.lat_deg), "F2") + "°" + (f.orbit.lat_deg >= 0 ? "N" : "S");
        string lon = Loc.N(Mathf.Abs(f.orbit.lon_deg), "F2") + "°" + (f.orbit.lon_deg >= 0 ? "E" : "W");
        string s = Loc.F("map_info", lat, lon, Loc.N(f.orbit.alt_km, "F1"));
        string station = indicators != null ? indicators.ConnectedStation : null;
        if (station != null) s += "   " + Palette.Tag(Connected) + Loc.F("contact", station) + "</color>";
        return s;
    }

    // ---------------------------------------------------------------------------------
    //  Drawing (called by SatelliteInfoPanel a few times a second while visible)
    // ---------------------------------------------------------------------------------

    public void Redraw()
    {
        if (overlay == null || link == null) return;
        VRState f = link.LatestFrame;

        legend.text = Legend();
        Array.Clear(pix, 0, pix.Length);
        if (f == null) { overlay.SetPixels32(pix); overlay.Apply(false); return; }

        DrawNight(f);
        CollectTrack(f);

        // past: grey dashed;  future: orange solid, blue dashed in eclipse
        DrawTrack(past, true);
        DrawTrack(future, false);

        // ground stations (the connected one is green and joined to the satellite)
        string connected = indicators != null ? indicators.ConnectedStation : null;
        Vector2 sat = ToPx(f.orbit.lat_deg, f.orbit.lon_deg);
        placedLabels.Clear();
        if (indicators != null && indicators.stations != null)
        {
            float sx = mapRect.rect.width / overlayWidth, sy = mapRect.rect.height / overlayHeight;
            for (int i = 0; i < indicators.stations.Length; i++)
            {
                var g = indicators.stations[i];
                Vector2 p = ToPx(g.latDeg, g.lonDeg);
                bool on = connected != null && string.Equals(connected, g.name, StringComparison.OrdinalIgnoreCase) ||
                          connected != null && connected.IndexOf(g.name, StringComparison.OrdinalIgnoreCase) >= 0;
                if (on && Mathf.Abs(p.x - sat.x) < overlayWidth / 2f)
                    Line(sat, p, Connected, 2f, 0f);
                Disc(p, on ? 9f : 6f, on ? Connected : StationCol);
                Disc(p, on ? 4f : 2.5f, new Color(1f, 1f, 1f, 0.9f));
                if (i < stationLabels.Count)
                {
                    var lbl = stationLabels[i];
                    lbl.color = on ? Connected : new Color(0.75f, 0.85f, 1f, 0.9f);
                    lbl.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                    PlaceLabel(lbl, new Vector2(p.x * sx, p.y * sy));
                }
            }
        }

        // the satellite: arrow pointing along the expected track
        Vector2 ahead = sat + Vector2.right;
        foreach (TrackPoint tp in future)
        {
            if (tp.t - link.SimTime < 60) continue;
            ahead = ToPx(tp.lat, tp.lon);
            if (ahead.x - sat.x > overlayWidth / 2f) ahead.x -= overlayWidth;     // across the date line
            if (sat.x - ahead.x > overlayWidth / 2f) ahead.x += overlayWidth;
            break;
        }
        Vector2 dir = (ahead - sat).sqrMagnitude > 1e-4f ? (ahead - sat).normalized : Vector2.right;
        Disc(sat, 13f, new Color(1f, 1f, 1f, 0.18f));
        Arrow(sat, dir, 16f, craftColor);
        Disc(sat, 4f, craftColor);

        overlay.SetPixels32(pix);
        overlay.Apply(false);
    }

    readonly List<Rect> placedLabels = new List<Rect>();

    // Right of the dot if there is room, otherwise left, below or above: never on top of another name.
    void PlaceLabel(TextMeshProUGUI lbl, Vector2 dot)
    {
        Vector2 size = lbl.GetPreferredValues(lbl.text);
        size.y = Mathf.Max(size.y, 14f);
        Vector2[] offsets =
        {
            new Vector2(8f, 0f), new Vector2(-8f - size.x, 0f),
            new Vector2(-size.x * 0.5f, -size.y), new Vector2(-size.x * 0.5f, size.y),
            new Vector2(8f, -size.y), new Vector2(8f, size.y),
        };
        Vector2 chosen = offsets[0];
        foreach (Vector2 o in offsets)
        {
            var r = new Rect(dot.x + o.x, dot.y + o.y - size.y * 0.5f, size.x, size.y);
            bool clash = false;
            foreach (Rect q in placedLabels) if (q.Overlaps(r)) { clash = true; break; }
            if (!clash) { chosen = o; break; }
        }
        placedLabels.Add(new Rect(dot.x + chosen.x, dot.y + chosen.y - size.y * 0.5f, size.x, size.y));
        lbl.rectTransform.anchoredPosition = dot + chosen;
    }

    // ---- where the track comes from --------------------------------------------------

    void CollectTrack(VRState f)
    {
        past.Clear();
        future.Clear();
        double now = link.SimTime;
        double pastS = pastMinutes * 60.0, futureS = futureMinutes * 60.0;

        if (link.IsFilePlayback)
        {
            int n = link.FileFrameCount;
            int i0 = LowerBound(now - pastS);
            double nextT = double.NegativeInfinity;
            for (int i = i0; i < n; i++)
            {
                VRState fr = link.GetFileFrame(i);
                if (fr.met_s > now) break;
                if (fr.met_s < nextT) continue;
                nextT = fr.met_s + sampleSeconds;
                past.Add(new TrackPoint { t = fr.met_s, lat = fr.orbit.lat_deg, lon = fr.orbit.lon_deg, eclipse = fr.sun.in_eclipse });
            }
            past.Add(new TrackPoint { t = now, lat = f.orbit.lat_deg, lon = f.orbit.lon_deg, eclipse = f.sun.in_eclipse });
            Predict(f, futureS);
            return;
        }

        // live: remember where it has been ...
        if (double.IsNaN(lastLiveT) || f.met_s < lastLiveT) liveHistory.Clear();   // restarted
        if (double.IsNaN(lastLiveT) || f.met_s - lastLiveT >= sampleSeconds || f.met_s < lastLiveT)
        {
            liveHistory.Add(new TrackPoint { t = f.met_s, lat = f.orbit.lat_deg, lon = f.orbit.lon_deg, eclipse = f.sun.in_eclipse });
            lastLiveT = f.met_s;
        }
        while (liveHistory.Count > 0 && liveHistory[0].t < f.met_s - pastS) liveHistory.RemoveAt(0);
        past.AddRange(liveHistory);
        past.Add(new TrackPoint { t = f.met_s, lat = f.orbit.lat_deg, lon = f.orbit.lon_deg, eclipse = f.sun.in_eclipse });

        // ... and predict where it is going
        Predict(f, futureS);
    }

    int LowerBound(double t)
    {
        int lo = 0, hi = link.FileFrameCount;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (link.GetFileFrame(mid).met_s < t) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    // Two-body orbit (RK4) from the current position and velocity; the Earth turns underneath.
    void Predict(VRState f, double seconds)
    {
        if (f.orbit.pos_eci_km == null || f.orbit.vel_eci_km_s == null || f.orbit.vel_eci_km_s.Length < 3) return;
        double[] s = { f.orbit.pos_eci_km[0], f.orbit.pos_eci_km[1], f.orbit.pos_eci_km[2],
                       f.orbit.vel_eci_km_s[0], f.orbit.vel_eci_km_s[1], f.orbit.vel_eci_km_s[2] };
        double gmst0 = f.earth != null ? f.earth.gmst_deg : 0.0;
        Vector3 sun = f.sun.dir_eci != null && f.sun.dir_eci.Length == 3
            ? new Vector3(f.sun.dir_eci[0], f.sun.dir_eci[1], f.sun.dir_eci[2]).normalized : Vector3.zero;
        double h = Math.Max(5.0, sampleSeconds);
        for (double t = 0; t <= seconds; t += h)
        {
            if (t > 0) Rk4(s, h);
            double rxy = Math.Sqrt(s[0] * s[0] + s[1] * s[1]);
            float lat = (float)(Math.Atan2(s[2], rxy) * 180.0 / Math.PI);
            float lon = WrapLon((float)(Math.Atan2(s[1], s[0]) * 180.0 / Math.PI - (gmst0 + GMST_RATE_DEG_S * t)));
            future.Add(new TrackPoint { t = f.met_s + t, lat = lat, lon = lon, eclipse = InShadow(s, sun) });
        }
    }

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

    // ---- night side ----------------------------------------------------------------------

    void DrawNight(VRState f)
    {
        if (f.sun.dir_eci == null || f.sun.dir_eci.Length < 3) return;
        float gmst = f.earth != null ? f.earth.gmst_deg : 0f;
        Vector3 s = new Vector3(f.sun.dir_eci[0], f.sun.dir_eci[1], f.sun.dir_eci[2]).normalized;
        float latS = Mathf.Asin(Mathf.Clamp(s.z, -1f, 1f));
        float lonS = (Mathf.Atan2(s.y, s.x) * Mathf.Rad2Deg - gmst) * Mathf.Deg2Rad;
        float sinS = Mathf.Sin(latS), cosS = Mathf.Cos(latS);
        int w = night.width, hgt = night.height;
        for (int y = 0; y < hgt; y++)
        {
            float lat = ((y + 0.5f) / hgt * 180f - 90f) * Mathf.Deg2Rad;
            float sl = Mathf.Sin(lat), cl = Mathf.Cos(lat);
            for (int x = 0; x < w; x++)
            {
                float lon = ((x + 0.5f) / w * 360f - 180f) * Mathf.Deg2Rad;
                float cosZ = sl * sinS + cl * cosS * Mathf.Cos(lon - lonS);    // Sun's height in the sky
                float a = Mathf.Clamp01(0.5f - cosZ * terminatorSharpness) * nightColor.a;   // soft edge at the terminator
                nightPix[y * w + x] = new Color(nightColor.r, nightColor.g, nightColor.b, a);
            }
        }
        night.SetPixels32(nightPix);
        night.Apply(false);
    }

    // ---- pixel drawing ---------------------------------------------------------------------

    Vector2 ToPx(float lat, float lon)
    {
        return new Vector2((WrapLon(lon) + 180f) / 360f * overlayWidth, (lat + 90f) / 180f * overlayHeight);
    }

    static float WrapLon(float lon) { return Mathf.Repeat(lon + 180f, 360f) - 180f; }

    void DrawTrack(List<TrackPoint> pts, bool isPast)
    {
        float dashPhase = 0f;
        for (int i = 1; i < pts.Count; i++)
        {
            Vector2 a = ToPx(pts[i - 1].lat, pts[i - 1].lon), b = ToPx(pts[i].lat, pts[i].lon);
            if (Mathf.Abs(b.x - a.x) > overlayWidth / 2f) continue;          // crossing the date line
            if (isPast) dashPhase = Line(a, b, pastColor, 2f, 8f, dashPhase);
            else if (pts[i].eclipse) dashPhase = Line(a, b, EclipseCol, 3f, 10f, dashPhase);
            else dashPhase = Line(a, b, SunlitCol, 3f, 0f, dashPhase);
        }
    }

    /// <summary>Thick line; dash > 0 draws dashes of that length (in pixels). Returns the dash phase to carry on.</summary>
    float Line(Vector2 a, Vector2 b, Color c, float width, float dash, float phase = 0f)
    {
        float len = Vector2.Distance(a, b);
        int steps = Mathf.Max(1, Mathf.CeilToInt(len));
        float r = width * 0.5f;
        for (int i = 0; i <= steps; i++)
        {
            float d = phase + len * i / steps;
            if (dash > 0f && Mathf.Repeat(d, 2f * dash) > dash) continue;
            Disc(Vector2.Lerp(a, b, (float)i / steps), r, c);
        }
        return phase + len;
    }

    void Disc(Vector2 p, float r, Color c)
    {
        Color32 c32 = c;
        int x0 = Mathf.FloorToInt(p.x - r), x1 = Mathf.CeilToInt(p.x + r);
        int y0 = Mathf.FloorToInt(p.y - r), y1 = Mathf.CeilToInt(p.y + r);
        float r2 = r * r;
        for (int y = Mathf.Max(0, y0); y <= Mathf.Min(overlayHeight - 1, y1); y++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(overlayWidth - 1, x1); x++)
            {
                float dx = x - p.x, dy = y - p.y;
                if (dx * dx + dy * dy <= r2) Blend(x, y, c32);
            }
    }

    void Arrow(Vector2 p, Vector2 dir, float size, Color c)
    {
        Vector2 side = new Vector2(-dir.y, dir.x);
        Vector2 tip = p + dir * size, l = p - dir * size * 0.45f + side * size * 0.55f, rr = p - dir * size * 0.45f - side * size * 0.55f;
        Color32 c32 = c;
        int x0 = Mathf.FloorToInt(Mathf.Min(tip.x, Mathf.Min(l.x, rr.x))), x1 = Mathf.CeilToInt(Mathf.Max(tip.x, Mathf.Max(l.x, rr.x)));
        int y0 = Mathf.FloorToInt(Mathf.Min(tip.y, Mathf.Min(l.y, rr.y))), y1 = Mathf.CeilToInt(Mathf.Max(tip.y, Mathf.Max(l.y, rr.y)));
        for (int y = Mathf.Max(0, y0); y <= Mathf.Min(overlayHeight - 1, y1); y++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(overlayWidth - 1, x1); x++)
            {
                var q = new Vector2(x, y);
                if (Edge(tip, l, q) >= 0 && Edge(l, rr, q) >= 0 && Edge(rr, tip, q) >= 0 ||
                    Edge(tip, l, q) <= 0 && Edge(l, rr, q) <= 0 && Edge(rr, tip, q) <= 0)
                    Blend(x, y, c32);
            }
    }

    static float Edge(Vector2 a, Vector2 b, Vector2 p) { return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x); }

    void Blend(int x, int y, Color32 c)
    {
        int i = y * overlayWidth + x;
        Color32 d = pix[i];
        if (c.a == 255 || d.a == 0) { pix[i] = c; return; }
        float a = c.a / 255f;
        pix[i] = new Color32((byte)(c.r * a + d.r * (1 - a)), (byte)(c.g * a + d.g * (1 - a)),
                             (byte)(c.b * a + d.b * (1 - a)), (byte)Mathf.Max(c.a, d.a));
    }
}
