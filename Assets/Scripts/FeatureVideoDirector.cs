using System;
using System.Collections;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// =====================================================================================
//  FeatureVideoDirector — plays a scripted ~2 minute tour of the simulator's main features
//  and hands every frame to a recorder (Tools > EOSAT-1 > Record Feature Video, see
//  Assets/Editor/FeatureVideoRecorder.cs, which writes Recordings/EOSAT1_Feature_Video.mp4).
//
//  It runs at a fixed 30 frames per second of game time (Time.captureFramerate), so the video
//  plays smoothly however slowly the Editor renders. The headset camera renders into a 1920x1080
//  texture; captions (layer 31) are rendered separately and laid over each frame, so post effects
//  such as the tumble blur don't blur the text.
//
//  To change the tour, edit Timeline() below: each shot is a Shot(...) call with its caption,
//  length in seconds and a function that places the camera (u goes 0 -> 1 over the shot).
//  Don't touch the keyboard or mouse while it records.
// =====================================================================================

[DefaultExecutionOrder(-10000)]
public class FeatureVideoDirector : MonoBehaviour
{
    public const int Fps = 30, Width = 1920, Height = 1080;
    const int CaptionLayer = 31;
    const string SimScene = "SampleScene";

    /// <summary>Gets each finished frame (RGBA32, Width x Height, bottom row first).</summary>
    public static Action<Texture2D> FrameSink;
    /// <summary>Called once at the end with the number of frames written.</summary>
    public static Action<int> Finished;
    public static bool Running { get; private set; }

    RenderTexture rt, capBlack, capWhite, composite;
    Material compositeMat;
    Texture2D frame;
    Camera target, overlayCam;
    float targetFovBefore;
    bool capture, grabPending;
    int framesWritten;

    CanvasGroup captionGroup, cardGroup;
    Image fader;
    TextMeshProUGUI capTitle, capBody, cardTitle, cardBody;
    float captionAlpha, captionGoal;
    int captionFramesLeft = -1;           // > 0: hide the caption after this many frames

    VRLinkClient link;
    VRViewRig rig;
    SatelliteInfoPanel panels;
    SunEarthIndicators indicators;

    bool startedFrench;
    LaunchSettings.DataSource startedSource;

    // =================================================================================

    void Start()
    {
        DontDestroyOnLoad(gameObject);
        Running = true;
        Time.captureFramerate = Fps;
        Application.runInBackground = true;

        rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Feature Video" };
        rt.antiAliasing = 1;
        rt.Create();
        frame = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);

        BuildOverlay();

        startedFrench = Loc.IsFrench;
        if (startedFrench) Loc.Toggle();
        startedSource = LaunchSettings.Source;

        StartCoroutine(Timeline());
    }

    void Update()
    {
        // Last frame's render is in rt now: hand it over.
        if (grabPending && rt != null)
        {
            RenderTexture src = rt;
            if (OverlayVisible() && compositeMat != null)
            {
                RenderCaptions(capBlack, Color.black);
                RenderCaptions(capWhite, Color.white);
                compositeMat.SetTexture("_Black", capBlack);
                compositeMat.SetTexture("_White", capWhite);
                Graphics.Blit(rt, composite, compositeMat);
                src = composite;
            }
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = src;
            frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            RenderTexture.active = prev;
            if (FrameSink != null) FrameSink(frame);
            framesWritten++;
        }
        grabPending = false;

        if (captionFramesLeft > 0 && --captionFramesLeft == 0) captionGoal = 0f;
        captionAlpha = Mathf.MoveTowards(captionAlpha, captionGoal, 4f / Fps);
        if (captionGroup != null) captionGroup.alpha = captionAlpha;
    }

    void LateUpdate()
    {
        // Rendering happens after this; mark this frame for grabbing next Update.
        EnsureTarget();
        grabPending = capture && target != null && target.isActiveAndEnabled;
    }

    void OnDestroy()
    {
        Running = false;
        Time.captureFramerate = 0;
        if (target != null) target.targetTexture = null;
        foreach (RenderTexture r in new[] { rt, capBlack, capWhite, composite }) if (r != null) r.Release();
    }

    bool OverlayVisible()
    {
        return (captionGroup != null && captionGroup.alpha > 0.002f) || (cardGroup != null && cardGroup.alpha > 0.002f)
            || (fader != null && fader.color.a > 0.002f);
    }

    void RenderCaptions(RenderTexture into, Color background)
    {
        overlayCam.backgroundColor = new Color(background.r, background.g, background.b, 0f);
        overlayCam.targetTexture = into;
        overlayCam.Render();
        overlayCam.targetTexture = null;
    }

    // =================================================================================
    //  The tour
    // =================================================================================

    IEnumerator Timeline()
    {
        Debug.Log("FeatureVideo: recording started");

        // ---- A: title card, then the start screen ----
        yield return Frames(6, null);
        capture = true;
        Card("EOSAT-1 VR Mission Viewer", "GNG1103  ·  Feature overview");
        SetCard(1f);
        yield return Frames(2.0f, null, fadeIn: false, fadeOut: false);
        yield return Frames(0.5f, u => SetCard(1f - u), fadeIn: false, fadeOut: false);
        SetCard(0f);
        Caption("Start screen", "Choose live simulator data or a recorded mission, start the guided tutorial, or switch to French.");
        yield return Frames(3.5f, null, fadeIn: false, fadeOut: true);

        // ---- into the simulator ----
        yield return LoadSim(false);

        // ---- B: orbit overview ----
        yield return Shot(1480, 10, true, true,
            "Orbit view", "Fly 360° around EOSAT-1. Four panels show position, events, timing and the ground track.",
            12f, u => Orbit(Mathf.Lerp(70f, 25f, Ease(u)), 12f, Mathf.Lerp(11.5f, 10.5f, u), 0.3f));

        // ---- C: tumbling and comfort mode ----
        yield return Shot(60, 1, false, true,
            "Comfort mode", "While the satellite tumbles the view blurs, a warning flashes and playback speeds through it.",
            8f, u => Orbit(Mathf.Lerp(40f, 60f, u), 18f, 6f, -1.3f));

        // ---- D: antenna ----
        yield return Shot(592, 2, false, true,
            "Antenna deployment", "The EOSAT-1 model follows the telemetry: the UHF antenna swings out at T+10:00.",
            7f, u => Orbit(Mathf.Lerp(30f, 55f, u), 35f, 3.4f, 0f));

        // ---- E: solar wings ----
        yield return Shot(1295, 4, false, true,
            "Solar wings", "The solar wings unfold as the simulator reports them going from STOWED to DEPLOYED.",
            10f, u => Orbit(Mathf.Lerp(30f, 60f, u), 12f, Mathf.Lerp(4.2f, 4.8f, u), 0.4f));

        // ---- F: lines to the Sun, Earth and the ground station ----
        yield return Shot(1345, 10, false, true,
            "Sun, Earth and ground-station vectors",
            "Dashed lines point to the Sun and the Earth. A green line and CONNECTED tag mark the active ground station.",
            10f, u => Orbit(Mathf.Lerp(125f, 150f, u), 14f, 9.5f, -1.2f));

        // ---- G: ground track map ----
        Vector3 mapFrom = Vector3.zero;
        yield return Shot(1500, 30, true, true,
            "Ground track map", "Past path, predicted next orbit, day / night shading and the ground stations, updated live.",
            12f, u =>
            {
                if (u <= 0f) { Orbit(40f, 12f, 15f, 0.3f); mapFrom = rig.transform.position; panels.FaceAndFreeze(mapFrom); }
                FramePanel(3, mapFrom, Ease(Mathf.Clamp01(u * 2.2f)), 0.82f);
            });
        panels.Unfreeze();

        // ---- H: eclipse ----
        yield return Shot(1950, 10, true, true,
            "Eclipse", "Inside Earth's shadow the predicted track turns blue and the Sun label shows the eclipse.",
            9f, u => Orbit(Mathf.Lerp(20f, 35f, u), 14f, 12.5f, -0.6f));

        // ---- I: onboard ----
        float sideYaw = panels != null ? panels.onboardSideYaw : 55f;
        yield return Shot(1365, 10, true, true,
            "Onboard view", "Look out from the imager at the Earth below. The panels move to the edges of your view.",
            10f, u =>
            {
                if (u <= 0f)
                {
                    rig.enabled = true;
                    rig.SetView(VRViewRig.View.Onboard);
                    target.fieldOfView = 90f;
                    if (panels != null) panels.onboardSideYaw = 38f;     // the headset sees wider than the video
                }
            });
        rig.SetView(VRViewRig.View.Orbit);
        rig.enabled = false;
        target.fieldOfView = 60f;
        if (panels != null) panels.onboardSideYaw = sideYaw;

        // ---- J: time control ----
        Vector3 timeFrom = Vector3.zero;
        int jf = 0;
        yield return Shot(1480, 10, true, true,
            "Time control", "Pause, change speed, skip, and jump straight to the next mission event.",
            9f, u =>
            {
                if (u <= 0f) { Orbit(55f, 12f, 15f, 0.3f); timeFrom = rig.transform.position; panels.FaceAndFreeze(timeFrom); jf = 0; }
                FramePanel(2, timeFrom, Ease(Mathf.Clamp01(u * 3f)), 0.7f);
                if (u > 0f) jf++;
                if (jf == Fps * 2) link.Faster();
                if (jf == Fps * 4) link.NextEvent();
                if (jf == Fps * 6 + 15) link.NextEvent();
            });
        panels.Unfreeze();

        // ---- K: pause menu ----
        int kf = 0;
        yield return Shot(2700, 10, true, true,
            "Pause menu", "Resume, settings (tutorial, English / French) and a keybind list for VR and keyboard.",
            10f, u =>
            {
                if (u <= 0f) { Orbit(45f, 12f, 15f, 0.3f); kf = 0; return; }
                kf++;
                PauseMenu pm = PauseMenu.Instance;
                if (pm == null) return;
                if (kf == 10) pm.Open();
                if (kf == Fps * 3) pm.OnButton("keybinds");
                if (kf == Fps * 5) pm.OnButton("back");
                if (kf == Fps * 5 + 20) pm.OnButton("settings");
                if (kf == Fps * 7) pm.OnButton("language");
                if (kf == Fps * 8 + 10) pm.Close();
            });
        if (Loc.IsFrench) Loc.Toggle();

        // ---- L: tutorial ----
        yield return LoadSim(true);
        yield return Tutorial();

        // ---- M: end card ----
        capture = true;
        Caption(null, null);
        Card("EOSAT-1 VR Mission Viewer", "Unity 6  ·  Meta Quest  ·  live or recorded telemetry\nEnglish / French");
        yield return Frames(0.5f, u => SetCard(u), fadeIn: false, fadeOut: false);
        yield return Frames(4.5f, null, fadeIn: false, fadeOut: false);

        Finish();
    }

    // ---------------------------------------------------------------------------------

    /// <summary>One shot: jump to a mission time, settle off camera, then record for `seconds`.</summary>
    IEnumerator Shot(double simTime, float speed, bool showPanels, bool showLines,
                     string title, string body, float seconds, Action<float> place)
    {
        capture = false;
        Caption(null, null);
        captionAlpha = 0f;
        Refs();
        if (link == null || rig == null) yield break;

        rig.enabled = false;
        rig.SetView(VRViewRig.View.Orbit);
        if (panels != null) { panels.show = showPanels; panels.Unfreeze(); }
        if (indicators != null) indicators.show = showLines;

        link.SeekTo(simTime, false);
        link.playbackSpeed = speed;
        link.SetPaused(true);
        place(0f);
        // Settle off camera (models swing to their pose, panels refresh, map redraws).
        for (int i = 0; i < 45; i++) { place(0f); yield return null; }
        link.SetPaused(false);

        capture = true;
        Caption(title, body);
        yield return Frames(seconds, place);
    }

    IEnumerator Frames(float seconds, Action<float> step, bool fadeIn = true, bool fadeOut = true)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Fps));
        const int fade = 8;
        for (int i = 0; i < n; i++)
        {
            float u = n > 1 ? i / (float)(n - 1) : 1f;
            if (step != null) step(u);
            float a = 0f;
            if (fadeIn && i < fade) a = 1f - i / (float)fade;
            if (fadeOut && i >= n - fade) a = Mathf.Max(a, (i - (n - fade) + 1) / (float)fade);
            SetFader(a);
            yield return null;
        }
        SetFader(0f);
    }

    IEnumerator LoadSim(bool tutorial)
    {
        capture = false;
        Caption(null, null);
        captionAlpha = 0f;
        LaunchSettings.Source = LaunchSettings.DataSource.RecordedFile;
        LaunchSettings.TutorialMode = tutorial;
        LaunchSettings.MarkChosen();
        SceneManager.LoadScene(SimScene);
        yield return null;
        yield return null;
        float guard = 0f;
        while (guard < 600f)
        {
            Refs();
            if (rig != null && link != null && link.IsFilePlayback) break;
            guard++;
            yield return null;
        }
        for (int i = 0; i < 15; i++) yield return null;
        Refs();
        EnsureTarget();
    }

    IEnumerator Tutorial()
    {
        capture = false;
        TutorialController tc = null;
        FieldInfo ready = typeof(TutorialController).GetField("ready", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo show = typeof(TutorialController).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int i = 0; i < 900; i++)
        {
            tc = TutorialController.Instance;
            if (tc != null && ready != null && (bool)ready.GetValue(tc)) break;
            yield return null;
        }
        if (tc == null || show == null) { Debug.LogWarning("FeatureVideo: tutorial didn't start; skipping it."); yield break; }

        int[] steps = { 0, 3, 7, 8 };
        for (int k = 0; k < steps.Length; k++)
        {
            show.Invoke(tc, new object[] { steps[k] });
            for (int i = 0; i < 8; i++) yield return null;     // let the screenshot camera settle
            capture = true;
            if (k == 0) Caption("Guided tutorial", "16 short steps, each with a picture of the part being explained.", 2.2f);
            yield return Frames(2.5f, null, fadeIn: k == 0, fadeOut: k == steps.Length - 1);
            capture = false;
        }
        capture = true;
    }

    void Finish()
    {
        capture = false;
        LaunchSettings.TutorialMode = false;
        LaunchSettings.Source = startedSource;
        if (Loc.IsFrench != startedFrench) Loc.Toggle();
        Time.captureFramerate = 0;
        Running = false;
        Debug.Log("FeatureVideo: done, " + framesWritten + " frames (" + (framesWritten / (float)Fps).ToString("0.0") + " s)");
        if (Finished != null) Finished(framesWritten);
    }

    // =================================================================================
    //  Camera placement (the rig is switched off for these, so it stays where we put it)
    // =================================================================================

    void Refs()
    {
        if (rig == null) rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (panels == null) panels = FindAnyObjectByType<SatelliteInfoPanel>();
        if (indicators == null) indicators = FindAnyObjectByType<SunEarthIndicators>();
    }

    Vector3 Sat { get { return link.satellite.position; } }
    Vector3 Zenith
    {
        get
        {
            Vector3 d = Sat - link.earth.position;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.up;
        }
    }

    // Azimuth 0 = the camera is on the Sun's side of the satellite; elevation above the local horizon.
    void Orbit(float azimuthDeg, float elevationDeg, float distance, float lookUp)
    {
        Vector3 up = Zenith;
        Vector3 sun = link.sun != null ? link.sun.position - Sat : Vector3.forward;
        Vector3 f0 = Vector3.ProjectOnPlane(sun, up);
        if (f0.sqrMagnitude < 1e-6f) f0 = Vector3.ProjectOnPlane(Vector3.forward, up);
        f0.Normalize();
        Vector3 dir = Quaternion.AngleAxis(azimuthDeg, up) * f0;
        float el = elevationDeg * Mathf.Deg2Rad;
        dir = (dir * Mathf.Cos(el) + up * Mathf.Sin(el)).normalized;
        Vector3 look = Sat + up * lookUp;
        Place(Sat + dir * distance, look, up);
    }

    // Move from `from` toward a spot right in front of panel i (t = 0..1), filling `fill` of the frame height.
    void FramePanel(int i, Vector3 from, float t, float fill)
    {
        RectTransform r = panels != null ? panels.GetPanelRect(i) : null;
        if (r == null) return;
        Vector3[] c = new Vector3[4];
        r.GetWorldCorners(c);
        Vector3 centre = (c[0] + c[2]) * 0.5f;
        float h = Vector3.Distance(c[0], c[1]), w = Vector3.Distance(c[1], c[2]);
        float half = Mathf.Tan(30f * Mathf.Deg2Rad);
        float d = Mathf.Max(h / fill / 2f / half, w / fill / 2f / (half * Width / Height));
        Vector3 normal = Vector3.Cross(c[1] - c[0], c[3] - c[0]).normalized;   // toward the side it's read from
        if (Vector3.Dot(normal, from - centre) < 0f) normal = -normal;
        Vector3 end = centre + normal * d;
        Vector3 up = (c[1] - c[0]).normalized;
        Vector3 pos = Vector3.Lerp(from, end, t);
        Vector3 look = Vector3.Lerp(Sat + Zenith * 0.3f, centre, t);
        Place(pos, look, Vector3.Slerp(Zenith, up, t));
    }

    void Place(Vector3 pos, Vector3 look, Vector3 up)
    {
        if (rig == null) return;
        Vector3 f = look - pos;
        if (f.sqrMagnitude < 1e-8f) return;
        rig.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(f, up));
        if (rig.lookPivot != null) { rig.lookPivot.localPosition = Vector3.zero; rig.lookPivot.localRotation = Quaternion.identity; }
        if (rig.viewCamera != null) { rig.viewCamera.transform.localPosition = Vector3.zero; rig.viewCamera.transform.localRotation = Quaternion.identity; }
    }

    static float Ease(float u) { return u * u * (3f - 2f * u); }

    // =================================================================================
    //  Camera target, captions and cards
    // =================================================================================

    void EnsureTarget()
    {
        Camera c = null;
        if (VRViewRig.Instance != null && VRViewRig.Instance.viewCamera != null) c = VRViewRig.Instance.viewCamera;
        if (c == null) c = Camera.main;
        if (c == null)
            foreach (Camera k in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (k.isActiveAndEnabled && k.targetTexture == null && k != overlayCam) { c = k; break; }
        if (c == null || c == target) return;

        if (target != null) { target.targetTexture = null; target.fieldOfView = targetFovBefore; }
        target = c;
        targetFovBefore = c.fieldOfView;
        c.targetTexture = rt;
        if (VRViewRig.Instance != null && c == VRViewRig.Instance.viewCamera) c.fieldOfView = 60f;
        c.cullingMask &= ~(1 << CaptionLayer);
    }

    void BuildOverlay()
    {
        var camGo = new GameObject("Feature Video Caption Camera");
        camGo.transform.SetParent(transform, false);
        camGo.transform.position = Vector3.zero;         // near the origin: tiny text vertices need float precision
        camGo.transform.rotation = Quaternion.identity;
        overlayCam = camGo.AddComponent<Camera>();
        overlayCam.cullingMask = 1 << CaptionLayer;
        overlayCam.clearFlags = CameraClearFlags.SolidColor;
        overlayCam.nearClipPlane = 0.1f;
        overlayCam.farClipPlane = 10f;
        overlayCam.enabled = false;                       // rendered by hand, twice per frame, when captions show
        var od = overlayCam.GetUniversalAdditionalCameraData();
        od.renderType = CameraRenderType.Base;
        od.renderPostProcessing = false;
        capBlack = NewRt("Captions Black");
        capWhite = NewRt("Captions White");
        composite = NewRt("Feature Video Composite");
        Shader cs = Shader.Find("Hidden/EOSAT/CaptionComposite");
        if (cs != null) compositeMat = new Material(cs);
        else Debug.LogWarning("FeatureVideo: Hidden/EOSAT/CaptionComposite not found; recording without captions.");

        var cgo = new GameObject("Feature Video Captions");
        cgo.layer = CaptionLayer;
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.AddComponent<Canvas>();
        // A fixed 1920x1080 world-space canvas that exactly fills the overlay camera's view at 1 m
        // (the overlay camera has no screen of its own, so a screen-space canvas can't size itself).
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = overlayCam;
        overlayCam.fieldOfView = 60f;
        overlayCam.aspect = Width / (float)Height;
        var crt = (RectTransform)cgo.transform;
        crt.sizeDelta = new Vector2(Width, Height);
        crt.position = overlayCam.transform.position + overlayCam.transform.forward * 1f;
        crt.rotation = overlayCam.transform.rotation;
        crt.localScale = Vector3.one * (2f * Mathf.Tan(30f * Mathf.Deg2Rad) / Height);

        // lower-left caption
        RectTransform cap = Rect("Caption", cgo.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                                 new Vector2(70f, 64f), new Vector2(1180f, 168f));
        Image bg = cap.gameObject.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.05f, 0.10f, 0.82f);
        captionGroup = cap.gameObject.AddComponent<CanvasGroup>();
        RectTransform strip = Rect("Strip", cap, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(8f, 0f));
        strip.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.75f, 1f);
        capTitle = Label("Title", cap, new Vector2(34f, -18f), new Vector2(-50f, 54f), 40f, FontStyles.Bold, new Color(0.45f, 0.82f, 1f));
        capBody = Label("Body", cap, new Vector2(34f, -74f), new Vector2(-50f, 84f), 28f, FontStyles.Normal, Color.white);
        captionGroup.alpha = 0f;

        // full-screen black fader (between shots)
        RectTransform fr = Rect("Fader", cgo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        fader = fr.gameObject.AddComponent<Image>();
        fader.color = new Color(0f, 0f, 0f, 0f);
        fader.raycastTarget = false;

        // title / end card
        RectTransform card = Rect("Card", cgo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        card.gameObject.AddComponent<Image>().color = new Color(0.01f, 0.02f, 0.05f, 1f);
        cardGroup = card.gameObject.AddComponent<CanvasGroup>();
        RectTransform line = Rect("Line", card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(900f, 4f));
        line.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.75f, 1f);
        cardTitle = Label("Card Title", card, Vector2.zero, Vector2.zero, 84f, FontStyles.Bold, Color.white);
        Center(cardTitle.rectTransform, new Vector2(0f, 70f), new Vector2(1700f, 120f));
        cardBody = Label("Card Body", card, Vector2.zero, Vector2.zero, 36f, FontStyles.Normal, new Color(0.65f, 0.8f, 0.95f));
        Center(cardBody.rectTransform, new Vector2(0f, -80f), new Vector2(1600f, 140f));
        cardTitle.alignment = TextAlignmentOptions.Center;
        cardBody.alignment = TextAlignmentOptions.Top;
        cardGroup.alpha = 0f;

        foreach (Transform t in cgo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CaptionLayer;
    }

    static RenderTexture NewRt(string name)
    {
        var r = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = name };
        r.Create();
        return r;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = pivot;
        r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    static void Center(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos; r.sizeDelta = size;
    }

    static TextMeshProUGUI Label(string name, Transform parent, Vector2 pos, Vector2 size, float fontSize, FontStyles style, Color color)
    {
        RectTransform r = Rect(name, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), pos, size);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.TopLeft;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.raycastTarget = false;
        return t;
    }

    // Shows a caption; it fades out after `seconds` so it doesn't hide the picture for the whole shot.
    void Caption(string title, string body, float seconds = 5f)
    {
        captionFramesLeft = -1;
        if (string.IsNullOrEmpty(title)) { captionGoal = 0f; return; }
        capTitle.text = title;
        capBody.text = body;
        captionGoal = 1f;
        if (seconds > 0f) captionFramesLeft = Mathf.RoundToInt(seconds * Fps);
    }

    void Card(string title, string body) { cardTitle.text = title; cardBody.text = body; }
    void SetCard(float a) { if (cardGroup != null) cardGroup.alpha = a; }
    void SetFader(float a) { if (fader != null) fader.color = new Color(0f, 0f, 0f, a); }
}
