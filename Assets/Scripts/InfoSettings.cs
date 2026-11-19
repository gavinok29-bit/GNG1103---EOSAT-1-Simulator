using UnityEngine;

// =====================================================================================
//  InfoSettings — how much the info panels show. Changed from the pause menu
//  (SETTINGS > PANEL INFO) and remembered between runs, like the language.
//
//  STANDARD (default): position as lat / lon and speed, how fast it is turning, AOCS mode,
//                      and a key to the arrows drawn around the satellite (Sun, Earth,
//                      velocity, ground station, and the short body-axis arrows that show
//                      which way the satellite is pointing). No ECI vectors, no quaternions.
//  ADVANCED:           everything: ECI position / velocity, quaternion, body rates, body-frame
//                      Sun / Earth directions, GMST, link counters.
// =====================================================================================

public static class InfoSettings
{
    public static event System.Action Changed;

    const string PrefKey = "EOSAT_AdvancedInfo";
    static bool advanced, loaded;

    public static bool Advanced
    {
        get { Load(); return advanced; }
        set
        {
            Load();
            if (advanced == value) return;
            advanced = value;
            try { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); } catch { }
            if (Changed != null) Changed();
        }
    }

    public static void Toggle() { Advanced = !Advanced; }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try { advanced = PlayerPrefs.GetInt(PrefKey, 0) == 1; } catch { advanced = false; }
    }
}
