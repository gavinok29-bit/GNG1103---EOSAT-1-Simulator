using UnityEngine;

// =====================================================================================
//  ColourSettings / Palette — colour-blind modes.
//
//  SETTINGS > COLOURS (pause menu or intro screen) cycles STANDARD -> DEUTERANOPE -> PROTANOPE ->
//  TRITANOPE (remembered between runs, like the language). Each mode does two things:
//   * ColourBlindFilter recolours the whole view (every scene, the world and the menus) for that
//     type, the way Fortnite's colour-blind modes do: colours that type can't tell apart are
//     shifted into ones it can (daltonization, see ColourBlindFilter).
//   * The labelled colours (arrows, warnings, ground track) switch to the Okabe-Ito palette, which
//     stays distinguishable for red-green (protanopia, deuteranopia) and blue-yellow (tritanopia)
//     colour blindness, lightened a little so it reads on the dark panels:
//
//      Sun yellow · Earth sky blue · velocity reddish purple · ground station / good bluish green
//      imager orange · +X vermillion · warnings vermillion · sunlit track orange · eclipse blue
//
//  Colour is never the only cue: every arrow has a text label, warnings are words (TUMBLING,
//  ECLIPSE, JAMMED), the ground track draws eclipse and past sections dashed, and in this mode
//  the Sun and Earth arrows also get different dash lengths (long dashes vs short dots).
//  Everything that draws in colour asks Palette, so the switch applies at once.
// =====================================================================================

public static class ColourSettings
{
    public enum Mode { Standard, Deuteranope, Protanope, Tritanope }

    public static event System.Action Changed;
    /// <summary>Goes up by one at each change, so things can redraw when it differs.</summary>
    public static int Version { get; private set; }

    const string PrefKey = "EOSAT_ColourMode";
    const string OldPrefKey = "EOSAT_ColourBlind";   // the old on/off setting: on becomes Deuteranope
    static Mode mode;
    static bool loaded;

    public static Mode Current
    {
        get { Load(); return mode; }
        set
        {
            Load();
            if (mode == value) return;
            mode = value;
            Version++;
            try { PlayerPrefs.SetInt(PrefKey, (int)value); PlayerPrefs.Save(); } catch { }
            if (Changed != null) Changed();
        }
    }

    /// <summary>Any colour-blind mode: the labelled colours use the Okabe-Ito palette.</summary>
    public static bool ColourBlind { get { return Current != Mode.Standard; } }

    /// <summary>Next mode: Standard -> Deuteranope -> Protanope -> Tritanope -> Standard.</summary>
    public static void Toggle() { Current = (Mode)(((int)Current + 1) % 4); }

    /// <summary>The COLOURS button's text for the current mode.</summary>
    public static string LabelKey
    {
        get
        {
            switch (Current)
            {
                case Mode.Deuteranope: return "pause_colour_deut";
                case Mode.Protanope: return "pause_colour_prot";
                case Mode.Tritanope: return "pause_colour_trit";
                default: return "pause_colour_std";
            }
        }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            if (PlayerPrefs.HasKey(PrefKey)) mode = (Mode)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 3);
            else mode = PlayerPrefs.GetInt(OldPrefKey, 0) == 1 ? Mode.Deuteranope : Mode.Standard;
        }
        catch { mode = Mode.Standard; }
    }
}

public static class Palette
{
    static bool CB { get { return ColourSettings.ColourBlind; } }

    // Okabe-Ito, lightened for a dark background
    static readonly Color OIOrange = Hex("E69F00"), OISky = Hex("56B4E9"), OIGreen = Hex("2BC49A"),
                          OIYellow = Hex("F0E442"), OIBlue = Hex("3E92DA"), OIVermillion = Hex("E8692A"),
                          OIPurple = Hex("D88CBB");

    // arrows around the satellite
    public static Color Sun { get { return CB ? OIYellow : new Color(1f, 0.82f, 0.2f, 1f); } }
    public static Color Earth { get { return CB ? OISky : new Color(0.35f, 0.75f, 1f, 1f); } }
    public static Color Velocity { get { return CB ? OIPurple : new Color(1f, 0.35f, 0.85f, 1f); } }
    public static Color Station { get { return CB ? OIGreen : new Color(0.40f, 1.00f, 0.50f, 1f); } }
    public static Color Imager { get { return CB ? OIOrange : new Color(1f, 0.55f, 0.25f, 1f); } }
    public static Color AxisX { get { return CB ? OIVermillion : new Color(1f, 0.33f, 0.33f, 1f); } }
    public static Color AxisY { get { return new Color(0.9f, 0.9f, 0.9f, 1f); } }

    // text
    public static Color Good { get { return CB ? OIGreen : Hex("66FF80"); } }
    public static Color Warn { get { return CB ? OIVermillion : Hex("FF5A4A"); } }
    public static Color Hot { get { return CB ? OIYellow : Hex("FFD040"); } }
    public static Color SubHead { get { return CB ? OISky : Hex("7FD0FF"); } }

    // ground track
    public static Color Sunlit { get { return CB ? OIOrange : new Color(1.00f, 0.70f, 0.15f, 1f); } }
    public static Color Eclipse { get { return CB ? OIBlue : new Color(0.30f, 0.55f, 1.00f, 1f); } }
    public static Color MapStation { get { return CB ? OISky : new Color(0.30f, 0.65f, 1.00f, 1f); } }

    // info panel accents: position, events, timing, map, power
    public static Color PanelAccent(int i, Color standard)
    {
        if (!CB) return standard;
        switch (i)
        {
            case 0: return OISky;
            case 1: return OIYellow;
            case 2: return OIGreen;
            case 4: return OIVermillion;
            default: return OIPurple;
        }
    }

    public static string Tag(Color c) { return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">"; }

    static Color Hex(string h)
    {
        Color c;
        return ColorUtility.TryParseHtmlString("#" + h, out c) ? c : Color.white;
    }
}
