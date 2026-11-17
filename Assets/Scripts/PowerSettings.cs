using UnityEngine;

// =====================================================================================
//  PowerSettings — the POWER DATA switch, on its own, separate from PANEL INFO (standard /
//  advanced). Changed from the pause menu (SETTINGS > POWER DATA) and remembered between runs.
//
//  ON:   the POWER panel (the fifth info panel, with the five panels spaced evenly), its history
//        graph, the flap glow and sunlit-face tints, the Light Expert flap lights, power events,
//        the channel 2 connection, and the mission control power monitor.
//  OFF:  none of that; the four usual panels, and no channel 2 connection is opened.
// =====================================================================================

public static class PowerSettings
{
    public static event System.Action Changed;

    const string PrefKey = "EOSAT_PowerData";
    static bool enabled, loaded;

    public static bool Enabled
    {
        get { Load(); return enabled; }
        set
        {
            Load();
            if (enabled == value) return;
            enabled = value;
            try { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); } catch { }
            if (Changed != null) Changed();
        }
    }

    public static void Toggle() { Enabled = !Enabled; }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try { enabled = PlayerPrefs.GetInt(PrefKey, 0) == 1; } catch { enabled = false; }
    }
}
