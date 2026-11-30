using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;

// =====================================================================================
//  Tools > EOSAT-1 > Record Feature Video
//  Tools > EOSAT-1 > Record Mission Control Demo (45 s)  ->  Recordings/EOSAT1_Mission_Control_Demo.mp4
//
//  Opens the start screen, enters Play mode and lets FeatureVideoDirector play its ~2 minute
//  tour. Every frame goes into an H.264 MP4 (Unity's built-in encoder, no packages needed):
//      <project>/Recordings/EOSAT1_Feature_Video.mp4
//  Play mode stops by itself when it's done (a few minutes). Don't touch the keyboard or mouse
//  while it records.
// =====================================================================================

[InitializeOnLoad]
public static class FeatureVideoRecorder
{
    const string Flag = "EOSAT_RecordFeatureVideo";
    const string DemoFlag = "EOSAT_RecordMissionControlDemo";
    const string TrailerFlag = "EOSAT_RecordTrailer";
    const string StartScene = "Assets/StartingScreen.unity";

    static MediaEncoder encoder;
    static string outPath;
    static Application.LogCallback logHandler;

    public static string OutputPath
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "EOSAT1_Feature_Video.mp4")); }
    }

    /// <summary>Where Tools > EOSAT-1 > Record Mission Control Demo saves its 45 s video.</summary>
    public static string DemoOutputPath
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "EOSAT1_Mission_Control_Demo.mp4")); }
    }

    /// <summary>Where Tools > EOSAT-1 > Record Trailer saves the 3 minute showcase trailer.</summary>
    public static string TrailerOutputPath
    {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "EOSAT1_Trailer.mp4")); }
    }

    static FeatureVideoRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Tools/EOSAT-1/Record Feature Video")]
    public static void Record() { StartRecording(false); }

    [MenuItem("Tools/EOSAT-1/Record Mission Control Demo (45 s)")]
    public static void RecordMissionControlDemo() { StartRecording(true); }

    [MenuItem("Tools/EOSAT-1/Record Trailer (3 min)")]
    public static void RecordTrailer() { StartRecording(false, true); }

    static void StartRecording(bool demo, bool trailer = false)
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("FeatureVideo: stop Play mode first.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(StartScene);
        SessionState.SetBool(Flag, true);
        SessionState.SetBool(DemoFlag, demo);
        SessionState.SetBool(TrailerFlag, trailer);
        EditorApplication.isPlaying = true;
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
        {
            SessionState.SetBool(Flag, false);
            Begin(SessionState.GetBool(DemoFlag, false), SessionState.GetBool(TrailerFlag, false));
            SessionState.SetBool(DemoFlag, false);
            SessionState.SetBool(TrailerFlag, false);
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            Close();
        }
    }

    static void Begin(bool demo, bool trailer)
    {
        outPath = trailer ? TrailerOutputPath : demo ? DemoOutputPath : OutputPath;
        FeatureVideoDirector.MissionControlDemo = demo;
        FeatureVideoDirector.Trailer = trailer;
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        if (File.Exists(outPath)) File.Delete(outPath);

        var video = new VideoTrackAttributes
        {
            frameRate = new MediaRational(FeatureVideoDirector.Fps),
            width = FeatureVideoDirector.Width,
            height = FeatureVideoDirector.Height,
            includeAlpha = false,
            bitRateMode = VideoBitrateMode.High
        };
        encoder = new MediaEncoder(outPath, video);
        string logPath = Path.ChangeExtension(outPath, ".log.txt");
        File.WriteAllText(logPath, "");
        Application.logMessageReceived -= logHandler;
        logHandler = (msg, stack, type) =>
        {
            try { File.AppendAllText(logPath, "[" + type + "] f" + Time.frameCount + " " + msg + (type == LogType.Exception || type == LogType.Error ? "\n" + stack : "") + "\n"); } catch { }
        };
        Application.logMessageReceived += logHandler;
        FeatureVideoDirector.FrameSink = tex => { if (encoder != null) encoder.AddFrame(tex); };
        FeatureVideoDirector.Finished = frames =>
        {
            Close();
            Debug.Log("FeatureVideo: saved " + outPath + " (" + frames + " frames)");
            EditorApplication.isPlaying = false;
        };
        EditorApplication.update -= KeepPlaying;
        EditorApplication.update += KeepPlaying;
        new GameObject("Feature Video Director").AddComponent<FeatureVideoDirector>();
    }

    // Something in the project pauses Play mode once after loading a scene; a recording must not stop.
    static void KeepPlaying()
    {
        if (EditorApplication.isPlaying && EditorApplication.isPaused && encoder != null)
            EditorApplication.isPaused = false;
    }

    static void Close()
    {
        EditorApplication.update -= KeepPlaying;
        FeatureVideoDirector.FrameSink = null;
        if (logHandler != null) { Application.logMessageReceived -= logHandler; logHandler = null; }
        if (encoder != null)
        {
            encoder.Dispose();
            encoder = null;
        }
    }
}
