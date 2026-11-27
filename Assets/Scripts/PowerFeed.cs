using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

// =====================================================================================
//  PowerFeed — the power data from channel 2 of the VR interface (smo-vr/1, issue 2), used only
//  while POWER DATA is on (pause menu > SETTINGS > POWER DATA, see PowerSettings; separate from
//  PANEL INFO). Off, and during the guided tour, it opens no connection and every power visual
//  is hidden.
//
//  Where the numbers come from, best first:
//    1. CHANNEL 2      live: its own TCP connection to <host>:8102 next to VRLinkClient's 8100
//                      (or VRLinkClient itself, if it was pointed at 8102);
//                      file playback: a recording that has "power" blocks (sample_vr_power,
//                      or a session recorded from channel 2).
//    2. ESTIMATE       no channel 2 data: worked out from channel 1 the same way vr_stub.py
//                      does (Sun on each face and flap, about 30 W per sunlit flap, 15.5 W per
//                      sunlit face, 20 W of load). Labelled ESTIMATE on the panel; there is no
//                      battery, bus or string data in this mode.
//
//  Used by: the POWER panel (SatelliteInfoPanel, 5th panel), PowerGraph (history), PowerVisuals
//  (flap glow, sunlit faces) and the mission control power monitor. Load shedding and lost solar
//  strings go into the events list (channel 2 only).
//
//  The panel rotation angle (power.wings.sada_angle_deg) is DO NOT USE for the VR project and is
//  deliberately not parsed.
// =====================================================================================

[DefaultExecutionOrder(55)]   // after VRLinkClient (50), before SatelliteModel (60) and the panels (110)
public class PowerFeed : MonoBehaviour
{
    public const int DefaultPort = 8102;
    public static PowerFeed Instance { get; private set; }

    [Header("Channel 2 (power)")]
    public int powerPort = DefaultPort;
    [Tooltip("Channel 2 frames older than this count as gone (the estimate takes over).")]
    public float staleSeconds = 5f;

    [Header("History graph")]
    [Tooltip("How far back the graph reaches: one orbit is about 5670 s.")]
    public float historySeconds = 5670f;
    public int maxLiveSamples = 6000;

    [Header("Estimate (no channel 2): the same figures as vr_stub.py")]
    public float estFlapWatts = 30.1f;
    public float estFaceWatts = 15.5f;
    public float estLoadWatts = 20f;

    public enum Mode { Off, Channel2, Estimate, NoData }

    public Mode CurrentMode { get; private set; }
    public PowerData Latest { get; private set; }
    public double LatestMet { get; private set; }
    public bool InEclipse { get; private set; }
    public VRLinkClient Link { get { return link; } }

    /// <summary>Power data is in use: the POWER DATA setting is on, and not during the guided tour
    /// (except on the tour's own power step, see <see cref="TutorialShowPower"/>).</summary>
    public static bool Active
    {
        get { return (PowerSettings.Enabled && TutorialController.Instance == null) || TutorialShowPower; }
    }

    /// <summary>Set by the guided tour on its power step: shows the POWER panel and the flap glow for that
    /// step only, whatever the POWER DATA setting.</summary>
    public static bool TutorialShowPower;

    // ---- the history graph switch (key 6, or the button on the mission control power monitor) ----
    const string GraphPref = "EOSAT_PowerGraph";
    static bool graphLoaded, showGraph;
    public static event Action GraphChanged;

    public static bool ShowGraph
    {
        get
        {
            if (!graphLoaded) { graphLoaded = true; try { showGraph = PlayerPrefs.GetInt(GraphPref, 0) == 1; } catch { } }
            return showGraph;
        }
        set
        {
            if (ShowGraph == value) return;
            showGraph = value;
            try { PlayerPrefs.SetInt(GraphPref, value ? 1 : 0); PlayerPrefs.Save(); } catch { }
            if (GraphChanged != null) GraphChanged();
        }
    }

    public static void ToggleGraph() { ShowGraph = !ShowGraph; }

    public struct Sample
    {
        public double t;
        public float gen, used, soc;
        public bool hasSoc, eclipse;
    }

    VRLinkClient link;
    readonly List<Sample> live = new List<Sample>();
    PowerData prevForEvents;
    bool fileEventsScanned;
    PowerFrame lastFrame;
    float lastRx = -999f;

    // ---- network thread ----
    readonly object rxLock = new object();
    PowerFrame pending;
    Thread thread;
    volatile bool running, netConnected;
    TcpClient activeClient;
    string threadHost;
    int threadPort;

    // ---------------------------------------------------------------------------------
    //  Automatic install: one PowerFeed next to every VRLinkClient (like SatelliteModel)
    // ---------------------------------------------------------------------------------

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => Install();
        Install();
    }

    static void Install()
    {
        foreach (VRLinkClient l in FindObjectsByType<VRLinkClient>())
            if (l.GetComponent<PowerFeed>() == null) l.gameObject.AddComponent<PowerFeed>().link = l;
    }

    /// <summary>The POWER panel's text (empty if there is no PowerFeed).</summary>
    public static string Readout() { return Instance != null ? Instance.GetReadout() : ""; }

    void Awake() { Instance = this; }

    void Start()
    {
        if (link == null) link = GetComponent<VRLinkClient>();
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (link != null && link.satellite != null && link.satellite.GetComponent<PowerVisuals>() == null)
            link.satellite.gameObject.AddComponent<PowerVisuals>().feed = this;
    }

    void OnDisable() { StopThread(); }

    void OnDestroy()
    {
        StopThread();
        if (Instance == this) Instance = null;
    }

    // ---------------------------------------------------------------------------------
    //  Every frame: pick the best source
    // ---------------------------------------------------------------------------------

    void Update()
    {
        if (link == null || !Active)
        {
            if (running) StopThread();
            CurrentMode = Mode.Off;
            Latest = null;
            prevForEvents = null;
            return;
        }

        VRState f = link.LatestFrame;
        PowerData p = null;
        Mode mode = Mode.NoData;
        double met = f != null ? f.met_s : 0;
        bool eclipse = f != null && f.sun != null && f.sun.in_eclipse;

        if (link.IsFilePlayback)
        {
            if (running) StopThread();
            if (f != null)
            {
                if (f.hasPower) { p = f.power; mode = Mode.Channel2; }
                else { p = Estimate(f); mode = Mode.Estimate; }
            }
            if (mode == Mode.Channel2 && !fileEventsScanned) ScanFileEvents();
        }
        else if (link.source == VRLinkClient.Source.Tcp)
        {
            if (f != null && f.hasPower)
            {
                if (running) StopThread();                  // VRLinkClient is on channel 2 itself
                p = f.power;
                mode = Mode.Channel2;
            }
            else
            {
                EnsureThread(link.host, powerPort);
                PowerFrame pf;
                lock (rxLock) { pf = pending; pending = null; }
                if (pf != null) { lastFrame = pf; lastRx = Time.unscaledTime; }
                if (lastFrame != null && Time.unscaledTime - lastRx < staleSeconds)
                {
                    p = lastFrame.power;
                    met = lastFrame.met_s;
                    if (lastFrame.sun != null) eclipse = lastFrame.sun.in_eclipse;
                    mode = Mode.Channel2;
                }
                else if (f != null) { p = Estimate(f); mode = Mode.Estimate; }
            }
            if (p != null) Record(met, p, eclipse, mode == Mode.Channel2);
            if (mode == Mode.Channel2) LiveEvents(met, p);
            else prevForEvents = null;
        }

        Latest = p;
        CurrentMode = mode;
        LatestMet = met;
        InEclipse = eclipse;
    }

    // ---------------------------------------------------------------------------------
    //  The estimate from channel 1 (the stub's own formula, so it matches the sample files)
    // ---------------------------------------------------------------------------------

    static float Lit(VRState f)
    {
        if (f.sun == null || f.sun.in_eclipse) return 0f;
        return Mathf.Clamp01(f.sun.sun_fraction);
    }

    static float Wing(VRState f, bool py)
    {
        WingData w = f.deploy == null ? null : (py ? f.deploy.wing_py : f.deploy.wing_my);
        return w != null ? Mathf.Clamp01(w.fraction) : 0f;
    }

    static float FaceSun(VRState f, int axis, float sign)
    {
        float[] d = f.sun != null ? f.sun.dir_body : null;
        if (d == null || d.Length < 3) return 0f;
        return Mathf.Max(0f, sign * d[axis]);
    }

    float EstimateGenerated(VRState f)
    {
        float lit = Lit(f), sum = 0f;
        for (int axis = 0; axis < 3; axis++)
            sum += (FaceSun(f, axis, 1f) + FaceSun(f, axis, -1f)) * estFaceWatts * lit;
        sum += (Wing(f, true) + Wing(f, false)) * estFlapWatts * lit;
        return sum;
    }

    PowerData Estimate(VRState f)
    {
        float lit = Lit(f);
        var p = new PowerData
        {
            wings = new PowerWings
            {
                wing_py = new PowerWing { power_w = Wing(f, true) * estFlapWatts * lit,
                                          deployed = f.deploy != null && f.deploy.wing_py != null && f.deploy.wing_py.state == "DEPLOYED" },
                wing_my = new PowerWing { power_w = Wing(f, false) * estFlapWatts * lit,
                                          deployed = f.deploy != null && f.deploy.wing_my != null && f.deploy.wing_my.state == "DEPLOYED" },
            },
            body_faces = new PowerFaces
            {
                px = new PowerFace { power_w = FaceSun(f, 0, 1f) * estFaceWatts * lit },
                mx = new PowerFace { power_w = FaceSun(f, 0, -1f) * estFaceWatts * lit },
                py = new PowerFace { power_w = FaceSun(f, 1, 1f) * estFaceWatts * lit },
                my = new PowerFace { power_w = FaceSun(f, 1, -1f) * estFaceWatts * lit },
                pz = new PowerFace { power_w = FaceSun(f, 2, 1f) * estFaceWatts * lit },
                mz = new PowerFace { power_w = FaceSun(f, 2, -1f) * estFaceWatts * lit },
            },
            consumed_w = estLoadWatts,
            battery = null,                                 // not knowable from channel 1
            strings = null,
        };
        p.generated_w = EstimateGenerated(f);
        p.net_w = p.generated_w - p.consumed_w;
        return p;
    }

    // ---------------------------------------------------------------------------------
    //  History (for the graph)
    // ---------------------------------------------------------------------------------

    void Record(double t, PowerData p, bool eclipse, bool channel2)
    {
        if (live.Count > 0)
        {
            double last = live[live.Count - 1].t;
            if (t < last - 1.0) live.Clear();               // the simulator jumped back in time
            else if (t <= last) return;                      // same tick (keepalive repeat)
        }
        live.Add(MakeSample(t, p, eclipse, channel2));
        int drop = 0;
        while (drop < live.Count && (live.Count - drop > maxLiveSamples || live[drop].t < t - historySeconds * 1.5)) drop++;
        if (drop > 0) live.RemoveRange(0, drop);
    }

    static Sample MakeSample(double t, PowerData p, bool eclipse, bool channel2)
    {
        bool soc = channel2 && p.battery != null;
        return new Sample
        {
            t = t,
            gen = p.generated_w,
            used = p.consumed_w,
            soc = soc ? p.battery.soc_pct : 0f,
            hasSoc = soc,
            eclipse = eclipse
        };
    }

    /// <summary>The last <see cref="historySeconds"/> of power, oldest first, and the time of "now".</summary>
    public void GetHistory(List<Sample> outList, out double now)
    {
        outList.Clear();
        now = LatestMet;
        if (link == null || !Active) return;

        if (link.IsFilePlayback)
        {
            now = link.SimTime;
            int n = link.FileFrameCount;
            if (n == 0) return;
            int lo = FirstFrameAtOrAfter(now - historySeconds);
            int hi = FirstFrameAtOrAfter(now + 1e-6) - 1;
            if (hi < lo) return;
            int step = Mathf.Max(1, (hi - lo + 1) / 900);
            for (int i = lo; i <= hi; i += step)
            {
                VRState f = link.GetFileFrame(i);
                bool ecl = f.sun != null && f.sun.in_eclipse;
                if (f.hasPower && f.power != null) outList.Add(MakeSample(f.met_s, f.power, ecl, true));
                else outList.Add(new Sample { t = f.met_s, gen = EstimateGenerated(f), used = estLoadWatts, eclipse = ecl });
            }
            return;
        }

        double from = now - historySeconds;
        foreach (Sample s in live) if (s.t >= from && s.t <= now + 1e-6) outList.Add(s);
    }

    int FirstFrameAtOrAfter(double t)
    {
        int lo = 0, hi = link.FileFrameCount;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (link.GetFileFrame(mid).met_s < t) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    // ---------------------------------------------------------------------------------
    //  Events: load shedding and solar strings (channel 2 only; the estimate has neither)
    // ---------------------------------------------------------------------------------

    void ScanFileEvents()
    {
        fileEventsScanned = true;
        PowerData prev = null;
        for (int i = 0; i < link.FileFrameCount; i++)
        {
            VRState f = link.GetFileFrame(i);
            if (!f.hasPower || f.power == null) { prev = null; continue; }
            if (prev != null) Compare(prev, f.power, f.met_s, false);
            prev = f.power;
        }
    }

    void LiveEvents(double t, PowerData p)
    {
        if (prevForEvents != null && prevForEvents != p) Compare(prevForEvents, p, t, true);
        prevForEvents = p;
    }

    void Compare(PowerData a, PowerData b, double t, bool announce)
    {
        if (a.load_shed_stage != b.load_shed_stage)
        {
            if (b.load_shed_stage > 0) link.AddExtraEvent(t, "ev_loadshed", b.load_shed_stage.ToString(), announce);
            else link.AddExtraEvent(t, "ev_loadshed_off", null, announce);
        }
        StringEvent(a.strings != null ? a.strings.a : null, b.strings != null ? b.strings.a : null, "A", t, announce);
        StringEvent(a.strings != null ? a.strings.b : null, b.strings != null ? b.strings.b : null, "B", t, announce);
    }

    void StringEvent(PowerString a, PowerString b, string name, double t, bool announce)
    {
        if (a == null || b == null || a.enabled == b.enabled) return;
        link.AddExtraEvent(t, b.enabled ? "ev_string_on" : "ev_string_off", name, announce);
    }

    // ---------------------------------------------------------------------------------
    //  The POWER panel text
    // ---------------------------------------------------------------------------------

    static string SubHead { get { return Palette.Tag(Palette.SubHead); } }
    static string Good { get { return Palette.Tag(Palette.Good); } }
    static string Warn { get { return Palette.Tag(Palette.Warn); } }
    static string Hot { get { return Palette.Tag(Palette.Hot); } }
    const string Dim = "<color=#8A96A8>";
    const string End = "</color>";

    static string W(float w) { return Loc.N(w, "0.0"); }

    static float Watts(PowerWing w) { return w != null ? w.power_w : 0f; }
    static float Watts(PowerFace f) { return f != null ? f.power_w : 0f; }

    public string GetReadout()
    {
        var sb = new StringBuilder();
        bool file = link != null && link.IsFilePlayback;
        switch (CurrentMode)
        {
            case Mode.Channel2:
                sb.Append(Good).Append(Loc.T(file ? "pw_src_file" : "pw_src_live")).Append(End);
                break;
            case Mode.Estimate:
                sb.Append(Hot).Append(Loc.T("pw_src_est")).Append(End);
                if (!file && link != null && link.source == VRLinkClient.Source.Tcp)
                    sb.Append('\n').Append(Dim).Append(Loc.F(netConnected ? "pw_waiting" : "pw_no_ch2", link.host + ":" + powerPort)).Append(End);
                break;
            default:
                sb.Append(Dim).Append(Loc.T("pw_none")).Append(End);
                return sb.ToString();
        }
        PowerData p = Latest;
        if (p == null) return sb.ToString();
        bool ch2 = CurrentMode == Mode.Channel2;
        sb.Append('\n');

        // now
        sb.Append(SubHead).Append(Loc.T("h_pw_now")).Append(End);
        if (InEclipse) sb.Append("   ").Append(Warn).Append(Loc.T("eclipse")).Append(End);
        sb.Append('\n');
        sb.Append(Loc.F("pw_gen_used", W(p.generated_w), W(p.consumed_w))).Append('\n');
        bool charging = p.net_w > 0.05f;
        sb.Append(Loc.F("pw_net", (p.net_w >= 0f ? "+" : "") + W(p.net_w))).Append("   ")
          .Append(charging ? Good + Loc.T("pw_charging") : Warn + Loc.T("pw_discharging")).Append(End).Append('\n');

        // battery
        sb.Append(SubHead).Append(Loc.T("h_pw_battery")).Append(End).Append('\n');
        if (ch2 && p.battery != null)
        {
            BatteryData b = p.battery;
            float soc = Mathf.Clamp(b.soc_pct, 0f, 100f);
            int filled = Mathf.RoundToInt(soc / 5f);
            string barColour = soc < 30f ? Warn : soc < 60f ? Hot : Good;
            sb.Append(barColour).Append(new string('|', filled)).Append(End)
              .Append(Dim).Append(new string('|', 20 - filled)).Append(End)
              .Append("  ").Append(Loc.N(soc, "0")).Append(Loc.IsFrench ? " %" : "%").Append('\n');
            sb.Append(Loc.F("pw_batt", Loc.N(b.voltage_v, "0.0"), (b.current_a >= 0f ? "+" : "") + Loc.N(b.current_a, "0.00"),
                            Loc.N(b.temp_c, "0"))).Append('\n');
            sb.Append(Loc.F("pw_bus", Loc.N(p.bus_voltage_v, "0.0"))).Append("   ");
            sb.Append(p.load_shed_stage > 0 ? Warn + Loc.F("pw_shed", p.load_shed_stage) + End : Loc.T("pw_shed_none")).Append('\n');
            if (p.strings != null)
                sb.Append(Loc.F("pw_strings", StringState(p.strings.a), StringState(p.strings.b))).Append('\n');
        }
        else
        {
            sb.Append(Dim).Append(Loc.T("pw_batt_na")).Append(End).Append('\n');
        }

        // where it comes from
        sb.Append(SubHead).Append(Loc.T("h_pw_sources")).Append(End).Append('\n');
        if (p.wings != null)
            sb.Append(Loc.F("pw_flaps", W(Watts(p.wings.wing_py)), W(Watts(p.wings.wing_my)))).Append('\n');
        if (p.body_faces != null)
        {
            PowerFaces f = p.body_faces;
            sb.Append(Loc.F("pw_faces", W(Watts(f.px)), W(Watts(f.mx)), W(Watts(f.py)), W(Watts(f.my)),
                            W(Watts(f.pz)), W(Watts(f.mz)))).Append('\n');
        }
        if (!ShowGraph) sb.Append(Dim).Append(Loc.T("pw_graph_hint")).Append(End);
        return sb.ToString().TrimEnd('\n');
    }

    static string StringState(PowerString s)
    {
        if (s == null) return "-";
        return s.enabled ? Good + Loc.T("pw_on") + End : Warn + Loc.T("pw_off") + End;
    }

    // ---------------------------------------------------------------------------------
    //  Channel 2 connection (background thread; only the newest frame is kept)
    // ---------------------------------------------------------------------------------

    void EnsureThread(string host, int port)
    {
        if (running && host == threadHost && port == threadPort) return;
        StopThread();
        threadHost = host;
        threadPort = port;
        running = true;
        thread = new Thread(NetLoop) { IsBackground = true, Name = "PowerFeed" };
        thread.Start();
    }

    void StopThread()
    {
        running = false;
        TcpClient c = activeClient;
        try { if (c != null) c.Close(); } catch { }
        if (thread != null && thread.IsAlive) thread.Join(500);
        thread = null;
        netConnected = false;
        lastFrame = null;
        lock (rxLock) pending = null;
    }

    void NetLoop()
    {
        while (running)
        {
            TcpClient client = null;
            try
            {
                client = new TcpClient();
                client.NoDelay = true;
                var task = client.ConnectAsync(threadHost, threadPort);
                if (!task.Wait(3000)) throw new TimeoutException("connect timed out");
                activeClient = client;
                netConnected = true;
                ReadLoop(client.Client);
            }
            catch (Exception) { }
            finally
            {
                netConnected = false;
                activeClient = null;
                try { if (client != null) client.Close(); } catch { }
            }
            for (int waited = 0; running && waited < 2000; waited += 100) Thread.Sleep(100);   // reconnect every 2 s
        }
    }

    void ReadLoop(Socket sock)
    {
        var buf = new byte[65536];
        var line = new List<byte>(8192);
        while (running)
        {
            if (!sock.Poll(200000, SelectMode.SelectRead)) continue;
            int n = sock.Receive(buf);
            if (n == 0) return;
            for (int i = 0; i < n; i++)
            {
                byte b = buf[i];
                if (b == (byte)'\n')
                {
                    if (line.Count > 0) HandleLine(Encoding.UTF8.GetString(line.ToArray()));
                    line.Clear();
                }
                else if (line.Count < 1 << 20) line.Add(b);
            }
        }
    }

    void HandleLine(string raw)
    {
        raw = raw.Trim();
        if (raw.Length == 0) return;
        if (raw.IndexOf("\"hello\"", StringComparison.Ordinal) >= 0)
        {
            try
            {
                MessageHeader h = JsonUtility.FromJson<MessageHeader>(raw);
                if (h != null && h.type == "hello" && (h.schema == null || !h.schema.StartsWith("smo-vr/1")))
                    running = false;                        // a different major version: stop (ICD §4)
            }
            catch (Exception) { }
            return;
        }
        if (raw.IndexOf("\"power\"", StringComparison.Ordinal) < 0) return;   // not a channel 2 frame
        PowerFrame f;
        try { f = JsonUtility.FromJson<PowerFrame>(raw); }
        catch (Exception) { return; }                       // skip lines that don't parse (ICD §8)
        if (f == null || f.type != "state" || f.power == null) return;
        lock (rxLock) pending = f;
    }
}

// =====================================================================================
//  Channel 2 message classes (ICD issue 2, §5a). Field names must match the JSON keys.
//  power.wings.sada_angle_deg is DO NOT USE and left out on purpose.
// =====================================================================================

[Serializable]
public class PowerFrame
{
    public string type;
    public int seq;
    public double met_s;
    public SunData sun;
    public PowerData power;
}

[Serializable]
public class PowerData
{
    public float bus_voltage_v;
    public float generated_w, consumed_w, net_w;
    public PowerWings wings;
    public PowerFaces body_faces;
    public PowerStrings strings;
    public BatteryData battery;
    public int load_shed_stage;     // 0 = nothing shed, 1-3 = more and more loads switched off
}

[Serializable]
public class PowerWings
{
    public PowerWing wing_py;
    public PowerWing wing_my;
}

[Serializable]
public class PowerWing
{
    public float current_a, power_w;
    public bool deployed;
}

[Serializable]
public class PowerFaces
{
    public PowerFace px, mx, py, my, pz, mz;
}

[Serializable]
public class PowerFace
{
    public float current_a, power_w;
}

[Serializable]
public class PowerStrings
{
    public PowerString a, b;
}

[Serializable]
public class PowerString
{
    public float voltage_v, current_a;
    public bool enabled;
}

[Serializable]
public class BatteryData
{
    public float soc_pct, voltage_v, current_a, temp_c;   // current + = charging
    public bool charging;
}
