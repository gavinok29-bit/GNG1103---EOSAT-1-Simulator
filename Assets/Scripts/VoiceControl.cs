using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
using UnityEngine.Windows.Speech;
#endif

// =====================================================================================
//  VoiceControl — say the wake word, then a command.
//
//  "Computer" (the wake word) ... "skip forward"      or all at once: "Computer, skip forward"
//  After the wake word you have a few seconds to say the command; a "Listening..." message shows.
//  Commands said without the wake word are ignored, so talking near the headset is safe.
//
//  Commands (English; the French ones in brackets work too):
//    time        pause / play (resume) / speed up / slow down / skip forward (60 seconds) /
//                skip back (60 seconds) / next event / previous event / restart
//                [pause, lecture, plus vite, plus lent, avancer, reculer, événement suivant ...]
//    places      go to mission control / enter simulation / main menu
//    cameras     free camera / onboard camera / satellite fixed / sun fixed / panels fixed /
//                camera home / zoom in / zoom out
//    on screen   show / hide panels, panels home, show / hide lines, show / hide velocity
//    menus       open settings (pause menu) / close menu / switch language / help (lists them)
//
//  Headset on: it listens through the headset's built-in microphone.
//  Desktop (no headset, e.g. testing in the Editor): it listens through Windows' default
//  microphone (the desk / laptop / webcam mic set as "Default Device" in Windows Sound settings).
//  Uses Windows' own offline speech recognition (UnityEngine.Windows.Speech), so it works in
//  the Editor and Windows builds with no extra packages. Windows speech always hears Windows'
//  DEFAULT recording device, so while the headset is on WindowsDefaultMic makes the Quest's mic
//  ("Headset Microphone (Oculus Virtual Audio Device)" over Link / Air Link) the default, and
//  puts the previous one back when it stops (or the headset comes off). If that mic isn't
//  connected, a message says so.
//  On other platforms it does nothing. Turn it on/off in the pause menu: SETTINGS > VOICE.
//  Nothing needs setting up: it creates itself in the simulator and the mission control room.
// =====================================================================================

public static class VoiceSettings
{
    const string Key = "EOSAT_Voice";
    public static event Action Changed;

    public static bool Enabled
    {
        get { try { return PlayerPrefs.GetInt(Key, 1) == 1; } catch { return true; } }
        set
        {
            try { PlayerPrefs.SetInt(Key, value ? 1 : 0); PlayerPrefs.Save(); } catch { }
            if (Changed != null) Changed();
        }
    }

    public static void Toggle() { Enabled = !Enabled; }

    public static bool Supported
    {
        get
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
            try { return PhraseRecognitionSystem.isSupported; } catch { return false; }
#else
            return false;
#endif
        }
    }
}

public class VoiceControl : MonoBehaviour
{
    public static VoiceControl Instance { get; private set; }
    /// <summary>The trailer recorder feeds phrases to Heard() without a headset.</summary>
    public static bool VideoMode;

    [Tooltip("Say this first, then the command. Keep it a clear, common word.")]
    public string wakeWord = "computer";
    [Tooltip("Also accepted as the wake word (French speakers).")]
    public string wakeWordFrench = "ordinateur";
    [Tooltip("Seconds you have after the wake word to say the command.")]
    public float listenSeconds = 6f;
    public float zoomStep = 0.75f;          // "zoom in" multiplies the distance by this

    // phrase -> command id
    static readonly Dictionary<string, string> Commands = new Dictionary<string, string>
    {
        // ---- time ----
        { "pause", "pause" }, { "stop", "pause" }, { "freeze", "pause" },
        { "play", "play" }, { "resume", "play" }, { "continue", "play" }, { "unpause", "play" },
        { "speed up", "faster" }, { "faster", "faster" }, { "go faster", "faster" },
        { "slow down", "slower" }, { "slower", "slower" }, { "go slower", "slower" },
        { "skip forward", "skipfwd" }, { "skip forwards", "skipfwd" }, { "skip ahead", "skipfwd" },
        { "skip forward sixty seconds", "skipfwd" }, { "skip forwards sixty seconds", "skipfwd" },

        { "jump ahead", "skipfwd" }, { "fast forward", "skipfwd" },
        { "skip back", "skipback" }, { "skip backward", "skipback" }, { "skip backwards", "skipback" },
        { "skip back sixty seconds", "skipback" },
        { "skip backwards sixty seconds", "skipback" }, { "go back", "skipback" }, { "rewind", "skipback" },
        { "jump back", "skipback" },
        { "next event", "nextev" }, { "next", "nextev" },
        { "previous event", "prevev" }, { "last event", "prevev" }, { "previous", "prevev" },
        { "restart", "restart" }, { "start over", "restart" }, { "back to the start", "restart" },
        // ---- places ----
        { "go to mission control", "mc" }, { "mission control", "mc" }, { "open mission control", "mc" },
        { "enter simulation", "sim" }, { "go to simulation", "sim" }, { "go to the satellite", "sim" },
        { "main menu", "mainmenu" }, { "go to main menu", "mainmenu" }, { "go to the main menu", "mainmenu" },
        // ---- cameras ----
        { "free camera", "cam_free" }, { "orbit camera", "cam_free" },
        { "onboard camera", "cam_onboard" }, { "inside camera", "cam_onboard" },
        { "satellite fixed", "cam_sat" }, { "satellite camera", "cam_sat" },
        { "sun fixed", "cam_sun" }, { "sun camera", "cam_sun" },
        { "panels fixed", "cam_panels" }, { "panels camera", "cam_panels" },
        { "camera home", "home" }, { "reset camera", "home" }, { "recenter", "home" },
        { "zoom in", "zoomin" }, { "closer", "zoomin" },
        { "zoom out", "zoomout" }, { "further", "zoomout" }, { "farther", "zoomout" },
        // ---- on screen ----
        { "show panels", "panels_on" }, { "hide panels", "panels_off" },
        { "panels home", "panels_home" }, { "reset panels", "panels_home" },
        { "show lines", "lines_on" }, { "hide lines", "lines_off" },
        { "show velocity", "vel_on" }, { "hide velocity", "vel_off" },
        // ---- menus ----
        { "open settings", "settings" }, { "settings", "settings" }, { "open menu", "settings" },
        { "pause menu", "settings" }, { "close menu", "closemenu" }, { "close settings", "closemenu" },
        { "switch language", "language" }, { "change language", "language" },
        { "help", "help" }, { "what can I say", "help" }, { "voice commands", "help" },

        // ---- French ----
        { "lecture", "play" }, { "reprendre", "play" },
        { "plus vite", "faster" }, { "accélérer", "faster" },
        { "plus lent", "slower" }, { "ralentir", "slower" },
        { "avancer", "skipfwd" }, { "avancer de soixante secondes", "skipfwd" },
        { "reculer", "skipback" }, { "reculer de soixante secondes", "skipback" },
        { "événement suivant", "nextev" }, { "événement précédent", "prevev" },
        { "recommencer", "restart" },
        { "centre de contrôle", "mc" }, { "aller au centre de contrôle", "mc" },
        { "entrer dans la simulation", "sim" }, { "menu principal", "mainmenu" },
        { "caméra libre", "cam_free" }, { "caméra de bord", "cam_onboard" },
        { "fixe satellite", "cam_sat" }, { "fixe soleil", "cam_sun" }, { "fixe panneaux", "cam_panels" },
        { "recentrer", "home" }, { "zoom avant", "zoomin" }, { "zoom arrière", "zoomout" },
        { "afficher les panneaux", "panels_on" }, { "cacher les panneaux", "panels_off" },
        { "afficher les lignes", "lines_on" }, { "cacher les lignes", "lines_off" },
        { "paramètres", "settings" }, { "fermer le menu", "closemenu" },
        { "changer de langue", "language" }, { "aide", "help" },
    };

    float armedUntil = -1f;
    VRLinkClient link;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
    KeywordRecognizer recognizer;
#endif

    // ---------------------------------------------------------------------------------
    //  Create automatically in the simulator scene (also inside mission control)
    // ---------------------------------------------------------------------------------

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => TryCreate();
        TryCreate();
    }

    static void TryCreate()
    {
        if (Instance != null || LaunchSettings.TutorialMode) return;
        if (FindAnyObjectByType<VRLinkClient>() == null) return;
        new GameObject("Voice Control").AddComponent<VoiceControl>();
    }

    void Awake() { Instance = this; }

    void OnEnable() { VoiceSettings.Changed += Restart; }
    void OnDisable() { VoiceSettings.Changed -= Restart; StopListening(); }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        StopListening();
    }

    void Start()
    {
        link = FindAnyObjectByType<VRLinkClient>();
        Restart();
    }

    // Listen whenever VOICE is on: through the headset's mic while the headset is on, otherwise
    // through Windows' default mic. Putting the headset on or taking it off switches between them.
    bool listeningWanted, listeningHeadset;

    void Update()
    {
        bool want = VoiceSettings.Enabled && !FeatureVideoDirector.Running;   // not while a video records
        bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
        if (want == listeningWanted && (!want || headset == listeningHeadset)) return;
        Restart();
    }

    void Restart()
    {
        listeningWanted = VoiceSettings.Enabled && !FeatureVideoDirector.Running;
        listeningHeadset = UnityEngine.XR.XRSettings.isDeviceActive;
        StopListening();
        if (listeningWanted) StartListening();
    }

    // Names Windows gives the Quest's built-in microphone over Link / Air Link
    // (e.g. "Headset Microphone (Oculus Virtual Audio Device)").
    static readonly string[] HeadsetMicNames = { "oculus", "quest", "meta", "headset microphone", "rift" };

    /// <summary>The headset's built-in microphone, if Windows can see it.</summary>
    public static string HeadsetMicrophone()
    {
        foreach (string d in Microphone.devices)
        {
            string n = d.ToLowerInvariant();
            foreach (string k in HeadsetMicNames) if (n.Contains(k)) return d;
        }
        return null;
    }

    void StartListening()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
        if (!VoiceSettings.Supported)
        {
            Debug.Log("VoiceControl: Windows speech recognition isn't available on this computer; voice commands are off.");
            return;
        }
        if (listeningHeadset)
        {
            // Windows speech hears the Windows *default* recording device, so make the headset's own mic
            // the default while listening (WindowsDefaultMic puts the old one back afterwards).
            string mic = WindowsDefaultMic.UseHeadsetMic(HeadsetMicNames) ?? HeadsetMicrophone();
            if (mic != null)
                Debug.Log("VoiceControl: listening through the headset microphone: \"" + mic + "\".");
            else
            {
                Debug.LogWarning("VoiceControl: no headset microphone found. Connect the headset with Link / Air Link and make " +
                                 "its microphone the default input in Windows Sound settings.");
                Toast(Loc.T("voice_no_mic"), 8f);
            }
        }
        else
        {
            // Desktop: whatever Windows has as its default microphone.
            string mic = WindowsDefaultMic.DefaultMicName();
            if (mic != null)
                Debug.Log("VoiceControl: no headset, listening through the Windows default microphone: \"" + mic + "\".");
            else
            {
                Debug.LogWarning("VoiceControl: no headset and no default microphone in Windows. Plug one in and set it as " +
                                 "the Default Device in Windows Sound settings (Input).");
                Toast(Loc.T("voice_no_mic"), 8f);
            }
        }

        // Windows speech is one shared engine that keeps the microphone it opened when it first started
        // (in the Editor it even survives between Play sessions). Restart it now that the headset mic is
        // the default, or it goes on listening to the old one (the PC's or a webcam's mic).
        if (PhraseRecognitionSystem.Status == SpeechSystemStatus.Running)
        {
            try { PhraseRecognitionSystem.Shutdown(); } catch { }
        }
        PhraseRecognitionSystem.OnError -= OnSpeechError;
        PhraseRecognitionSystem.OnError += OnSpeechError;

        var phrases = new HashSet<string>();
        foreach (string wake in Wakes())
        {
            phrases.Add(wake);
            phrases.Add("hey " + wake);
            foreach (string c in Commands.Keys) phrases.Add(wake + " " + c);   // all in one go
        }
        foreach (string c in Commands.Keys) phrases.Add(c);                  // after the wake word
        try
        {
            recognizer = new KeywordRecognizer(new List<string>(phrases).ToArray(), ConfidenceLevel.Medium);
            recognizer.OnPhraseRecognized += OnPhrase;
            recognizer.Start();
            Debug.Log("VoiceControl: listening for \"" + wakeWord + "\" (" + phrases.Count + " phrases).");
        }
        catch (Exception e)
        {
            recognizer = null;
            Debug.LogWarning("VoiceControl: couldn't start speech recognition (is a microphone connected?). " + e.Message);
        }
#endif
    }

    void StopListening()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
        WindowsDefaultMic.Restore();
        if (recognizer == null) return;
        try
        {
            recognizer.OnPhraseRecognized -= OnPhrase;
            if (recognizer.IsRunning) recognizer.Stop();
            recognizer.Dispose();
        }
        catch { }
        recognizer = null;
        // Shut the shared speech engine too, so the next start opens the (then) default microphone afresh.
        PhraseRecognitionSystem.OnError -= OnSpeechError;
        try { if (PhraseRecognitionSystem.Status == SpeechSystemStatus.Running) PhraseRecognitionSystem.Shutdown(); } catch { }
#endif
    }

    IEnumerable<string> Wakes()
    {
        if (!string.IsNullOrEmpty(wakeWord)) yield return wakeWord.ToLowerInvariant();
        if (!string.IsNullOrEmpty(wakeWordFrench)) yield return wakeWordFrench.ToLowerInvariant();
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
    // Raised on the main thread.
    void OnPhrase(PhraseRecognizedEventArgs args) { Heard(args.text); }

    // The speech engine stopped on its own (microphone unplugged, blocked by Windows privacy settings ...).
    void OnSpeechError(SpeechError error)
    {
        Debug.LogWarning("VoiceControl: Windows speech recognition stopped: " + error +
                         ". Check Windows Settings > Privacy > Microphone (allow desktop apps) and that the headset mic is connected.");
        Toast(Loc.T("voice_no_mic"), 8f);
    }
#endif

    /// <summary>Handle one recognised phrase (public so it can be tested from the Inspector / other scripts).</summary>
    public void Heard(string text)
    {
        if (string.IsNullOrEmpty(text) || TutorialController.Instance != null) return;
        string said = text.Trim().ToLowerInvariant();

        foreach (string wake in Wakes())
        {
            if (said == wake || said == "hey " + wake)
            {
                armedUntil = Time.unscaledTime + listenSeconds;
                Toast(Loc.T("voice_listening"), listenSeconds);
                MicIndicator.Listening(listenSeconds);
                LeanSkin.Click(Camera.main != null ? Camera.main.transform.position : Vector3.zero);
                return;
            }
            string prefix = wake + " ";
            if (said.StartsWith(prefix)) { Run(said.Substring(prefix.Length)); return; }
        }

        if (Time.unscaledTime <= armedUntil) Run(said);      // a command after the wake word
    }

    void Run(string phrase)
    {
        string id = null;
        foreach (var kv in Commands)
            if (string.Equals(kv.Key, phrase, StringComparison.OrdinalIgnoreCase)) { id = kv.Value; break; }
        if (id == null) return;
        armedUntil = -1f;
        MicIndicator.Heard();
        if (Do(id)) Toast(Loc.F("voice_heard", phrase), 2.5f);
    }

    // ---------------------------------------------------------------------------------
    //  The commands
    // ---------------------------------------------------------------------------------

    bool Do(string id)
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        VRViewRig rig = VRViewRig.Instance;
        bool mc = LaunchSettings.MissionControlMode;
        PauseMenu menu = PauseMenu.Instance;

        switch (id)
        {
            case "pause": if (link == null) return false; link.SetPaused(true); return true;
            case "play": if (link == null) return false; if (menu != null && menu.IsOpen) menu.Close(); link.SetPaused(false); return true;
            case "faster": if (link == null) return false; link.Faster(); return true;
            case "slower": if (link == null) return false; link.Slower(); return true;
            case "skipfwd": if (link == null) return false; link.SkipForward(); return true;
            case "skipback": if (link == null) return false; link.SkipBack(); return true;
            case "nextev": if (link == null) return false; link.NextEvent(); return true;
            case "prevev": if (link == null) return false; link.PreviousEvent(); return true;
            case "restart": if (link == null) return false; link.Restart(); return true;

            case "mc":
                if (mc) return false;
                return GoTo(LaunchSettings.MissionControlScene, true);
            case "sim":
                if (mc && MissionControl.Instance != null) { MissionControl.Instance.OnButton("enter"); return true; }
                return false;
            case "mainmenu":
                if (mc && MissionControl.Instance != null) { MissionControl.Instance.OnButton("menu"); return true; }
                LaunchSettings.MissionControlMode = false;
                return GoTo(LaunchSettings.IntroScene, false);

            case "cam_free": return SetCamera(VRViewRig.View.Orbit);
            case "cam_onboard": return SetCamera(VRViewRig.View.Onboard);
            case "cam_sat": return SetCamera(VRViewRig.View.SatelliteFixed);
            case "cam_sun": return SetCamera(VRViewRig.View.SunFixed);
            case "cam_panels": return SetCamera(VRViewRig.View.PanelsFixed);
            case "home": if (rig == null || mc) return false; rig.GoHome(); return true;
            case "zoomin": if (rig == null) return false; rig.ZoomBy(zoomStep); return true;
            case "zoomout": if (rig == null) return false; rig.ZoomBy(1f / zoomStep); return true;

            case "panels_on": return Panels(p => p.show = true);
            case "panels_off": return Panels(p => p.show = false);
            case "panels_home": return Panels(p => { p.show = true; p.Home(); });
            case "lines_on": return Lines(l => l.show = true);
            case "lines_off": return Lines(l => l.show = false);
            case "vel_on": return Lines(l => { l.show = true; l.showVelocity = true; });
            case "vel_off": return Lines(l => l.showVelocity = false);

            case "settings": if (menu == null) return false; if (!menu.IsOpen) menu.Open(); return true;
            case "closemenu": if (menu == null || !menu.IsOpen) return false; menu.Close(); return true;
            case "language": Loc.Toggle(); return true;
            case "help": Toast(Loc.F("voice_help", wakeWord), 10f); return false;   // the help is the message
        }
        return false;
    }

    bool SetCamera(VRViewRig.View v)
    {
        if (LaunchSettings.MissionControlMode && MissionControl.Instance != null)
        {
            int i = Array.IndexOf(VRViewRig.AllViews, v);
            MissionControl.Instance.OnButton("cam" + i);             // on the big monitor
            return true;
        }
        VRViewRig rig = VRViewRig.Instance;
        if (rig == null) return false;
        if (rig.CurrentView != v) rig.SetView(v);
        return true;
    }

    static bool Panels(Action<SatelliteInfoPanel> a)
    {
        var p = FindAnyObjectByType<SatelliteInfoPanel>();
        if (p == null) return false;
        a(p);
        return true;
    }

    static bool Lines(Action<SunEarthIndicators> a)
    {
        var l = FindAnyObjectByType<SunEarthIndicators>();
        if (l == null) return false;
        a(l);
        return true;
    }

    bool GoTo(string scene, bool keepTime)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogWarning("VoiceControl: scene '" + scene + "' is not in the build settings.");
            return false;
        }
        if (keepTime) LaunchSettings.RememberTime(link);
        SceneManager.LoadSceneAsync(scene);
        return true;
    }

    void Toast(string text, float seconds)
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (link != null) link.ShowToast(text, seconds);
    }
}
