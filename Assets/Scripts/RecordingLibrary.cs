using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// =====================================================================================
//  RecordingLibrary — every recording the app can play, kept in one list.
//
//  Where they live:  <persistent data>/Recordings/   (Windows:
//                    %USERPROFILE%\AppData\LocalLow\<company>\<product>\Recordings)
//    * every LIVE session is saved there automatically (VRLinkClient writes the frames it
//      receives to a .ndjson file and adds it to the list when the session ends)
//    * any other recording (.ndjson or .json, one JSON frame per line, e.g. from vr_stub.py or
//      the simulator) can simply be copied into that folder; it shows up the next time the
//      list is opened (the RECORDINGS "+" button on the intro screen, which also has OPEN FOLDER)
//    * the sample recording built into the project is always first in the list
//
//  The list itself is library.json in the same folder. For each recording it keeps the date and
//  time, how long it runs, how many frames it has, and its important events (mission phases,
//  deployments, tumbling...). Once a recording has been played, the events are the full list the
//  simulator found (VRLinkClient); before that, a quick scan of the mission phases.
//
//  The one picked (LaunchSettings.RecordingPath) is what RECORDED FILE plays.
// =====================================================================================

public static class RecordingLibrary
{
    public const string BuiltInPath = "builtin";
    const int MaxEventsKept = 40;

    [Serializable]
    public class EventInfo
    {
        public double t;
        public string key, arg, arg2, label;     // label: custom breakpoints only

        public string Text
        {
            get
            {
                if (!string.IsNullOrEmpty(label)) return label;
                return new VRLinkClient.MissionEvent { t = t, key = key, arg = arg, arg2 = arg2 }.Label;
            }
        }
    }

    [Serializable]
    public class Entry
    {
        public string path;          // file name inside the Recordings folder, or BuiltInPath
        public string title;
        public string origin;        // "live", "file" or "builtin"
        public string createdLocal;  // yyyy-MM-dd HH:mm
        public long createdTicks;    // for sorting, newest first
        public double durationS;
        public int frames;
        public long fileSize, fileTicks;   // to notice a file that changed
        public bool fullEvents;      // true once played (events from the simulator's own detection)
        public List<EventInfo> events = new List<EventInfo>();
    }

    [Serializable]
    class Index { public List<Entry> entries = new List<Entry>(); }

    static Index index;

    public static string Folder
    {
        get
        {
            string f = Path.Combine(Application.persistentDataPath, "Recordings");
            try { Directory.CreateDirectory(f); } catch { }
            return f;
        }
    }

    static string IndexPath { get { return Path.Combine(Folder, "library.json"); } }

    /// <summary>Full path of a library entry's file, or null for the built-in recording.</summary>
    public static string FullPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path == BuiltInPath) return null;
        return Path.Combine(Folder, path);
    }

    static void Load()
    {
        if (index != null) return;
        index = new Index();
        try
        {
            if (File.Exists(IndexPath)) index = JsonUtility.FromJson<Index>(File.ReadAllText(IndexPath)) ?? new Index();
        }
        catch (Exception e) { Debug.LogWarning("RecordingLibrary: couldn't read the list, starting a new one. " + e.Message); }
        if (index.entries == null) index.entries = new List<Entry>();
    }

    static void Save()
    {
        try { File.WriteAllText(IndexPath, JsonUtility.ToJson(index, true)); }
        catch (Exception e) { Debug.LogWarning("RecordingLibrary: couldn't save the list. " + e.Message); }
    }

    static Entry Find(string path)
    {
        Load();
        foreach (Entry e in index.entries) if (e.path == path) return e;
        return null;
    }

    /// <summary>Every recording, built-in first, then newest first. Picks up files copied into the
    /// folder since last time and drops entries whose file is gone.</summary>
    public static List<Entry> All()
    {
        Load();
        bool changed = false;

        if (Find(BuiltInPath) == null)
        {
            index.entries.Add(new Entry { path = BuiltInPath, origin = "builtin", title = "", createdTicks = long.MaxValue });
            changed = true;
        }

        var onDisk = new HashSet<string>();
        try
        {
            foreach (string f in Directory.GetFiles(Folder))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".ndjson" && ext != ".json") continue;
                string name = Path.GetFileName(f);
                if (name == "library.json") continue;
                onDisk.Add(name);
                var info = new FileInfo(f);
                Entry e = Find(name);
                if (e != null && e.fileSize == info.Length && e.fileTicks == info.LastWriteTimeUtc.Ticks) continue;
                if (e == null)
                {
                    e = new Entry { path = name, origin = "file", title = Path.GetFileNameWithoutExtension(name) };
                    DateTime made = info.LastWriteTime;
                    e.createdLocal = made.ToString("yyyy-MM-dd HH:mm");
                    e.createdTicks = made.Ticks;
                    index.entries.Add(e);
                }
                e.fileSize = info.Length;
                e.fileTicks = info.LastWriteTimeUtc.Ticks;
                e.fullEvents = false;
                QuickScan(f, e);
                changed = true;
            }
        }
        catch (Exception ex) { Debug.LogWarning("RecordingLibrary: couldn't list " + Folder + ". " + ex.Message); }

        int removed = index.entries.RemoveAll(e => e.path != BuiltInPath && !onDisk.Contains(e.path));
        if (removed > 0) changed = true;
        if (changed) Save();

        var list = new List<Entry>(index.entries);
        list.Sort((a, b) => b.createdTicks.CompareTo(a.createdTicks));
        return list;
    }

    /// <summary>Length, frame count and mission phase changes, read straight from the file.</summary>
    static void QuickScan(string file, Entry e)
    {
        e.events = new List<EventInfo>();
        e.frames = 0;
        double first = double.NaN, last = double.NaN;
        string phase = null;
        try
        {
            foreach (string raw in File.ReadLines(file))
            {
                if (raw.IndexOf("\"state\"", StringComparison.Ordinal) < 0) continue;
                VRState f;
                try { f = JsonUtility.FromJson<VRState>(raw); } catch { continue; }
                if (f == null || !f.IsValid()) continue;
                e.frames++;
                if (double.IsNaN(first)) { first = f.met_s; e.events.Add(new EventInfo { t = f.met_s, key = "ev_start" }); }
                last = f.met_s;
                string p = f.mission != null ? f.mission.phase : null;
                if (phase != null && p != phase && e.events.Count < MaxEventsKept)
                    e.events.Add(new EventInfo { t = f.met_s, key = "ev_phase", arg = p });
                phase = p;
            }
        }
        catch (Exception ex) { Debug.LogWarning("RecordingLibrary: couldn't read " + file + ". " + ex.Message); }
        e.durationS = double.IsNaN(first) ? 0 : Math.Max(0, last - first);
    }

    /// <summary>A new file for a live session, named by date and time.</summary>
    public static string NewLiveFile()
    {
        return "live_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".ndjson";
    }

    /// <summary>A live session has ended: add it to the list with its events.</summary>
    public static void AddLive(string fileName, DateTime started, int frames, double durationS,
                               IList<VRLinkClient.MissionEvent> events, string server)
    {
        Load();
        Entry e = Find(fileName);
        if (e == null) { e = new Entry { path = fileName }; index.entries.Add(e); }
        e.origin = "live";
        e.title = string.IsNullOrEmpty(server) ? "Live session" : "Live: " + server;
        e.createdLocal = started.ToString("yyyy-MM-dd HH:mm");
        e.createdTicks = started.Ticks;
        e.frames = frames;
        e.durationS = durationS;
        try
        {
            var info = new FileInfo(FullPath(fileName));
            e.fileSize = info.Length;
            e.fileTicks = info.LastWriteTimeUtc.Ticks;
        }
        catch { }
        SetEvents(e, events);
        Save();
    }

    /// <summary>The simulator has played a recording and found its events: remember them.</summary>
    public static void UpdatePlayed(string path, int frames, double durationS, IList<VRLinkClient.MissionEvent> events)
    {
        Load();
        if (string.IsNullOrEmpty(path)) path = BuiltInPath;
        Entry e = Find(path);
        if (e == null)
        {
            e = new Entry { path = path, origin = path == BuiltInPath ? "builtin" : "file", title = "" };
            e.createdTicks = path == BuiltInPath ? long.MaxValue : DateTime.Now.Ticks;
            index.entries.Add(e);
        }
        e.frames = frames;
        e.durationS = durationS;
        e.fullEvents = true;
        SetEvents(e, events);
        Save();
    }

    static void SetEvents(Entry e, IList<VRLinkClient.MissionEvent> events)
    {
        e.events = new List<EventInfo>();
        if (events == null) return;
        foreach (VRLinkClient.MissionEvent ev in events)
        {
            if (e.events.Count >= MaxEventsKept) break;
            var info = new EventInfo { t = ev.t, key = ev.key, arg = ev.arg, arg2 = ev.arg2 };
            if (ev.custom != null) info.label = ev.custom.labelEnglish;
            e.events.Add(info);
        }
    }

    // ---- text for the list -----------------------------------------------------------

    public static string Title(Entry e)
    {
        if (e.path == BuiltInPath) return Loc.T("rec_builtin");
        if (e.origin == "live") return Loc.T("rec_live") + (e.title != null && e.title.StartsWith("Live: ") ? "  " + e.title.Substring(6) : "");
        return string.IsNullOrEmpty(e.title) ? e.path : e.title;
    }

    public static string When(Entry e)
    {
        return e.path == BuiltInPath || string.IsNullOrEmpty(e.createdLocal) ? Loc.T("rec_builtin_when") : e.createdLocal;
    }

    public static string Length(Entry e)
    {
        if (e.frames < 2) return Loc.T("rec_not_scanned");
        TimeSpan s = TimeSpan.FromSeconds(e.durationS);
        string len = s.TotalHours >= 1 ? string.Format("{0}h {1:00}m", (int)s.TotalHours, s.Minutes)
                                         : string.Format("{0}m {1:00}s", (int)s.TotalMinutes, s.Seconds);
        return Loc.F("rec_length", len, e.frames);
    }

    /// <summary>The important events, one short line: start and phase changes are skipped when
    /// there is something better to say.</summary>
    public static string EventsLine(Entry e, int max)
    {
        if (e.events == null || e.events.Count == 0) return Loc.T("rec_no_events");
        var parts = new List<string>();
        var seen = new HashSet<string>();
        foreach (EventInfo ev in e.events)
        {
            if (ev.key == "ev_start") continue;
            string text = ev.Text;
            if (string.IsNullOrEmpty(text) || !seen.Add(text)) continue;
            parts.Add(Loc.Met(ev.t) + " " + text);
            if (parts.Count >= max) break;
        }
        if (parts.Count == 0) return Loc.T("rec_no_events");
        int more = e.events.Count - 1 - parts.Count;
        return string.Join("   ·   ", parts) + (more > 0 ? "   " + Loc.F("rec_more", more) : "");
    }
}
