using UnityEngine;

// =====================================================================================
//  LaunchSettings — what the intro screen chose, handed to the simulator scene.
//
//  The intro screen (MainMenu) sets these and loads the simulator scene; VRLinkClient
//  reads them in Awake. If you press Play directly in the simulator scene (no menu),
//  HasChoice is false and VRLinkClient keeps its Inspector settings.
//  The choices are also saved, so the menu remembers them next time.
// =====================================================================================

public static class LaunchSettings
{
    public enum DataSource { LiveTcp = 0, RecordedFile = 1 }

    const string KeySource = "EOSAT_Source", KeyHost = "EOSAT_Host", KeyPort = "EOSAT_Port", KeyRecording = "EOSAT_Recording";

    /// <summary>Which recording RECORDED FILE plays: a file name in RecordingLibrary.Folder, or
    /// RecordingLibrary.BuiltInPath for the sample built into the project (the default).</summary>
    public static string RecordingPath
    {
        get { return PlayerPrefs.GetString(KeyRecording, RecordingLibrary.BuiltInPath); }
        set { PlayerPrefs.SetString(KeyRecording, string.IsNullOrEmpty(value) ? RecordingLibrary.BuiltInPath : value); PlayerPrefs.Save(); }
    }

    /// <summary>True once the intro screen's Start button has been pressed in this run.</summary>
    public static bool HasChoice { get; private set; }

    public static DataSource Source
    {
        get { return (DataSource)PlayerPrefs.GetInt(KeySource, (int)DataSource.RecordedFile); }
        set { PlayerPrefs.SetInt(KeySource, (int)value); PlayerPrefs.Save(); }
    }

    public static string Host
    {
        get { return PlayerPrefs.GetString(KeyHost, "127.0.0.1"); }
        set { PlayerPrefs.SetString(KeyHost, string.IsNullOrEmpty(value) ? "127.0.0.1" : value); PlayerPrefs.Save(); }
    }

    public static int Port
    {
        get { return PlayerPrefs.GetInt(KeyPort, 8100); }
        set { PlayerPrefs.SetInt(KeyPort, value); PlayerPrefs.Save(); }
    }

    public static void MarkChosen() { HasChoice = true; }

    /// <summary>True while the guided tour runs the simulator on the platform's screen (TutorialController).
    /// The tour always plays the built-in recording.</summary>
    public static bool TutorialMode;

    /// <summary>Set by the pause menu's TUTORIAL button: the intro screen starts the tour as soon as it opens.</summary>
    public static bool StartTourOnIntro;

    /// <summary>Scene names used to move between the intro screen, the simulator and mission control.</summary>
    public const string IntroScene = "StartingScreen";
    public const string SimulatorScene = "SampleScene";
    public const string MissionControlScene = "MissionControl";

    /// <summary>True while the simulator scene runs inside the mission control room (loaded additively
    /// by MissionControl): its own camera is off and the room's monitors show it instead.</summary>
    public static bool MissionControlMode;

    // Recorded-file time carried from one scene to the next (simulator <-> mission control),
    // so switching rooms doesn't restart the recording.
    static double resumeTime = double.NaN;
    static bool resumePaused;

    public static void SetResume(double simTime, bool paused) { resumeTime = simTime; resumePaused = paused; }

    /// <summary>The time to continue from, once (it is cleared when read).</summary>
    public static bool TakeResume(out double simTime, out bool paused)
    {
        simTime = resumeTime; paused = resumePaused;
        bool has = !double.IsNaN(resumeTime);
        resumeTime = double.NaN;
        return has;
    }

    /// <summary>Remember where the recording is, so the next scene carries on from there.</summary>
    public static void RememberTime(VRLinkClient link)
    {
        if (link != null && link.IsFilePlayback) SetResume(link.SimTime, link.IsPaused);
    }

    /// <summary>Called by VRLinkClient.Awake: use the menu's choice if there was one.</summary>
    public static void ApplyTo(VRLinkClient link)
    {
        if (!HasChoice || link == null) return;
        link.source = Source == DataSource.LiveTcp && !TutorialMode ? VRLinkClient.Source.Tcp : VRLinkClient.Source.NdjsonFile;
        link.host = Host;
        link.port = Port;
    }
}
