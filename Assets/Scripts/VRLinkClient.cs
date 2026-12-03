using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

// =====================================================================================
//  VRLinkClient — live smo-vr/1 client for EOSAT-1 (docs: VR_INTERFACE_ICD.pdf, README.pdf)
// =====================================================================================
//
//  Connects to the simulator (or vr_stub.py) over TCP, port 8100, reads one JSON object
//  per line, and moves your satellite / Earth / Sun exactly like CsvPlayback does.
//  It also sends the optional "status" line back once a second so the instructor
//  console (and the stub's link table) shows your headset as OK.
//
//  Two sources (pick in the Inspector):
//    Tcp        — live: connect to <laptop-ip>:8100 (start the server with: python vr_stub.py)
//    NdjsonFile — offline: play sample_vr_frames.json (the .ndjson file renamed so Unity
//                 imports it as a TextAsset) through the same JSON parser.
//
//  File playback extras (NdjsonFile source):
//    * pause, speed up / slow down, skip forward / back
//    * BREAKPOINTS: important events are found in the file automatically (antenna deploys,
//      solar wings deploy, eclipse in/out, mission phase changes, tumbling starts/stops,
//      imaging slew, ground contact...) and you can jump to the next / previous one.
//      Add your own in "Custom Breakpoints".
//    * while the satellite tumbles, playback runs faster (x10 by default) to get through it.
//  PlaybackController reads the keys / controller buttons and calls the methods below.
//  In live TCP mode the simulator owns time, so these controls only show a message.
//
//  Robustness rules from ICD §8 that this script follows:
//    * unknown fields / message types are ignored
//    * a line that doesn't parse is skipped (the connection stays up)
//    * seq gaps / repeats and sim_time jumps are handled (snap instead of interpolate)
//    * reconnects every 2 s when the socket drops
//    * all socket I/O runs on a background thread; only the newest frame reaches Update()
//  Test it with:  python vr_stub.py --chaos
// =====================================================================================

[DefaultExecutionOrder(50)]
public class VRLinkClient : MonoBehaviour
{
    public enum Source { Tcp, NdjsonFile }

    [Serializable]
    public class CustomBreakpoint
    {
        public double timeSeconds;            // met_s in the file
        public string labelEnglish = "My breakpoint";
        public string labelFrench = "Mon point d'arrêt";
    }

    public class MissionEvent
    {
        public double t;                      // met_s
        public string key;                    // Loc key, e.g. "ev_antenna_deployed"
        public string arg;                    // optional {0}
        public string arg2;                   // optional {1}
        public CustomBreakpoint custom;
        public string Label
        {
            get
            {
                if (custom != null) return Loc.IsFrench ? custom.labelFrench : custom.labelEnglish;
                // state codes (STOWED, JAMMED...) are translated when shown, so a language switch applies
                string a1 = key == "ev_antenna_state" || key == "ev_scmode" || key == "ev_aocs" || key == "ev_phase" ?Loc.State(arg) : arg;
                string a2 = key == "ev_wing_state" ? Loc.State(arg2) : arg2;
                return Loc.F(key, a1, a2);
            }
        }
    }

    [Header("Source")]
    public Source source = Source.Tcp;

    [Header("TCP connection (ICD §2)")]
    public string host = "127.0.0.1";
    public int port = 8100;
    public float reconnectSeconds = 2f;

    [Header("Status line back to the server (ICD §7)")]
    public bool sendStatus = true;
    public string teamName = "T07";           // <= 32 chars, shown on the instructor console
    public string statusText = "Unity headset";
    public float targetFps = 72f;              // sets FRAMERATE_OK when we hold ~90% of this

    [Header("Offline file (sample_vr_frames.ndjson renamed to .json)")]
    [Tooltip("The built-in recording. The intro screen's RECORDINGS list (+) can pick another one instead.")]
    public TextAsset ndjsonFile;

    [Header("Saving live sessions (RecordingLibrary)")]
    [Tooltip("Write every live session to the Recordings folder, so it can be played back later from the intro screen.")]
    public bool saveLiveSessions = true;
    public bool loopFile = true;

    [Header("File playback controls")]
    public float playbackSpeed = 30f;          // sim seconds per real second
    public float[] speedSteps = { 1f, 2f, 5f, 10f, 30f, 60f, 120f };   // capped at MaxPlaybackSpeed (x120)
    public float skipSeconds = 60f;            // arrow keys / grip buttons
    public bool startPaused = false;

    [Header("Breakpoints (important events in the file)")]
    public float breakpointLeadSeconds = 10f;  // land this many sim seconds before the event
    public bool pauseAtEachEvent = false;      // stop playback when an event is reached
    public bool includeModeEvents = true;      // spacecraft / attitude control mode changes
    public bool includeEclipseEvents = true;
    public bool includeContactEvents = true;
    public List<CustomBreakpoint> customBreakpoints = new List<CustomBreakpoint>();

    [Header("Tumbling (comfort)")]
    public float tumbleRateThreshold = 1.0f;   // deg/s; above this the satellite counts as tumbling
    public bool fastForwardTumbles = true;
    public float tumbleSpeedMultiplier = 10f;  // "speed through it": x10 the normal speed

    [Header("Your scene objects")]
    public Transform satellite;
    public Transform earth;
    public Transform sun;                      // any object placed in the Sun's direction
    public Light sunLight;                     // optional directional light, aimed from the Sun
    public Behaviour csvPlaybackToDisable;     // drag CsvPlayback here so the two don't fight

    [Header("Scale (same meaning as CsvPlayback)")]
    public float kmPerUnit = 10f;
    public bool resizeEarthToScale = true;
    public float sunDistanceUnits = 2000f;
    public float earthTextureOffsetDeg = 0f;

    [Header("Smoothing (live)")]
    public bool interpolate = true;
    public float snapAboveSpeed = 10f;         // ICD §3: at high time acceleration snap instead
    public float snapIfSimJumpSeconds = 120f;  // sim_time jumps (breakpoint loaded, story loops)

    [Header("Deployment visuals (optional)")]
    public Transform wingPlusY;                // model posed DEPLOYED in the editor
    public Transform wingMinusY;
    public Vector3 wingHingeAxisLocal = Vector3.forward;
    public float wingPlusYStowedAngle = 90f;   // rotation from deployed to stowed about the hinge
    public float wingMinusYStowedAngle = -90f;
    public GameObject antennaDeployedModel;    // shown when antenna.deployed is true
    public GameObject antennaStowedModel;      // shown otherwise

    [Header("Debug")]
    public bool logEveryFrame = false;

    // ---------------------------------------------------------------------------------
    //  Public read-only info for other scripts
    // ---------------------------------------------------------------------------------
    public VRState LatestFrame { get; private set; }
    public bool IsConnected { get { return connected; } }
    public bool IsFilePlayback { get { return source == Source.NdjsonFile && fileFrames.Count >= 2; } }
    public bool IsPaused { get { return paused; } }
    public bool IsTumbling { get { return tumbling; } }
    public float BodyRateDegS { get { return bodyRate; } }
    public bool FastForwarding { get { return IsFilePlayback && tumbling && fastForwardTumbles && !paused; } }
    public float EffectiveSpeed { get { return playbackSpeed * (FastForwarding ? tumbleSpeedMultiplier : 1f); } }
    public double SimTime { get { return IsFilePlayback ? fileSimTime : (LatestFrame != null ? LatestFrame.met_s : 0); } }
    /// <summary>Recorded frames (file playback), sorted by mission time. Used by the ground track map.</summary>
    public int FileFrameCount { get { return fileFrames.Count; } }
    public VRState GetFileFrame(int i) { return fileFrames[i]; }
    public double StartTime { get { return fileFrames.Count > 0 ? fileFrames[0].met_s : 0; } }
    public double EndTime { get { return fileFrames.Count > 0 ? fileFrames[fileFrames.Count - 1].met_s : 0; } }
    public IList<MissionEvent> Events { get { return events; } }
    /// <summary>Raised (main thread) when playback reaches an event, or live data produces one.
    /// TumbleWarning uses it for the one-flash ANTENNA JAMMED alert.</summary>
    public event Action<MissionEvent> EventReached;
    public string Toast { get { return Time.unscaledTime < toastUntil ? toastText : null; } }
    public string ConnectionInfo { get { return ConnText(); } }

    // ICD §7 status-word bits
    public const int RX_OK = 0x0001, PARSE_OK = 0x0002, RENDERING = 0x0004, DATA_FRESH = 0x0008,
                     DEPLOY_SHOWN = 0x0010, FRAMERATE_OK = 0x0020;

    const string SCHEMA_MAJOR = "smo-vr/1";
    const float EARTH_RADIUS_KM = 6371f;

    // connection state codes (set on the network thread, turned into text on the main thread)
    const int CONN_IDLE = 0, CONN_CONNECTING = 1, CONN_CONNECTED = 2, CONN_FAILED = 3,
              CONN_CLOSED = 4, CONN_STOPPED = 5, CONN_FILE = 6;

    // ---- shared between threads ----
    readonly object frameLock = new object();
    VRState pendingFrame;                       // newest parsed frame, waiting for Update()
    Thread netThread;
    volatile bool running;
    volatile bool connected;
    volatile int connCode = CONN_IDLE;
    volatile string connDetail = "";
    volatile bool lastParseOk;
    volatile int framesReceived, badLines;
    volatile int seqApplied = -1;
    volatile float measuredFps;
    volatile bool showsDeploy;
    long lastFrameTicks = -1;                   // Stopwatch ticks, Interlocked
    long lastRenderTicks = -1;
    TcpClient activeClient;
    static readonly Stopwatch clock = Stopwatch.StartNew();
    volatile string serverSource = "";

    // ---- main thread only ----
    Pose3 from, to, shown;
    bool haveShown;
    float blendStart, blendDuration = 1f, lastArrival = -1f;
    Quaternion wingPYDeployedRot, wingMYDeployedRot;
    readonly List<VRState> fileFrames = new List<VRState>();
    readonly List<MissionEvent> events = new List<MissionEvent>();
    double fileSimTime;
    int fileIndex;
    int nextEventIndex;                         // first event with t > fileSimTime
    bool paused;
    bool tumbling;
    float bodyRate;
    string toastText;
    float toastUntil;

    // =================================================================================
    //  Unity lifecycle
    // =================================================================================

    void Awake()
    {
        // If we came from the intro screen, use the data source it chose (live TCP or file).
        LaunchSettings.ApplyTo(this);
    }

    void Start()
    {
        if (satellite == null || earth == null || sun == null)
        {
            Debug.LogError("VRLinkClient: assign satellite, earth and sun in the Inspector.");
            enabled = false;
            return;
        }
        if (csvPlaybackToDisable != null) csvPlaybackToDisable.enabled = false;
        SunGlow.Attach(sun);                    // one Sun, glow centred on it (replaces the offset corona)

        satellite.position = Vector3.zero;
        if (resizeEarthToScale)
        {
            float targetDiameter = 2f * EARTH_RADIUS_KM / kmPerUnit;
            Renderer r = earth.GetComponentInChildren<Renderer>();
            float currentDiameter = r != null ? r.bounds.size.x : 1f;
            if (currentDiameter > 0.0001f) earth.localScale *= targetDiameter / currentDiameter;
        }
        if (wingPlusY != null) wingPYDeployedRot = wingPlusY.localRotation;
        if (wingMinusY != null) wingMYDeployedRot = wingMinusY.localRotation;
        showsDeploy = wingPlusY != null || wingMinusY != null || antennaDeployedModel != null;

        if (source == Source.NdjsonFile) LoadNdjsonFile();
        else StartNetwork();
    }

    void OnDisable() { StopNetwork(); }
    void OnApplicationQuit() { StopNetwork(); }

    void Update()
    {
        float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
        measuredFps = measuredFps <= 0f ? 1f / dt : Mathf.Lerp(measuredFps, 1f / dt, 0.05f);
        Interlocked.Exchange(ref lastRenderTicks, clock.ElapsedTicks);

        if (source == Source.Tcp) UpdateLive();
        else if (fileFrames.Count >= 2) UpdateFile();
    }

    // =================================================================================
    //  Tumble detection (both sources)
    // =================================================================================

    static float RateOf(VRState f)
    {
        if (f == null || f.attitude == null || f.attitude.rate_body_deg_s == null) return 0f;
        float[] r = f.attitude.rate_body_deg_s;
        float s = 0f;
        for (int i = 0; i < r.Length && i < 3; i++) s += r[i] * r[i];
        return Mathf.Sqrt(s);
    }

    void UpdateTumble(float rate)
    {
        bodyRate = rate;
        if (!tumbling && rate > tumbleRateThreshold) tumbling = true;
        else if (tumbling && rate < tumbleRateThreshold * 0.8f) tumbling = false;   // hysteresis
    }

    // =================================================================================
    //  Live TCP mode — main thread side
    // =================================================================================

    void UpdateLive()
    {
        VRState f = null;
        lock (frameLock)
        {
            if (pendingFrame != null) { f = pendingFrame; pendingFrame = null; }
        }
        if (f != null) OnNewFrame(f);
        if (!haveShown) return;

        float u = blendDuration > 0f ? Mathf.Clamp01((Time.time - blendStart) / blendDuration) : 1f;
        shown = Pose3.Lerp(from, to, u);
        ApplyPose(shown);
    }

    void OnNewFrame(VRState f)
    {
        VRState prev = LatestFrame;
        LatestFrame = f;
        seqApplied = f.seq;
        UpdateTumble(RateOf(f));
        if (logEveryFrame)
            Debug.Log("VRLink #" + f.seq + " " + f.sim_time + " " + f.mission.phase + " " + f.attitude.aocs_mode);

        // Keepalive repeat while the sim is frozen: same tick, nothing new to move to.
        if (prev != null && prev.tick == f.tick && prev.sim_time == f.sim_time) return;

        DetectLiveEvents(prev, f);
        Pose3 target = Pose3.FromFrame(f);
        float now = Time.time;

        bool snap = !interpolate || !haveShown || prev == null || f.speed > snapAboveSpeed;
        if (prev != null)
        {
            double jump = f.met_s - prev.met_s;
            if (jump < 0 || jump > snapIfSimJumpSeconds) snap = true;   // sim_time jumped
        }

        if (snap)
        {
            from = target; to = target; blendDuration = 0f;
        }
        else
        {
            // Blend from what is on screen now to the new frame over one arrival interval.
            float interval = lastArrival > 0f ? now - lastArrival : 1f;
            blendDuration = Mathf.Clamp(interval, 0.05f, 2f);
            from = shown; to = target;
        }
        blendStart = now;
        lastArrival = now;
        haveShown = true;
        shown = from;
    }

    // =================================================================================
    //  Live TCP mode — background thread (ICD §2, §3, §7, §8)
    // =================================================================================

    // ---- saving the live session to a file (network thread writes, main thread opens / closes) ----
    readonly object recLock = new object();
    System.IO.StreamWriter recWriter;
    string recFile;
    DateTime recStarted;
    int recFrames;
    double recFirst = double.NaN, recLast;

    void StartRecording()
    {
        if (!saveLiveSessions) return;
        try
        {
            recFile = RecordingLibrary.NewLiveFile();
            recStarted = DateTime.Now;
            recFrames = 0; recFirst = double.NaN;
            recWriter = new System.IO.StreamWriter(RecordingLibrary.FullPath(recFile), false, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception e) { recWriter = null; Debug.LogWarning("VRLinkClient: can't save the live session. " + e.Message); }
    }

    void Record(string raw, bool state, double met)
    {
        lock (recLock)
        {
            if (recWriter == null) return;
            try { recWriter.WriteLine(raw); } catch { return; }
            if (!state) return;
            recFrames++;
            if (double.IsNaN(recFirst)) recFirst = met;
            recLast = met;
        }
    }

    void StopRecording()
    {
        int frames; double dur;
        lock (recLock)
        {
            if (recWriter == null) return;
            try { recWriter.Dispose(); } catch { }
            recWriter = null;
            frames = recFrames;
            dur = double.IsNaN(recFirst) ? 0 : Math.Max(0, recLast - recFirst);
        }
        if (frames >= 2)
        {
            RecordingLibrary.AddLive(recFile, recStarted, frames, dur, events, serverSource);
            Debug.Log("VRLinkClient: saved the live session (" + frames + " frames) as " + recFile);
        }
        else
        {
            try { System.IO.File.Delete(RecordingLibrary.FullPath(recFile)); } catch { }   // nothing arrived
        }
    }

    void StartNetwork()
    {
        if (running) return;
        StartRecording();
        running = true;
        netThread = new Thread(NetLoop) { IsBackground = true, Name = "VRLinkClient" };
        netThread.Start();
    }

    void StopNetwork()
    {
        running = false;
        TcpClient c = activeClient;
        try { if (c != null) c.Close(); } catch { }
        if (netThread != null && netThread.IsAlive) netThread.Join(500);
        netThread = null;
        connected = false;
        StopRecording();
    }

    void SetConn(int code, string detail) { connDetail = detail ?? ""; connCode = code; }

    void NetLoop()
    {
        string where = host + ":" + port;
        while (running)
        {
            TcpClient client = null;
            try
            {
                SetConn(CONN_CONNECTING, where);
                client = new TcpClient();
                client.NoDelay = true;
                var task = client.ConnectAsync(host, port);
                if (!task.Wait(3000)) throw new TimeoutException("connect timed out");
                activeClient = client;
                connected = true;
                SetConn(CONN_CONNECTED, where);
                Debug.Log("VRLinkClient: connected to " + where);

                ReadLoop(client.Client);
            }
            catch (Exception e)
            {
                if (running)
                {
                    Exception inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
                    SetConn(CONN_FAILED, inner.Message);
                }
            }
            finally
            {
                connected = false;
                activeClient = null;
                try { if (client != null) client.Close(); } catch { }
            }

            // Reconnect every ~2 s (ICD §8.4), but wake up quickly if we're being stopped.
            int waitedMs = 0, waitMs = (int)(reconnectSeconds * 1000f);
            while (running && waitedMs < waitMs) { Thread.Sleep(100); waitedMs += 100; }
        }
        SetConn(CONN_STOPPED, "");
    }

    void ReadLoop(Socket sock)
    {
        var buf = new byte[65536];
        var line = new List<byte>(8192);
        long nextStatus = clock.ElapsedTicks + Stopwatch.Frequency;

        while (running)
        {
            // Wait up to 200 ms for data so we still send the status line when nothing arrives.
            if (sock.Poll(200000, SelectMode.SelectRead))
            {
                int n = sock.Receive(buf);
                if (n == 0) { SetConn(CONN_CLOSED, ""); return; }
                for (int i = 0; i < n; i++)
                {
                    byte b = buf[i];
                    if (b == (byte)'\n')
                    {
                        if (line.Count > 0) HandleLine(Encoding.UTF8.GetString(line.ToArray()));
                        line.Clear();
                    }
                    else if (line.Count < 1 << 20)    // drop absurdly long garbage instead of growing forever
                    {
                        line.Add(b);
                    }
                }
            }

            if (sendStatus && clock.ElapsedTicks >= nextStatus)
            {
                nextStatus = clock.ElapsedTicks + Stopwatch.Frequency;   // ~1 Hz
                SendStatus(sock);
            }
        }
    }

    void HandleLine(string raw)
    {
        raw = raw.Trim();
        if (raw.Length == 0) return;

        MessageHeader head;
        try
        {
            head = JsonUtility.FromJson<MessageHeader>(raw);
        }
        catch (Exception)
        {
            badLines++;
            lastParseOk = false;
            return;                             // ICD §8.2: skip it and keep going
        }
        if (head == null) { badLines++; lastParseOk = false; return; }

        if (head.type == "hello")
        {
            if (string.IsNullOrEmpty(head.schema) || !head.schema.StartsWith(SCHEMA_MAJOR))
            {
                Debug.LogError("VRLinkClient: server speaks '" + head.schema + "', this client needs " + SCHEMA_MAJOR);
                running = false;                // ICD §4: refuse to run on a different major version
                return;
            }
            serverSource = head.source ?? "";
            Record(raw, false, 0);
            Debug.Log("VRLinkClient: hello from " + head.source + ", schema " + head.schema +
                      ", max " + head.max_rate_hz + " Hz");
            lastParseOk = true;
            return;
        }
        if (head.type != "state") return;       // ICD §8.1: ignore unknown message types

        VRState f;
        try { f = JsonUtility.FromJson<VRState>(raw); }
        catch (Exception) { f = null; }

        if (f == null || !f.IsValid())
        {
            badLines++;
            lastParseOk = false;
            return;
        }

        f.MarkPower(raw);
        lastParseOk = true;
        framesReceived++;
        Record(raw, true, f.met_s);
        Interlocked.Exchange(ref lastFrameTicks, clock.ElapsedTicks);
        lock (frameLock) pendingFrame = f;      // only the newest frame is kept (ICD §8.5)
    }

    void SendStatus(Socket sock)
    {
        long now = clock.ElapsedTicks;
        long lastFrame = Interlocked.Read(ref lastFrameTicks);
        long lastRender = Interlocked.Read(ref lastRenderTicks);
        double frameAgeS = lastFrame < 0 ? double.MaxValue : (now - lastFrame) / (double)Stopwatch.Frequency;
        double renderAgeS = lastRender < 0 ? double.MaxValue : (now - lastRender) / (double)Stopwatch.Frequency;

        int word = 0;
        if (lastFrame >= 0) word |= RX_OK;
        if (lastParseOk) word |= PARSE_OK;
        if (renderAgeS < 1.0) word |= RENDERING;
        if (frameAgeS < 2.0) word |= DATA_FRESH;
        if (showsDeploy) word |= DEPLOY_SHOWN;
        if (measuredFps >= 0.9f * targetFps) word |= FRAMERATE_OK;

        var msg = new StatusMessage
        {
            type = "status",
            team = Truncate(teamName, 32),
            status_word = word,
            state = (word & 0x000F) == 0x000F ? "OK" : "WARN",
            seq_ack = seqApplied < 0 ? 0 : seqApplied,
            fps = Mathf.Round(measuredFps * 10f) / 10f,
            text = Truncate(statusText, 200)
        };
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(msg) + "\n");
        sock.Send(bytes);
    }

    static string Truncate(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= max ? s : s.Substring(0, max);
    }

    // =================================================================================
    //  Offline NDJSON file mode
    // =================================================================================

    void LoadNdjsonFile()
    {
        // The recording picked on the intro screen (RECORDINGS list), else the built-in one.
        // The guided tour always uses the built-in recording (its steps are timed to it).
        string text = null, fileName = null, libraryPath = RecordingLibrary.BuiltInPath;
        string chosen = LaunchSettings.HasChoice && !LaunchSettings.TutorialMode ? LaunchSettings.RecordingPath : null;
        string full = RecordingLibrary.FullPath(chosen);
        if (full != null)
        {
            try
            {
                text = System.IO.File.ReadAllText(full);
                fileName = System.IO.Path.GetFileNameWithoutExtension(full);
                libraryPath = chosen;
            }
            catch (Exception e) { Debug.LogWarning("VRLinkClient: can't read " + full + ", playing the built-in recording. " + e.Message); }
        }
        if (text == null && ndjsonFile != null) { text = ndjsonFile.text; fileName = ndjsonFile.name; }
        if (text == null)
        {
            Debug.LogError("VRLinkClient: Source is NdjsonFile but no file is assigned. " +
                           "Rename sample_vr_frames.ndjson to sample_vr_frames.json, put it in Assets and drag it in.");
            enabled = false;
            return;
        }
        string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int skipped = 0;
        foreach (string raw in lines)
        {
            try
            {
                var head = JsonUtility.FromJson<MessageHeader>(raw);
                if (head == null || head.type != "state") continue;   // skips the hello line
                var f = JsonUtility.FromJson<VRState>(raw);
                if (f != null && f.IsValid()) { f.MarkPower(raw); fileFrames.Add(f); } else skipped++;
            }
            catch (Exception) { skipped++; }
        }
        // A recording can jump back in time (story loops, breakpoint loaded): keep it in order.
        fileFrames.Sort((a, b) => a.met_s.CompareTo(b.met_s));

        Debug.Log("VRLinkClient: loaded " + fileFrames.Count + " state frames from " + fileName +
                  ", skipped " + skipped + ".");
        if (fileFrames.Count < 2) { enabled = false; return; }

        DetectEvents();
        Debug.Log("VRLinkClient: found " + events.Count + " breakpoint events.");
        RecordingLibrary.UpdatePlayed(libraryPath, fileFrames.Count,
                                      fileFrames[fileFrames.Count - 1].met_s - fileFrames[0].met_s, events);

        fileSimTime = fileFrames[0].met_s;
        fileIndex = 0;
        nextEventIndex = 0;
        while (nextEventIndex < events.Count && events[nextEventIndex].t <= fileSimTime) nextEventIndex++;
        paused = startPaused;
        double resume; bool resumePaused;
        if (LaunchSettings.TakeResume(out resume, out resumePaused))
        {
            SeekTo(resume, false);                 // carry on where the last scene left off
            paused = resumePaused;
        }
        SetConn(CONN_FILE, fileName);
    }

    void UpdateFile()
    {
        double start = StartTime, end = EndTime;
        if (!paused) fileSimTime += Time.unscaledDeltaTime * EffectiveSpeed;

        if (fileSimTime >= end)
        {
            if (loopFile) { SeekTo(start, false); }
            else { fileSimTime = end; paused = true; }
        }
        if (fileSimTime < start) fileSimTime = start;

        // Events we play through: announce them (and pause if asked).
        while (nextEventIndex < events.Count && events[nextEventIndex].t <= fileSimTime)
        {
            MissionEvent ev = events[nextEventIndex];
            ShowToast(Loc.F("toast_event", EventsAt(ev.t)), 4f);
            nextEventIndex++;
            if (EventReached != null) EventReached(ev);
            if (pauseAtEachEvent && !FastForwarding)
            {
                fileSimTime = ev.t;
                paused = true;
                break;
            }
        }

        while (fileIndex < fileFrames.Count - 2 && fileFrames[fileIndex + 1].met_s <= fileSimTime) fileIndex++;
        while (fileIndex > 0 && fileFrames[fileIndex].met_s > fileSimTime) fileIndex--;

        VRState a = fileFrames[fileIndex], b = fileFrames[fileIndex + 1];
        float u = Mathf.Clamp01((float)((fileSimTime - a.met_s) / Math.Max(1e-6, b.met_s - a.met_s)));
        LatestFrame = u < 0.5f ? a : b;
        UpdateTumble(Mathf.Lerp(RateOf(a), RateOf(b), u));
        shown = Pose3.Lerp(Pose3.FromFrame(a), Pose3.FromFrame(b), u);
        haveShown = true;
        ApplyPose(shown);
    }

    // =================================================================================
    //  Playback API (PlaybackController calls these)
    // =================================================================================

    public void ShowToast(string text, float seconds = 3f)
    {
        toastText = text;
        toastUntil = Time.unscaledTime + seconds;
    }

    bool RequireFile()
    {
        if (IsFilePlayback) return true;
        ShowToast(Loc.T("live_no_control"), 3f);
        return false;
    }

    public void SetPaused(bool p) { paused = p; }

    public void TogglePause()
    {
        if (!RequireFile()) return;
        paused = !paused;
        ShowToast(Loc.T(paused ? "toast_paused" : "toast_playing"), 1.5f);
    }

    public void Faster() { StepSpeed(+1); }
    public void Slower() { StepSpeed(-1); }

    /// <summary>The fastest playback speed you can step up to (whatever the scene's Speed Steps list holds).</summary>
    public const float MaxPlaybackSpeed = 120f;

    void StepSpeed(int dir)
    {
        if (!RequireFile()) return;
        if (speedSteps == null || speedSteps.Length == 0) speedSteps = new[] { 1f, 10f, 30f, 100f };
        // the steps up to the top speed (x120)
        var steps = new List<float>();
        foreach (float s in speedSteps) if (s > 0f && s <= MaxPlaybackSpeed) steps.Add(s);
        if (steps.Count == 0) steps.Add(Mathf.Min(30f, MaxPlaybackSpeed));
        // find the nearest step, then move one up / down
        int best = 0;
        for (int i = 1; i < steps.Count; i++)
            if (Mathf.Abs(steps[i] - playbackSpeed) < Mathf.Abs(steps[best] - playbackSpeed)) best = i;
        int next = Mathf.Clamp(best + dir, 0, steps.Count - 1);
        playbackSpeed = steps[next];
        ShowToast(Loc.F("toast_speed", Loc.N(playbackSpeed, "0.##")), 1.5f);
    }

    public void SkipForward() { Skip(+skipSeconds); }
    public void SkipBack() { Skip(-skipSeconds); }

    public void Skip(double seconds)
    {
        if (!RequireFile()) return;
        SeekTo(fileSimTime + seconds, false);
        ShowToast(Loc.F(seconds >= 0 ? "toast_skip_fwd" : "toast_skip_back", Loc.N(Math.Abs(seconds), "0")), 1.5f);
    }

    public void Restart()
    {
        if (!RequireFile()) return;
        SeekTo(StartTime, false);
        ShowToast(Loc.T("toast_restart"), 1.5f);
    }

    /// <summary>Jump just before the next important event.</summary>
    public void NextEvent()
    {
        if (!RequireFile()) return;
        foreach (MissionEvent ev in events)
        {
            if (ev.t - breakpointLeadSeconds > fileSimTime + 0.5)
            {
                JumpToEvent(ev);
                return;
            }
        }
        ShowToast(Loc.T("toast_no_next"), 2f);
    }

    /// <summary>Jump just before the previous important event (press again to go further back).</summary>
    public void PreviousEvent()
    {
        if (!RequireFile()) return;
        for (int i = events.Count - 1; i >= 0; i--)
        {
            if (events[i].t - breakpointLeadSeconds < fileSimTime - 2.0)
            {
                // skip other events at the same moment so one press = one moment
                double t = events[i].t;
                while (i > 0 && Math.Abs(events[i - 1].t - t) < 0.5) i--;
                JumpToEvent(events[i]);
                return;
            }
        }
        ShowToast(Loc.T("toast_no_prev"), 2f);
    }

    void JumpToEvent(MissionEvent ev)
    {
        SeekTo(ev.t - breakpointLeadSeconds, true);
        ShowToast(Loc.F("toast_jump", EventsAt(ev.t)), 4f);
    }

    public void SeekTo(double t, bool keepUpcomingEvents)
    {
        if (fileFrames.Count < 2) return;
        fileSimTime = Math.Max(StartTime, Math.Min(EndTime, t));
        // events before the new time are "done"; with keepUpcomingEvents the one we jumped to still fires
        nextEventIndex = 0;
        while (nextEventIndex < events.Count && events[nextEventIndex].t <= fileSimTime) nextEventIndex++;
    }

    /// <summary>All event labels at (about) the same time, joined with " / ".</summary>
    string EventsAt(double t)
    {
        var sb = new StringBuilder();
        foreach (MissionEvent ev in events)
        {
            if (Math.Abs(ev.t - t) > 0.5) continue;
            if (sb.Length > 0) sb.Append(" / ");
            sb.Append(ev.Label);
        }
        return sb.ToString();
    }

    public MissionEvent UpcomingEvent()
    {
        foreach (MissionEvent ev in events) if (ev.t > fileSimTime + 0.01) return ev;
        return null;
    }

    // =================================================================================
    //  Breakpoint detection — compare each frame with the previous one
    // =================================================================================

    void AddEvent(double t, string key, string arg = null, string arg2 = null)
    {
        events.Add(new MissionEvent { t = t, key = key, arg = arg, arg2 = arg2 });
    }

    /// <summary>An event found by another script (PowerFeed: load shedding, solar strings). It joins the
    /// breakpoint list in time order; with <paramref name="announce"/> (live data) it also shows a toast
    /// and raises <see cref="EventReached"/>.</summary>
    public void AddExtraEvent(double t, string key, string arg = null, bool announce = true)
    {
        var ev = new MissionEvent { t = t, key = key, arg = arg };
        events.Add(ev);
        events.Sort((x, y) => x.t.CompareTo(y.t));
        if (IsFilePlayback)
        {
            nextEventIndex = 0;
            while (nextEventIndex < events.Count && events[nextEventIndex].t <= fileSimTime) nextEventIndex++;
            return;
        }
        if (events.Count > MaxLiveEvents) events.RemoveRange(0, events.Count - MaxLiveEvents);
        if (!announce) return;
        ShowToast(Loc.F("toast_event", ev.Label), 4f);
        if (EventReached != null) EventReached(ev);
    }

    void DetectEvents()
    {
        events.Clear();
        VRState first = fileFrames[0];
        AddEvent(first.met_s, "ev_start");

        bool tumbleState = RateOf(first) > tumbleRateThreshold;
        if (tumbleState) AddEvent(first.met_s, "ev_tumble_start");

        for (int i = 1; i < fileFrames.Count; i++)
            CompareFrames(fileFrames[i - 1], fileFrames[i], ref tumbleState);

        foreach (CustomBreakpoint cb in customBreakpoints)
            if (cb != null) events.Add(new MissionEvent { t = cb.timeSeconds, custom = cb });

        events.Sort((x, y) => x.t.CompareTo(y.t));
    }

    // Live data: the same detection, frame by frame, so the events panel works with TCP too.
    bool liveTumbleState, liveDetectStarted;
    const int MaxLiveEvents = 200;

    void DetectLiveEvents(VRState prev, VRState f)
    {
        if (!liveDetectStarted || prev == null || f.met_s < prev.met_s)
        {
            // first frame, or the instructor jumped back in time: start a fresh log
            liveDetectStarted = true;
            liveTumbleState = RateOf(f) > tumbleRateThreshold;
            if (prev == null || f.met_s < prev.met_s) { events.Clear(); AddEvent(f.met_s, "ev_start"); }
            if (liveTumbleState) AddEvent(f.met_s, "ev_tumble_start");
            return;
        }
        int before = events.Count;
        CompareFrames(prev, f, ref liveTumbleState);
        if (events.Count > before)
        {
            ShowToast(Loc.F("toast_event", EventsAt(f.met_s)), 4f);
            if (EventReached != null) for (int i = before; i < events.Count; i++) EventReached(events[i]);
        }
        if (events.Count > MaxLiveEvents) events.RemoveRange(0, events.Count - MaxLiveEvents);
    }

    // One step of event detection: what changed between frame a and the next frame b.
    void CompareFrames(VRState a, VRState b, ref bool tumbleState)
    {
        double t = b.met_s;

        if (b.mission.phase != a.mission.phase) AddEvent(t, "ev_phase", b.mission.phase);
        if (includeModeEvents && b.mission.sc_mode != a.mission.sc_mode) AddEvent(t, "ev_scmode", b.mission.sc_mode);
        if (includeModeEvents && b.attitude.aocs_mode != a.attitude.aocs_mode) AddEvent(t, "ev_aocs", b.attitude.aocs_mode);
        if (b.attitude.pointing != a.attitude.pointing && b.attitude.pointing == "TARGET_TRACK") AddEvent(t, "ev_target");

        string an0 = a.deploy.antenna.state, an1 = b.deploy.antenna.state;
        if (an1 != an0)
        {
            if (an1 == "DEPLOYED") AddEvent(t, "ev_antenna_deployed");
            else if (an1 == "JAMMED") AddEvent(t, "ev_antenna_jammed");
            else AddEvent(t, "ev_antenna_state", an1);
        }

        WingEvent(a.deploy.wing_py, b.deploy.wing_py, "+Y", t);
        WingEvent(a.deploy.wing_my, b.deploy.wing_my, "-Y", t);

        if (includeEclipseEvents && b.sun.in_eclipse != a.sun.in_eclipse)
            AddEvent(t, b.sun.in_eclipse ? "ev_ecl_in" : "ev_ecl_out");

        if (includeContactEvents && b.mission.in_contact != a.mission.in_contact)
            AddEvent(t, b.mission.in_contact ? "ev_aos" : "ev_los",
                     b.mission.in_contact ? b.mission.ground_station : a.mission.ground_station);

        float rate = RateOf(b);
        if (!tumbleState && rate > tumbleRateThreshold) { tumbleState = true; AddEvent(t, "ev_tumble_start"); }
        else if (tumbleState && rate < tumbleRateThreshold * 0.8f) { tumbleState = false; AddEvent(t, "ev_tumble_end"); }
    }

    void WingEvent(WingData w0, WingData w1, string name, double t)
    {
        if (w0.state == w1.state) return;
        if (w1.state == "DEPLOYING") AddEvent(t, "ev_wing_start", name);
        else if (w1.state == "DEPLOYED") AddEvent(t, "ev_wing_done", name);
        else events.Add(new MissionEvent { t = t, key = "ev_wing_state", arg = name, arg2 = w1.state });
    }

    // =================================================================================
    //  Applying a pose to the scene (same conventions as CsvPlayback)
    // =================================================================================

    void ApplyPose(Pose3 p)
    {
        // Satellite-centred scene (ICD §6 tip): satellite at origin, Earth at -pos.
        satellite.position = Vector3.zero;
        satellite.rotation = p.q;
        earth.position = -p.posKm / kmPerUnit;
        // ECI +gmst about the pole becomes -gmst about Unity Y (handedness flip).
        earth.rotation = Quaternion.Euler(0f, -p.gmstDeg + earthTextureOffsetDeg, 0f);
        sun.position = p.sunDir * sunDistanceUnits;

        if (sunLight != null)
        {
            sunLight.transform.rotation = Quaternion.LookRotation(-p.sunDir);   // light travels away from the Sun
            sunLight.intensity = Mathf.Lerp(0.05f, 1f, p.sunFraction);          // dim in eclipse
        }

        if (wingPlusY != null)
            wingPlusY.localRotation = wingPYDeployedRot *
                Quaternion.AngleAxis((1f - p.wingPY) * wingPlusYStowedAngle, wingHingeAxisLocal);
        if (wingMinusY != null)
            wingMinusY.localRotation = wingMYDeployedRot *
                Quaternion.AngleAxis((1f - p.wingMY) * wingMinusYStowedAngle, wingHingeAxisLocal);
        if (antennaDeployedModel != null && antennaDeployedModel.activeSelf != p.antennaDeployed)
            antennaDeployedModel.SetActive(p.antennaDeployed);
        if (antennaStowedModel != null && antennaStowedModel.activeSelf == p.antennaDeployed)
            antennaStowedModel.SetActive(!p.antennaDeployed);
    }

    // ECI (right-handed, Z north) -> Unity (left-handed, Y up), ICD §6:
    //   vectors (x, y, z) -> (x, z, y), quaternions (x, y, z, w) -> (-x, -z, -y, w)
    static Vector3 ToUnity(double x, double y, double z) { return new Vector3((float)x, (float)z, (float)y); }
    static Quaternion ToUnityQ(float x, float y, float z, float w) { return new Quaternion(-x, -z, -y, w); }

    // Everything we draw, already in Unity axes, so two of them can be blended.
    struct Pose3
    {
        public Vector3 posKm, sunDir;
        public Quaternion q;
        public float gmstDeg, sunFraction, wingPY, wingMY;
        public bool antennaDeployed;

        public static Pose3 FromFrame(VRState f)
        {
            double[] p = f.orbit.pos_eci_km;
            float[] q = f.attitude.q_body_to_eci;
            float[] s = f.sun.dir_eci;
            return new Pose3
            {
                posKm = ToUnity(p[0], p[1], p[2]),
                q = ToUnityQ(q[0], q[1], q[2], q[3]).normalized,
                sunDir = ToUnity(s[0], s[1], s[2]).normalized,
                gmstDeg = f.earth != null ? f.earth.gmst_deg : 0f,
                sunFraction = f.sun.in_eclipse ? 0f : Mathf.Clamp01(f.sun.sun_fraction),
                wingPY = f.deploy != null && f.deploy.wing_py != null ? f.deploy.wing_py.fraction : 1f,
                wingMY = f.deploy != null && f.deploy.wing_my != null ? f.deploy.wing_my.fraction : 1f,
                antennaDeployed = f.deploy != null && f.deploy.antenna != null && f.deploy.antenna.deployed
            };
        }

        public static Pose3 Lerp(Pose3 a, Pose3 b, float u)
        {
            return new Pose3
            {
                posKm = Vector3.Lerp(a.posKm, b.posKm, u),
                q = Quaternion.Slerp(a.q, b.q, u),
                sunDir = Vector3.Slerp(a.sunDir, b.sunDir, u),
                gmstDeg = Mathf.LerpAngle(a.gmstDeg, b.gmstDeg, u),
                sunFraction = Mathf.Lerp(a.sunFraction, b.sunFraction, u),
                wingPY = Mathf.Lerp(a.wingPY, b.wingPY, u),
                wingMY = Mathf.Lerp(a.wingMY, b.wingMY, u),
                antennaDeployed = u < 0.5f ? a.antennaDeployed : b.antennaDeployed
            };
        }
    }

    // =================================================================================
    //  Text readouts for the three info panels (SatelliteInfoPanel)
    // =================================================================================

    string ConnText()
    {
        string d = connDetail;
        switch (connCode)
        {
            case CONN_CONNECTING: return Loc.F("conn_connecting", d);
            case CONN_CONNECTED: return Loc.F("conn_connected", d);
            case CONN_FAILED: return Loc.F("conn_failed", d);
            case CONN_CLOSED: return Loc.T("conn_closed");
            case CONN_STOPPED: return Loc.T("conn_stopped");
            case CONN_FILE: return Loc.F("conn_file", d);
            default: return Loc.T("conn_idle");
        }
    }

    // ---- small formatting helpers -------------------------------------------------
    // colours follow ColourSettings (standard or colour-blind safe); warnings are always words too
    static string SubHead { get { return Palette.Tag(Palette.SubHead); } }
    const string Dim = "<color=#8A96A8>";
    static string Hot { get { return Palette.Tag(Palette.Hot); } }
    static string Warn { get { return Palette.Tag(Palette.Warn); } }
    const string End = "</color>";

    static string Vec(double[] v, string fmt)
    {
        if (v == null || v.Length < 3) return "-";
        string sep = Loc.IsFrench ? " ; " : ", ";
        return "(" + Loc.N(v[0], fmt) + sep + Loc.N(v[1], fmt) + sep + Loc.N(v[2], fmt) + ")";
    }

    static string Vec(float[] v, string fmt)
    {
        if (v == null || v.Length < 3) return "-";
        var d = new double[v.Length];
        for (int i = 0; i < v.Length; i++) d[i] = v[i];
        if (v.Length == 4)
        {
            string sep = Loc.IsFrench ? " ; " : ", ";
            return "[" + Loc.N(d[0], fmt) + sep + Loc.N(d[1], fmt) + sep + Loc.N(d[2], fmt) + sep + Loc.N(d[3], fmt) + "]";
        }
        return Vec(d, fmt);
    }

    static double Mag(double[] v) { return v == null || v.Length < 3 ? 0 : Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]); }

    // ---- panel 1: coordinates and quaternion ---------------------------------------
    /// <summary>Position, velocity, lat/lon/alt, quaternion, body rate, Sun/Earth directions.</summary>
    public string GetPositionReadout()
    {
        VRState f = LatestFrame;
        if (f == null) return Loc.T("waiting");
        if (!AdvancedInfo) return GetStandardPositionReadout(f);
        var sb = new StringBuilder();
        double[] r = f.orbit.pos_eci_km, v = f.orbit.vel_eci_km_s;

        sb.Append(SubHead).Append(Loc.T("h_orbit")).Append(End).Append('\n');
        sb.Append(Loc.F("p_r", Vec(r, "F1"))).Append('\n');
        // (|r| / altitude row removed: it hardly changes in a circular orbit; altitude is on the map panel)
        sb.Append(Loc.F("p_v", Vec(v, "F3"), Loc.N(Mag(v), "F3"))).Append('\n');
        sb.Append(Loc.F("p_latlon", Loc.N(f.orbit.lat_deg, "F2"), Loc.N(f.orbit.lon_deg, "F2"))).Append('\n');

        sb.Append(SubHead).Append(Loc.T("h_attitude")).Append(End).Append('\n');
        sb.Append(Loc.T("p_q")).Append('\n');
        sb.Append("  ").Append(Vec(f.attitude.q_body_to_eci, "F4")).Append('\n');
        sb.Append(Loc.F("p_rate", Vec(f.attitude.rate_body_deg_s, "F2"), Loc.N(bodyRate, "F2")));
        if (tumbling) sb.Append("  ").Append(Warn).Append(Loc.T("tumbling")).Append(End);
        sb.Append('\n');
        sb.Append(Loc.F("p_aocs", Loc.State(f.attitude.aocs_mode), f.attitude.pointing)).Append('\n');

        sb.Append(SubHead).Append(Loc.T("h_directions")).Append(End).Append('\n');
        sb.Append(Loc.F("p_sun", Vec(f.sun.dir_body, "F2"))).Append('\n');
        if (f.earth != null)
        {
            sb.Append(Loc.F("p_earth", Vec(f.earth.dir_body, "F2"))).Append('\n');
            sb.Append(Loc.F("p_gmst", Loc.N(f.earth.gmst_deg, "F1"))).Append('\n');
        }
        float align = 0f;
        if (earth != null && satellite != null)
            align = Vector3.Dot(satellite.up, (earth.position - satellite.position).normalized);   // body +Z = Unity local +Y
        sb.Append(Loc.F("align", Loc.N(align, "F3")));
        return sb.ToString();
    }

    /// <summary>Advanced panel text (see InfoSettings). The guided tour always uses the standard text,
    /// whatever the setting, because its steps point at particular rows.</summary>
    public static bool AdvancedInfo { get { return InfoSettings.Advanced && TutorialController.Instance == null; } }

    // Standard: no ECI vectors, no quaternion; a key to the arrows drawn around the satellite instead.
    string GetStandardPositionReadout(VRState f)
    {
        var sb = new StringBuilder();
        sb.Append(SubHead).Append(Loc.T("h_position")).Append(End).Append('\n');
        sb.Append(Loc.F("p_latlon", Loc.N(f.orbit.lat_deg, "F2"), Loc.N(f.orbit.lon_deg, "F2"))).Append('\n');
        sb.Append(Loc.F("s_speed", Loc.N(Mag(f.orbit.vel_eci_km_s), "F2"))).Append('\n');

        sb.Append(SubHead).Append(Loc.T("h_attitude")).Append(End).Append('\n');
        sb.Append(Loc.F("s_rate", Loc.N(bodyRate, "F2")));
        if (tumbling) sb.Append("  ").Append(Warn).Append(Loc.T("tumbling")).Append(End);
        sb.Append('\n');
        sb.Append(Loc.F("p_aocs", Loc.State(f.attitude.aocs_mode), f.attitude.pointing)).Append('\n');
        float align = 0f;
        if (earth != null && satellite != null)
            align = Vector3.Dot(satellite.up, (earth.position - satellite.position).normalized);   // body +Z = Unity local +Y
        sb.Append(Loc.F("align", Loc.N(align, "F3"))).Append('\n');

        sb.Append(SubHead).Append(Loc.T("h_arrows")).Append(End).Append('\n');
        // the key uses the same colours as the arrows (standard or colour-blind safe)
        sb.Append(Palette.Tag(Palette.Sun)).Append(Loc.T("lg_sun")).Append(End).Append("   ")
          .Append(Palette.Tag(Palette.Earth)).Append(Loc.T("lg_earth")).Append(End).Append("   ")
          .Append(Palette.Tag(Palette.Velocity)).Append(Loc.T("lg_velocity")).Append(End).Append("   ")
          .Append(Palette.Tag(Palette.Station)).Append(Loc.T("lg_station")).Append(End).Append('\n');
        sb.Append(Loc.T("lg_short")).Append(' ')
          .Append(Palette.Tag(Palette.Imager)).Append(Loc.T("lg_imager")).Append(End).Append("   ")
          .Append(Palette.Tag(Palette.AxisX)).Append("+X").Append(End).Append("   ")
          .Append(Palette.Tag(Palette.AxisY)).Append("+Y").Append(End);
        return sb.ToString();
    }

    // ---- panel 2: events (breakpoints) and the satellite's status ----------------
    /// <summary>Mission status, deployment of panels/antenna, and the breakpoint / event list.</summary>
    public string GetEventsReadout()
    {
        var sb = new StringBuilder();
        VRState f = LatestFrame;
        if (f != null)
        {
            sb.Append(SubHead).Append(Loc.T("h_status")).Append(End).Append('\n');
            sb.Append(Loc.F("e_phase", Loc.State(f.mission.phase), Loc.State(f.mission.sc_mode))).Append('\n');
            if (f.sun.in_eclipse) sb.Append(Warn).Append(Loc.T("eclipse")).Append(End);
            else sb.Append(Loc.F("e_sun_lit", Loc.N(f.sun.sun_fraction * 100f, "0")));
            sb.Append("   ");
            // Green highlighted CONNECTED tag while a ground station is talking to the satellite.
            sb.Append(f.mission.in_contact
                ? Palette.Tag(Palette.Good) + Loc.F("contact", f.mission.ground_station) + "</color> " +
                  "<mark=#" + ColorUtility.ToHtmlStringRGB(Palette.Good * 0.45f) + "90><b> " + Loc.T("station_connected") + " </b></mark>"
                : "<color=#8899AA>" + Loc.T("e_no_contact") + "</color>");
            sb.Append('\n');

            sb.Append(SubHead).Append(Loc.T("h_deploy")).Append(End).Append('\n');
            sb.Append(Loc.F("e_wing", "+Y", Loc.State(f.deploy.wing_py.state), Loc.N(f.deploy.wing_py.fraction * 100f, "0"))).Append('\n');
            sb.Append(Loc.F("e_wing", "-Y", Loc.State(f.deploy.wing_my.state), Loc.N(f.deploy.wing_my.fraction * 100f, "0"))).Append('\n');
            string ant = Loc.State(f.deploy.antenna.state);
            if (f.deploy.antenna.state == "JAMMED") ant = Warn + ant + End;
            sb.Append(Loc.F("e_antenna", ant, Loc.State(f.deploy.antenna.sensor))).Append('\n');
        }

        bool file = IsFilePlayback;
        sb.Append(SubHead).Append(Loc.T(file ? "h_breakpoints" : "h_eventlog")).Append(End).Append('\n');
        if (events.Count == 0) { sb.Append(Dim).Append(Loc.T("e_none")).Append(End); return sb.ToString(); }

        double now = SimTime;
        int next = events.Count;                               // first event still to come
        for (int i = 0; i < events.Count; i++) if (events[i].t > now + 0.01) { next = i; break; }

        int first, last;
        if (file) { first = Math.Max(0, next - 3); last = Math.Min(events.Count - 1, first + 7); }
        else { last = events.Count - 1; first = Math.Max(0, last - 7); }

        for (int i = first; i <= last; i++)
        {
            MissionEvent ev = events[i];
            string line = Loc.Met(ev.t) + "  " + ev.Label;
            if (file && i == next)
                sb.Append(Hot).Append("> ").Append(line).Append("  ").Append(Loc.F("e_in", Loc.N(ev.t - now, "0"))).Append(End);
            else if (!file && i == last)
                sb.Append(Hot).Append("> ").Append(line).Append(End);
            else if (ev.t <= now + 0.01)
                sb.Append(Dim).Append("  ").Append(line).Append(End);
            else
                sb.Append("  ").Append(line);
            if (i < last) sb.Append('\n');
        }
        return sb.ToString();
    }

    // ---- panel 3: timing and playback ------------------------------------------
    /// <summary>Source, play state, speed, mission time, progress, next breakpoint, link counters.</summary>
    public string GetTimingReadout()
    {
        var sb = new StringBuilder();
        VRState f = LatestFrame;
        bool file = IsFilePlayback;

        sb.Append(Loc.F("link", ConnText()));
        string src = serverSource;
        bool adv = AdvancedInfo;
        if (adv && !file && !string.IsNullOrEmpty(src)) sb.Append("  [").Append(src).Append(']');
        sb.Append('\n');

        if (file)
        {
            sb.Append(SubHead).Append(Loc.T("h_playback")).Append(End).Append('\n');
            sb.Append(paused ? Hot + Loc.T("pb_paused") + End : Loc.T("pb_playing"));
            sb.Append("   ").Append(Loc.F("t_speed", Loc.N(playbackSpeed, "0.##")));
            if (FastForwarding) sb.Append("  ").Append(Warn).Append(Loc.F("pb_ff", Loc.N(tumbleSpeedMultiplier, "0.##"))).Append(End);
            sb.Append('\n');

            sb.Append(Loc.F("t_met", Loc.Met(fileSimTime), Loc.Met(EndTime))).Append('\n');
            double span = Math.Max(1e-6, EndTime - StartTime);
            float p = Mathf.Clamp01((float)((fileSimTime - StartTime) / span));
            int filled = Mathf.RoundToInt(p * 24f);
            sb.Append('[').Append(new string('#', filled)).Append(new string('.', 24 - filled)).Append("]  ")
              .Append(Loc.N(p * 100f, "0")).Append(Loc.IsFrench ? " %" : "%").Append('\n');

            MissionEvent next = UpcomingEvent();
            sb.Append(next != null ? Loc.F("pb_next", next.Label, Loc.N(next.t - fileSimTime, "0")) : Loc.T("pb_none"));
            sb.Append('\n');
        }
        else
        {
            sb.Append(SubHead).Append(Loc.T("h_live")).Append(End).Append('\n');
            sb.Append(Loc.T("pb_live")).Append('\n');
            if (f != null) sb.Append(Loc.F("t_met_live", Loc.Met(f.met_s))).Append('\n');
            if (f != null) sb.Append(Loc.F("t_server_speed", Loc.N(f.speed, "0.##"))).Append('\n');
        }

        if (f != null)
        {
            sb.Append(Loc.F("t_utc", f.sim_time)).Append('\n');
            if (adv && !file) sb.Append(Loc.F("t_seq", f.seq, f.tick)).Append('\n');
        }
        if (adv && !file) sb.Append(Loc.F("frames", framesReceived, badLines)).Append('\n');
        if (tumbling) sb.Append(Warn).Append(Loc.T("tumbling")).Append(End).Append('\n');

        string toast = Toast;
        if (!string.IsNullOrEmpty(toast)) sb.Append(Hot).Append(">> ").Append(toast).Append(End);
        return sb.ToString();
    }

    /// <summary>All three readouts in one text (kept for scripts that used the single readout).</summary>
    public string GetReadout()
    {
        return GetTimingReadout() + "\n" + GetPositionReadout() + "\n" + GetEventsReadout();
    }
}

// =====================================================================================
//  smo-vr/1 message classes (ICD §4, §5, §7). Field names must match the JSON keys.
//  JsonUtility ignores keys that aren't listed here, which is exactly ICD §8.1.
// =====================================================================================

[Serializable]
public class MessageHeader
{
    public string type;
    public string schema;
    public string source;
    public float max_rate_hz;
}

[Serializable]
public class VRState
{
    public string type;
    public string schema;
    public int seq;
    public string sim_time;
    public double met_s;
    public int tick;
    public float speed;
    public OrbitData orbit;
    public AttitudeData attitude;
    public SunData sun;
    public EarthData earth;
    public DeployData deploy;
    public MissionData mission;
    public PowerData power;         // channel 2 only (ICD issue 2, §5a); see PowerFeed
    [NonSerialized] public bool hasPower;   // true only if the line really had a "power" block

    /// <summary>Sets <see cref="hasPower"/> from the raw line (JsonUtility fills in missing objects).</summary>
    public void MarkPower(string raw)
    {
        hasPower = power != null && raw != null && raw.IndexOf("\"power\"", StringComparison.Ordinal) >= 0;
    }

    public bool IsValid()
    {
        return orbit != null && orbit.pos_eci_km != null && orbit.pos_eci_km.Length == 3 &&
               attitude != null && attitude.q_body_to_eci != null && attitude.q_body_to_eci.Length == 4 &&
               sun != null && sun.dir_eci != null && sun.dir_eci.Length == 3 &&
               deploy != null && deploy.wing_py != null && deploy.wing_my != null && deploy.antenna != null &&
               mission != null;
    }
}

[Serializable]
public class OrbitData
{
    public double[] pos_eci_km;     // km, ECI
    public double[] vel_eci_km_s;   // km/s, ECI
    public float lat_deg, lon_deg, alt_km;
}

[Serializable]
public class AttitudeData
{
    public float[] q_body_to_eci;   // [x, y, z, w] scalar LAST, body -> ECI
    public float[] rate_body_deg_s;
    public string aocs_mode;        // OFF SAFE_BOOT DETUMBLE COARSE_SUN NOMINAL FINE_POINT SLEW DESAT ECLIPSE INERTIAL
    public string pointing;         // NADIR INERTIAL TARGET_TRACK SUN
}

[Serializable]
public class SunData
{
    public float[] dir_eci;
    public float[] dir_body;
    public bool in_eclipse;
    public float sun_fraction;
}

[Serializable]
public class EarthData
{
    public float[] dir_body;
    public float gmst_deg;
    public float radius_km;
}

[Serializable]
public class WingData
{
    public string state;            // STOWED DEPLOYING DEPLOYED
    public float fraction;          // 0..1
}

[Serializable]
public class AntennaData
{
    public string state;            // STOWED DEPLOYED JAMMED
    public bool deployed;
    public string sensor;
}

[Serializable]
public class DeployData
{
    public WingData wing_py;
    public WingData wing_my;
    // deploy.sada_angle_deg is sent but marked DO NOT USE for the VR project (the flaps are fixed),
    // so it is deliberately not parsed.
    public AntennaData antenna;
}

[Serializable]
public class MissionData
{
    public string sc_mode;          // SAFE NOMINAL SCIENCE EMERGENCY
    public string phase;
    public bool in_contact;
    public string ground_station;
}

[Serializable]
public class StatusMessage
{
    public string type;
    public string team;
    public int status_word;
    public string state;
    public int seq_ack;
    public float fps;
    public string text;
}
