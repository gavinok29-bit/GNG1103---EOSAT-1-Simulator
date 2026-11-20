using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
//  PowerGraph — the power history graph at the bottom of the POWER panel: watts generated and
//  used over the last orbit (about 95 minutes), battery charge (channel 2 only) on a 0-100 %
//  scale, and the time in eclipse shaded. Shown or hidden with PowerFeed.ShowGraph (key 6 in
//  the simulator, or the POWER GRAPH button on the mission control power monitor).
//
//  Drawn into a small texture a few times a second, so it costs nothing to keep on.
// =====================================================================================

public class PowerGraph : MonoBehaviour
{
    public int texWidth = 640;
    public int texHeight = 200;

    RectTransform area, textRect;
    RawImage image;
    Texture2D tex;
    Color32[] px;
    TextMeshProUGUI legend, maxLabel, leftLabel, rightLabel, emptyLabel;
    float graphPixels, side, textBottomNormal;
    bool shown;
    readonly List<PowerFeed.Sample> samples = new List<PowerFeed.Sample>();

    /// <summary>Build the graph inside a panel, along its bottom edge; <paramref name="text"/> is the panel's
    /// text, which is shortened while the graph shows.</summary>
    public void Build(RectTransform panel, RectTransform text, float heightPixels, float sideMargin)
    {
        textRect = text;
        graphPixels = heightPixels;
        side = sideMargin;
        textBottomNormal = text.offsetMin.y;

        area = new GameObject("Power Graph", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(panel, false);
        area.anchorMin = new Vector2(0f, 0f);
        area.anchorMax = new Vector2(1f, 0f);
        area.pivot = new Vector2(0.5f, 0f);
        area.sizeDelta = new Vector2(-2f * side, heightPixels);
        area.anchoredPosition = new Vector2(0f, side);

        legend = Label(area, "Legend", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -28f), new Vector2(0f, 0f), TextAlignmentOptions.TopLeft);

        var imgGo = new GameObject("Plot", typeof(RectTransform));
        var irt = imgGo.GetComponent<RectTransform>();
        irt.SetParent(area, false);
        irt.anchorMin = Vector2.zero;
        irt.anchorMax = Vector2.one;
        irt.offsetMin = new Vector2(0f, 24f);              // room for the time labels underneath
        irt.offsetMax = new Vector2(0f, -32f);             // and the legend above
        image = imgGo.AddComponent<RawImage>();
        tex = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false)
        {
            name = "Power History", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        px = new Color32[texWidth * texHeight];
        image.texture = tex;

        maxLabel = Label(irt, "Max", new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(6f, -26f), new Vector2(0f, -2f), TextAlignmentOptions.TopLeft);
        emptyLabel = Label(irt, "Empty", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
        leftLabel = Label(area, "From", new Vector2(0f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 22f), TextAlignmentOptions.BottomLeft);
        rightLabel = Label(area, "Now", new Vector2(0.5f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 22f), TextAlignmentOptions.BottomRight);

        area.gameObject.SetActive(false);
    }

    static TextMeshProUGUI Label(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax,
                                 TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.offsetMin = offMin;
        rt.offsetMax = offMax;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.alignment = align;
        t.fontSize = 18f;
        t.enableAutoSizing = true;
        t.fontSizeMin = 10f;
        t.fontSizeMax = 18f;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = new Color(0.80f, 0.88f, 0.98f, 1f);
        t.raycastTarget = false;
        return t;
    }

    void OnDestroy() { if (tex != null) Destroy(tex); }

    /// <summary>Show or hide the graph; the panel's text makes room for it.</summary>
    public void SetShown(bool on)
    {
        if (area == null) return;
        if (area.gameObject.activeSelf != on) area.gameObject.SetActive(on);
        if (shown == on) return;
        shown = on;
        textRect.offsetMin = new Vector2(textRect.offsetMin.x, on ? side + graphPixels + 8f : textBottomNormal);
    }

    // ---------------------------------------------------------------------------------

    public void Redraw(PowerFeed feed)
    {
        if (tex == null || !shown) return;
        double now;
        if (feed != null) feed.GetHistory(samples, out now); else { samples.Clear(); now = 0; }
        float window = feed != null ? feed.historySeconds : 5670f;
        double t0 = now - window;

        Color32 bg = new Color32(10, 18, 32, 255);
        Color32 night = new Color32(24, 30, 64, 255);
        Color32 grid = new Color32(44, 60, 88, 255);
        Color32 genC = Palette.Sun, usedC = Palette.Velocity, socC = Palette.Good;

        // background, shading the columns spent in eclipse
        int si = 0;
        for (int x = 0; x < texWidth; x++)
        {
            double t = t0 + window * x / (texWidth - 1);
            while (si + 1 < samples.Count && samples[si + 1].t <= t) si++;
            bool dark = samples.Count > 0 && t >= samples[0].t && samples[si].eclipse;
            Color32 c = dark ? night : bg;
            for (int y = 0; y < texHeight; y++) px[y * texWidth + x] = c;
        }
        for (int q = 1; q < 4; q++)
        {
            int y = q * (texHeight - 1) / 4;
            for (int x = 0; x < texWidth; x += 2) px[y * texWidth + x] = grid;
        }

        float maxW = 10f;
        bool anySoc = false;
        foreach (PowerFeed.Sample s in samples) { maxW = Mathf.Max(maxW, s.gen, s.used); anySoc |= s.hasSoc; }
        maxW = Mathf.Ceil(maxW / 10f) * 10f;

        if (anySoc) Plot(t0, window, s => s.hasSoc ? s.soc / 100f : float.NaN, socC);
        Plot(t0, window, s => s.used / maxW, usedC);
        Plot(t0, window, s => s.gen / maxW, genC);

        tex.SetPixels32(px);
        tex.Apply(false);

        string tag(Color c) { return Palette.Tag(c); }
        legend.text = tag(Palette.Sun) + "— " + Loc.T("pg_gen") + "</color>    " +
                      tag(Palette.Velocity) + "— " + Loc.T("pg_used") + "</color>    " +
                      (anySoc ? tag(Palette.Good) + "— " + Loc.T("pg_soc") + "</color>    " : "") +
                      "<color=#7F8FD0>" + Loc.T("pg_eclipse") + "</color>";
        maxLabel.text = Loc.N(maxW, "0") + " W" + (anySoc ? "  /  100 %" : "");
        leftLabel.text = "-" + Loc.N(window / 60f, "0") + " min";
        rightLabel.text = Loc.T("pg_now");
        emptyLabel.text = samples.Count < 2 ? Loc.T("pg_empty") : "";
    }

    void Plot(double t0, float window, System.Func<PowerFeed.Sample, float> value, Color32 c)
    {
        int lastX = -1, lastY = 0;
        double lastT = 0;
        double gapLimit = window / 40.0;                      // a long silence breaks the line
        foreach (PowerFeed.Sample s in samples)
        {
            float v = value(s);
            if (float.IsNaN(v)) { lastX = -1; continue; }
            int x = Mathf.RoundToInt((float)((s.t - t0) / window) * (texWidth - 1));
            int y = Mathf.RoundToInt(Mathf.Clamp01(v) * (texHeight - 3)) + 1;
            if (lastX >= 0 && s.t - lastT < gapLimit) Line(lastX, lastY, x, y, c);
            else Dot(x, y, c);
            lastX = x; lastY = y; lastT = s.t;
        }
    }

    void Line(int x0, int y0, int x1, int y1, Color32 c)
    {
        int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
        for (int guard = 0; guard < 4096; guard++)
        {
            Dot(x0, y0, c);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    void Dot(int x, int y, Color32 c)
    {
        for (int oy = 0; oy < 2; oy++)
        {
            int yy = y + oy;
            if (x < 0 || x >= texWidth || yy < 0 || yy >= texHeight) continue;
            px[yy * texWidth + x] = c;
        }
    }
}
