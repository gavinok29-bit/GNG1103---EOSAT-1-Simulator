using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// =====================================================================================
//  FeatureVideoTrailer — the 3 minute showcase trailer (Tools > EOSAT-1 > Record Trailer (3 min)).
//
//  Filmed like someone wearing the headset: the head is never quite still, they glance around,
//  and a Quest controller with a laser pointer reaches into view to press buttons, grab panels
//  and pick cameras from the camera wheel. Big subtitles along the bottom explain each moment in
//  plain words for people who have never used the simulator, and a small tag at the top left names
//  the feature being shown. The subtitles are also saved as Recordings/EOSAT1_Trailer.srt.
//
//      title card  ->  start screen + accessibility settings  ->  guided tutorial
//      ->  the satellite  ->  moving panels  ->  camera views  ->  power  ->  comfort + voice
//      ->  mission control  ->  end card
//
//  Every setting it changes (colours, language, power data, panel info) is put back afterwards.
//  To change a subtitle, edit the Sub("...") lines below.
// =====================================================================================

public partial class FeatureVideoDirector
{
    /// <summary>Record TrailerTimeline (the 3 minute showcase trailer) instead of the tour.</summary>
    public static bool Trailer;
    /// <summary>Test runs: only these sections (comma separated: start, tutorial, meet, panels, cams, power, comfort, mc); empty = all.</summary>
    public static string Only = "";
    static bool Want(string section)
    {
        if (string.IsNullOrEmpty(Only)) return true;
        foreach (string p in Only.Split(',')) if (p.Trim() == section) return true;
        return false;
    }

    // ---- subtitles and feature tag ----
    CanvasGroup subGroup, tagGroup;
    TextMeshProUGUI subText, tagText;
    RectTransform subBox, tagBox;
    float subAlpha, subGoal, tagAlpha, tagGoal;
    int subFramesLeft = -1;
    readonly List<string> srt = new List<string>();
    int subStart = -1;
    string subCurrent;

    // ---- the hand (a Quest controller with a laser) ----
    GameObject hand;
    Transform handModel;
    LineRenderer handLaser;
    Camera handCam;
    Vector3 handAimSmooth;
    bool handAimInit;

    // ---- settings to put back ----
    ColourSettings.Mode savedColour;
    bool savedPower, savedInfo, savedGraph, savedSettingsTaken;

    string framesDir;

    // Frames() sets these: the previous and current u, so At() fires exactly once as a moment passes.
    float cuePrev = -1f, cueCur = -1f;
    bool At(float seconds, float total) { float a = seconds / total; return cuePrev < a && a <= cueCur; }

    static readonly Color Accent = new Color(0.35f, 0.78f, 1f);

    // =================================================================================
    //  The trailer
    // =================================================================================

    IEnumerator TrailerTimeline()
    {
        Debug.Log("FeatureVideo: trailer started");
        TakeSettings();
        ColourSettings.Current = ColourSettings.Mode.Standard;
        PowerSettings.Enabled = false;
        InfoSettings.Advanced = false;
        PowerFeed.ShowGraph = false;
        framesDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "TrailerFrames"));
        try { if (Directory.Exists(framesDir)) Directory.Delete(framesDir, true); Directory.CreateDirectory(framesDir); } catch { framesDir = null; }

        yield return Frames(6, null);

        // ---- title card (5 s) ----
        capture = true;
        Card("EOSAT-1 VR Mission Viewer", "Step inside a real satellite mission");
        SetCard(1f);
        yield return Frames(4.2f, null, fadeIn: false, fadeOut: false);
        yield return Frames(0.8f, u => SetCard(1f - u), fadeIn: false, fadeOut: false);
        SetCard(0f);

        // ---- start screen, accessibility settings (~33 s) ----
        if (Want("start")) yield return StartScreen();
        else if (Want("tutorial")) MakeVideoCam(Camera.main);

        // ---- the guided tutorial (~21 s) ----
        if (Want("tutorial")) yield return TutorialShots();
        PowerSettings.Enabled = true;

        // ---- into the simulator ----
        if (Want("meet") || Want("panels") || Want("cams") || Want("power") || Want("comfort"))
        {
            yield return LoadSim(false);
            if (Want("meet")) yield return MeetSatellite();          // ~11 s
            if (Want("panels")) yield return MovePanels();           // ~18 s
            if (Want("cams")) yield return CameraViews();            // ~24 s
            if (Want("power")) yield return PowerShots();            // ~19 s
            if (Want("comfort")) yield return ComfortAndVoice();     // ~17 s
        }

        // ---- mission control (~28 s) ----
        if (Want("mc")) yield return MissionControlShots();

        // ---- end card (6 s) ----
        capture = true;
        HandHide();
        Sub(null, 0f);
        Tag(null);
        Caption(null, null);
        Card("EOSAT-1 VR Mission Viewer",
             "Accessible  ·  Guided  ·  Hands-on\n\nGNG 1103  ·  University of Ottawa\nGavin Okumura  ·  Justin Sung  ·  Anna Seibel  ·  Olivia Kalombo");
        yield return Frames(0.8f, u => SetCard(u), fadeIn: false, fadeOut: false);
        yield return Frames(5.5f, null, fadeIn: false, fadeOut: false);

        PutSettingsBack();
        WriteSrt();
        Finish();
    }

    // ---------------------------------------------------------------------------------
    //  Start screen: looking round the platform, then SETTINGS (colour-blind modes, French)
    // ---------------------------------------------------------------------------------

    IEnumerator StartScreen()
    {
        MainMenu menu = MainMenu.Instance;
        Camera player = Camera.main;
        if (menu == null || player == null) { Debug.LogWarning("FeatureVideo: no start screen to film."); yield break; }
        foreach (PlatformLocomotion w in FindObjectsByType<PlatformLocomotion>(FindObjectsSortMode.None)) w.enabled = false;
        foreach (MenuPointer p in FindObjectsByType<MenuPointer>(FindObjectsSortMode.None)) p.enabled = false;

        Camera cam = MakeVideoCam(player);
        Transform panel = menu.menuPanel != null ? menu.menuPanel.transform : menu.transform;
        Vector3 eye = menu.transform.position - menu.transform.forward * 4.1f + Vector3.up * 1.6f;   // stood back a little: the whole console in view
        Vector3 console = panel.position + Vector3.up * 1.35f;
        HandAttach(cam);

        // looking round (8 s): from the menu, a look out to the left, then across to the right (the stars,
        // the menu, the Earth), then back to the menu
        Vector3 ahead = Vector3.ProjectOnPlane(console - eye, Vector3.up).normalized;
        float aheadDrop = (console - eye).y;                       // the menu is a little below eye height
        capture = true;
        Tag("WELCOME");
        Sub("You put on the headset and find yourself on a platform floating above Earth.", 6.8f);
        const float Turn = 8f;
        yield return Frames(Turn, u =>
        {
            float t = u * Turn;
            //                 centre (the menu)   left      right    back to the menu
            float yaw = Keys(new[] { 0f, 0.6f, 2.8f, 6.0f, 7.8f }, new[] { 0f, 0f, -75f, 70f, 0f }, t);
            float away = Mathf.Clamp01(Mathf.Abs(yaw) / 60f);       // off the menu: look out level, a little up
            Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * ahead;
            Vector3 pos = eye + Vector3.up * Mathf.Sin(t * 0.8f) * 0.01f;
            Vector3 look = pos + dir * 4.1f + Vector3.up * (aheadDrop * (1f - away) + away * 0.5f);
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            Sway(cam.transform, t, 0.7f);
            HandRest(u > 0.85f);
        }, fadeIn: true, fadeOut: false);

        // press SETTINGS (3 s)
        MenuButton settingsBtn = FindMenuButton(menu.transform, "settings");
        Sub("Everything is done by pointing your controller and pulling the trigger, just like a laser pointer.", 6f);
        yield return PressMenuButton(cam, eye, console, settingsBtn, 3f, 0f);

        MainMenuSettings page = FindAnyObjectByType<MainMenuSettings>(FindObjectsInactive.Include);
        if (page == null) { Debug.LogWarning("FeatureVideo: no settings page."); yield break; }
        float lookT = 10f;

        // colour-blind modes (4 x 2.6 s)
        Tag("ACCESSIBILITY");
        Sub("Settings let every user make the simulator work for them.", 3f);
        yield return Hold(cam, eye, console, null, 2.2f, lookT); lookT += 2.2f;
        MenuButton colour = FindMenuButton(page.transform, "colour");
        Sub("Colour-blind modes recolour the whole world, so nothing important is lost.", 10.5f);
        for (int i = 0; i < 4; i++) { yield return PressMenuButton(cam, eye, console, colour, 2.6f, lookT); lookT += 2.6f; }

        // French (2 x 3 s)
        MenuButton lang = FindMenuButton(page.transform, "language");
        Sub("The whole simulator also works in French. One click switches every word.", 6f);
        yield return PressMenuButton(cam, eye, console, lang, 3.2f, lookT); lookT += 3.2f;
        yield return PressMenuButton(cam, eye, console, lang, 2.6f, lookT); lookT += 2.6f;

        // power data on (for later) and back (2 x 2.2 s)
        MenuButton power = FindMenuButton(page.transform, "power");
        Sub("Extra detail, like the satellite's power data, can be switched on for curious users.", 4.6f);
        yield return PressMenuButton(cam, eye, console, power, 2.4f, lookT); lookT += 2.4f;
        if (!PowerSettings.Enabled) PowerSettings.Enabled = true;
        MenuButton back = FindMenuButton(page.transform, "back");
        yield return PressMenuButton(cam, eye, console, back, 2.2f, lookT, fadeOut: false); lookT += 2.2f;
        Sub(null, 0f);
        Tag(null);
        yield return Hold(cam, eye, console, null, 0.4f, lookT, fadeOut: true);
    }

    // ---------------------------------------------------------------------------------
    //  The guided tutorial on the platform (its big screen runs the real simulator)
    // ---------------------------------------------------------------------------------

    IEnumerator TutorialShots()
    {
        MainMenu menu = MainMenu.Instance;
        Camera cam = videoCam;
        if (menu == null || cam == null) yield break;
        capture = false;
        HandHide();

        MenuButton tutBtn = menu.tutorialButton != null ? menu.tutorialButton : FindMenuButton(menu.transform, "tutorial");
        if (tutBtn != null) { tutBtn.handler = null; tutBtn.Click(); }
        else menu.OnButton("tutorial");

        TutorialController tc = null;
        FieldInfo ready = typeof(TutorialController).GetField("ready", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo headF = typeof(TutorialController).GetField("headCam", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo screenF = typeof(TutorialController).GetField("screenRoot", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo show = typeof(TutorialController).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int i = 0; i < 900; i++)
        {
            tc = TutorialController.Instance;
            if (tc != null && ready != null && (bool)ready.GetValue(tc)) break;
            yield return null;
        }
        if (tc == null || show == null) { Debug.LogWarning("FeatureVideo: tutorial didn't start; skipping it."); yield break; }
        for (int i = 0; i < 120 && (VRViewRig.Instance == null); i++) yield return null;   // the simulator on the screen
        for (int i = 0; i < 30; i++) yield return null;

        Camera head = headF != null ? headF.GetValue(tc) as Camera : null;
        Transform screen = screenF != null ? screenF.GetValue(tc) as Transform : null;
        if (head != null) { cam.cullingMask = head.cullingMask; }
        Vector3 eye = head != null ? head.transform.position : cam.transform.position;
        Transform ui = screen != null && screen.parent != null ? screen.parent : screen;
        Vector3 at = ui != null ? ui.TransformPoint(new Vector3(0f, 1.55f, 0f)) : eye + cam.transform.forward * 3f;   // between the card (0.78) and the screen (2.25)
        Vector3 lookScreen = at;
        Vector3 back = ui != null ? -ui.forward : -cam.transform.forward;
        eye += back * 0.5f;
        cam.fieldOfView = 66f;
        // no controller in these shots: the tutorial is shown, not played

        int[] steps = { 0, 2, 6, 10 };
        float[] secs = { 4.6f, 5.4f, 5.4f, 5.6f };
        string[] subs =
        {
            "First time? A guided tutorial teaches every control, one small step at a time.",
            "A big screen shows the real simulator, with simple instructions underneath.",
            "Each step waits until you've actually tried it, then moves on by itself.",
            "By the end, new users know how to fly around, use the panels and switch cameras.",
        };
        float t0 = 0f;
        for (int k = 0; k < steps.Length; k++)
        {
            show.Invoke(tc, new object[] { steps[k] });
            for (int i = 0; i < 10; i++) yield return null;
            HideRigControllers(menu.gameObject.scene);        // the platform's own (untracked) controllers lie on the floor
            capture = true;
            if (k == 0) Tag("GUIDED TUTORIAL");
            Sub(subs[k], secs[k] - 0.3f);
            float s = secs[k], start = t0;
            bool last = k == steps.Length - 1;
            yield return Frames(s, u =>
            {
                float t = start + u * s;
                Vector3 drift = new Vector3(Mathf.Sin(t * 0.31f) * 0.35f, Mathf.Sin(t * 0.23f) * 0.12f, 0f);
                Vector3 pos = eye;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookScreen + drift - pos, Vector3.up));
                Sway(cam.transform, t + 20f, 1f);
            }, fadeIn: k == 0, fadeOut: last);
            t0 += s;
        }
        capture = false;
        Tag(null);
        HandHide();
        videoCam = null;
        if (target == cam) { cam.targetTexture = null; target = null; }
        Destroy(cam.gameObject);
    }

    // ---------------------------------------------------------------------------------
    //  In the simulator
    // ---------------------------------------------------------------------------------

    IEnumerator MeetSatellite()
    {
        yield return TrailerShot(1480, 10, true, true, 11f, "THE SATELLITE", u =>
        {
            float t = u * 11f;
            if (At(0f, 11f)) Sub("This is EOSAT-1, a small satellite that takes pictures of Earth. The simulator replays its mission in 3D.", 5.6f);
            if (At(5.8f, 11f)) Sub("You can fly all the way around it and watch it orbit 500 km above Earth.", 5f);
            Orbit(Mathf.Lerp(80f, 20f, Ease(u)), Mathf.Lerp(16f, 10f, u), Mathf.Lerp(12.5f, 10.5f, u), 0.3f);
            HeadSway(t);
            HandRest(false);
        });
    }

    IEnumerator MovePanels()
    {
        Vector3 from = Vector3.zero;
        Vector3 evStart = Vector3.zero, evEnd = Vector3.zero, mapStart = Vector3.zero, mapEnd = Vector3.zero;
        Camera cam = null;
        const float S = 18f;
        yield return TrailerShot(1520, 10, true, true, S, "MOVE THE PANELS", u =>
        {
            float t = u * S;
            if (u <= 0f)
            {
                Orbit(10f, 12f, 13.5f, 0.2f);
                from = rig.transform.position;
                cam = rig.viewCamera;
                panels.FaceAndFreeze(from);
                Panel(1, out evStart); Panel(3, out mapStart);
                Vector3 r = rig.transform.right, up = rig.transform.up, fwd = rig.transform.forward;
                evEnd = from + fwd * 8.8f + r * 2.2f + up * 1.6f;           // nearer, up and to the right
                mapEnd = from + fwd * 9.5f - r * 3.4f + up * 0.2f;           // over to the left
            }
            if (At(0f, S)) Sub("Floating screens show where the satellite is, what it's doing and what happens next.", 5f);
            if (At(5f, S)) Sub("Want one somewhere else? Point at it, hold the trigger, and move it like a real object.", 7f);
            if (At(12.5f, S)) Sub("Arrange your space however feels comfortable. One button puts everything back.", 5.3f);
            HeadSway(t);
            if (cam == null) return;

            // 0-3 s: look at the panels; 3-5: point at EVENTS; 5-8.5: drag it; 8.5-9.5 point at MAP; 9.5-12.5 drag it
            if (t < 3f) HandRest(t > 1f);
            else if (t < 5f) { Vector3 p; Panel(1, out p); HandAim(p, Ease((t - 3f) / 1.2f), true); }
            else if (t < 8.5f)
            {
                Vector3 p = Vector3.Lerp(evStart, evEnd, Ease((t - 5f) / 3.5f));
                panels.VideoMove(1, p, cam);
                HandAim(p, 1f, true);
            }
            else if (t < 9.6f) { Vector3 p; Panel(3, out p); HandAim(p, 1f, true); }
            else if (t < 12.5f)
            {
                Vector3 p = Vector3.Lerp(mapStart, mapEnd, Ease((t - 9.6f) / 2.9f));
                panels.VideoMove(3, p, cam);
                HandAim(p, 1f, true);
            }
            else if (t < 15f) HandRest(false);
            else
            {
                if (At(15f, S)) { panels.Home(); LeanSkin.Click(cam.transform.position); }
                HandRest(false);
            }
        });
        panels.Home();
        panels.Unfreeze();
    }

    IEnumerator CameraViews()
    {
        // The rig moves the camera itself in these views; the head sways on top.
        CameraWheel wheel = null;
        // two of the five: on board, then the Sun-fixed view (the wheel shows the rest)
        VRViewRig.View[] order = { VRViewRig.View.Onboard, VRViewRig.View.SunFixed };
        string[] subs =
        {
            "Ride on board and look out of the satellite's camera at Earth below.",
            "Or follow it from the Sun's side and watch the light move across it.",
        };
        float[] hold = { 4.4f, 4.2f };

        yield return TrailerShot(1440, 10, false, true, 0.1f, "CAMERA VIEWS", null, fadeOut: false);
        rig.enabled = true;
        rig.SetView(VRViewRig.View.Orbit);
        target.fieldOfView = 60f;
        wheel = CameraWheel.Instance;
        CameraWheel.VideoDriven = true;
        float sideYaw = panels != null ? panels.onboardSideYaw : 55f;
        if (panels != null) panels.onboardSideYaw = 38f;
        float clock = 0f;

        Sub("Hold one button and a camera wheel opens. Point at a view to jump straight there.", 5.4f);
        for (int k = 0; k < order.Length; k++)
        {
            int idx = Array.IndexOf(VRViewRig.AllViews, order[k]);
            float ang = idx * (360f / VRViewRig.AllViews.Length) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
            float openFor = k == 0 ? 5.0f : 1.5f;
            if (wheel != null) wheel.VideoOpen();
            yield return Frames(openFor, u =>
            {
                HeadSway(clock + u * openFor, 0.5f);
                if (wheel == null) return;
                Vector3 w = wheel.VideoPoint(dir * Mathf.Clamp01((u - 0.25f) / 0.5f) * 0.65f);
                HandAim(w, 1f, true);
            }, fadeIn: false, fadeOut: false);
            clock += openFor;
            if (wheel != null) wheel.VideoClose(true); else rig.SetView(order[k]);
            if (order[k] == VRViewRig.View.Onboard) target.fieldOfView = 90f; else target.fieldOfView = 60f;
            LeanSkin.Click(target.transform.position);
            for (int i = 0; i < 2; i++) yield return null;
            Sub(subs[k], hold[k]);
            float h = hold[k], c0 = clock;
            yield return Frames(h, u =>
            {
                HeadSway(c0 + u * h, order[k] == VRViewRig.View.Onboard ? 2.2f : 1f);
                if (order[k] == VRViewRig.View.Onboard) Look(Mathf.Sin(u * Mathf.PI * 1.2f) * 22f, -8f + Mathf.Sin(u * 3f) * 4f);
                HandRest(false);
            }, fadeIn: false, fadeOut: k == order.Length - 1);
            clock += h;
            Look(0f, 0f);
        }
        CameraWheel.VideoDriven = false;
        rig.SetView(VRViewRig.View.Orbit);
        rig.enabled = false;
        target.fieldOfView = 60f;
        if (panels != null) panels.onboardSideYaw = sideYaw;
    }

    IEnumerator PowerShots()
    {
        if (!PowerSettings.Enabled) PowerSettings.Enabled = true;
        PowerFeed.ShowGraph = true;

        // the wings glowing in sunlight, seen from above
        const float S1 = 6.5f;
        float fd = rig != null ? rig.fixedDistance : 12f;
        yield return TrailerShot(1480, 6, false, false, S1, "POWER", u =>
        {
            float t = u * S1;
            if (u <= 0f && !rig.enabled) { rig.enabled = true; rig.SetView(VRViewRig.View.SatelliteFixed); }
            rig.fixedDistance = Mathf.Lerp(8f, 6f, u);
            if (At(0f, S1)) Sub("Turn on power data and the solar wings glow wherever sunlight hits them.", 6.2f);
            HeadSway(t, 0.7f);
            HandRest(false);
        });
        rig.fixedDistance = fd;
        rig.SetView(VRViewRig.View.Orbit);
        rig.enabled = false;

        // the power panel and its graph as the satellite goes into Earth's shadow (eclipse at 1985)
        Vector3 from = Vector3.zero;
        const float S2 = 12.5f;
        yield return TrailerShot(1966, 3, true, true, S2, "POWER", u =>
        {
            float t = u * S2;
            if (u <= 0f) { Orbit(-35f, 14f, 15f, 0.3f); from = rig.transform.position; panels.FaceAndFreeze(from); }
            if (At(0f, S2)) Sub("A power panel shows how much energy is coming in from the Sun, and how much is being used.", 5.6f);
            if (At(5.8f, S2)) Sub("When the satellite passes into Earth's shadow, the power drops to zero and it runs on its battery.", 6.5f);
            FramePanel(4, from, Ease(Mathf.Clamp01(t / 2.2f)), 0.8f);
            HeadSway(t, 0.6f);
            HandRest(false);
        });
        panels.Unfreeze();
    }

    IEnumerator ComfortAndVoice()
    {
        // comfort mode while it tumbles
        const float S1 = 7.5f;
        yield return TrailerShot(60, 1, false, true, S1, "COMFORT", u =>
        {
            float t = u * S1;
            if (At(0f, S1)) Sub("When the satellite tumbles, the view softens and a warning appears, to help prevent motion sickness.", 7.2f);
            Orbit(Mathf.Lerp(40f, 60f, u), 18f, 6f, -1.3f);
            HeadSway(t, 0.7f);
            HandRest(false);
        });

        // a voice command
        VoiceControl.VideoMode = true;
        const float S2 = 9f;
        yield return TrailerShot(1400, 10, true, true, S2, "VOICE CONTROL", u =>
        {
            float t = u * S2;
            if (At(0f, S2)) Sub("Hands busy? Just talk. Say \"Computer...\"", 3f);
            if (At(1.2f, S2) && VoiceControl.Instance != null) VoiceControl.Instance.Heard("computer");
            if (At(3.0f, S2)) Sub("\"...onboard camera\"  and the view switches, no buttons needed.", 5.8f);
            if (At(3.4f, S2) && VoiceControl.Instance != null)
            {
                rig.enabled = true;
                VoiceControl.Instance.Heard("onboard camera");
                target.fieldOfView = 90f;
            }
            if (t < 3.4f) Orbit(Mathf.Lerp(30f, 40f, u), 12f, 12f, 0.3f);
            HeadSway(t, t > 3.4f ? 1.8f : 1f);
            HandRest(false);
        });
        VoiceControl.VideoMode = false;
        rig.SetView(VRViewRig.View.Orbit);
        rig.enabled = false;
        target.fieldOfView = 60f;
    }

    // ---------------------------------------------------------------------------------
    //  Mission control
    // ---------------------------------------------------------------------------------

    IEnumerator MissionControlShots()
    {
        capture = false;
        HandHide();
        Sub(null, 0f);
        yield return LoadMissionControl();
        MissionControl mc = MissionControl.Instance;
        if (mc == null || roomCam == null) { Debug.LogWarning("FeatureVideo: the mission control room didn't open."); yield break; }
        PowerFeed.ShowGraph = true;
        HandAttach(roomCam);

        Renderer main = mc.mainScreen, win = mc.windowScreen;
        Bounds mainB = Union(main);
        foreach (Renderer r in mc.tileScreens) if (r != null) mainB.Encapsulate(r.bounds);
        Bounds left = Union(mc.leftTopScreen, mc.leftBottomScreen), right = Union(mc.rightTopScreen, mc.rightBottomScreen);
        Bounds winB = Union(win);
        FieldInfo pf = typeof(MissionControl).GetField("powerScreen", BindingFlags.Instance | BindingFlags.NonPublic);
        Renderer powerR = pf != null ? pf.GetValue(mc) as Renderer : null;
        Bounds powB = powerR != null ? powerR.bounds : right;
        Vector3 mainPos = Front(mainB, main, 0.85f), winFrom = Front(winB, win, 0.5f), winTo = Front(winB, win, 0.72f);
        Vector3 powPos = powerR != null ? Front(powB, powerR, 0.75f) : Vector3.Lerp(roomRef, right.center, 0.5f);
        Vector3 mid = Vector3.Lerp(roomRef, mainPos, 0.45f);
        Vector3 tile1 = mc.tileScreens != null && mc.tileScreens.Length > 1 && mc.tileScreens[1] != null ? mc.tileScreens[1].bounds.center : mainB.center;
        Vector3 tile3 = mc.tileScreens != null && mc.tileScreens.Length > 3 && mc.tileScreens[3] != null ? mc.tileScreens[3].bounds.center : mainB.center;

        // The mirror on the left wall (the astronaut in it is you: PlayerAvatar stands under the head camera).
        MirrorSurface mirror = FindAnyObjectByType<MirrorSurface>();
        Vector3 mirPos = mid, mirLook = left.center;
        if (mirror != null)
        {
            Vector3 facing = -mirror.transform.forward;                     // its reflective side
            facing.y = 0f;
            if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
            facing.Normalize();
            Vector3 c = mirror.transform.position;
            mirPos = c + facing * 1.45f;
            mirPos.y = roomRef.y;                                           // standing, eyes at eye height
            mirLook = new Vector3(c.x, roomRef.y - 0.12f, c.z);
        }
        var waveGo = new GameObject("Video Wave Hand");
        Transform wave = waveGo.transform;
        var restLGo = new GameObject("Video Rest Hand L");
        var restRGo = new GameObject("Video Rest Hand R");
        Transform restL = restLGo.transform, restR = restRGo.transform;

        // at the mirror (24 s) the head turns to the window first (24.9 s), then moves across the room (to 28.1 s)
        //             0    3.5   7    11   13   15.5  18   20.5  24    24.9  28.1  37.5
        float[] rt = { 0f, 3.5f, 7f, 11f, 13f, 15.5f, 18f, 20.5f, 24f, 24.9f, 28.1f, 37.5f };
        Vector3[] rp = { roomRef, Vector3.Lerp(roomRef, mid, 0.6f), mainPos, mainPos, mid, powPos, powPos, mirPos, mirPos, mirPos, winFrom, winTo };
        Vector3[] rl = { mainB.center, left.center, mainB.center, mainB.center, right.center, powB.center, powB.center, mirLook, mirLook, winB.center, winB.center, winB.center };
        const float S = 37.5f, WaveFrom = 21.2f, WaveTo = 23.2f;
        int rf = 0;
        capture = true;
        Tag("MISSION CONTROL");
        Sub("Or step into a full mission control room, just like real satellite operators use.", 6.6f);
        yield return Frames(S, u =>
        {
            float t = u * S;
            Vector3 at = Keys(rt, rp, t);
            RoomPlace(at, at + LookKeys(rt, rp, rl, t));      // the head turns smoothly (no flip mid-room)
            Sway(roomCam.transform, t + 40f, t > 20.5f && t < 26.5f ? 0.5f : 1f);
            rf++;
            if (rf == Mathf.RoundToInt(7.0f * Fps)) Sub("The big screen shows any camera. Point at one in the row below to put it up there.", 6f);
            if (rf == Mathf.RoundToInt(8.4f * Fps)) { mc.OnButton("cam1"); LeanSkin.Click(roomCam.transform.position); }
            if (rf == Mathf.RoundToInt(10.4f * Fps)) { mc.OnButton("cam3"); LeanSkin.Click(roomCam.transform.position); }
            if (rf == Mathf.RoundToInt(13.0f * Fps)) Sub("Screens all around show position, events, the ground track and power, at a glance.", 5.2f);
            if (rf == Mathf.RoundToInt(19.0f * Fps) && mirror != null)
                Sub("A full-length mirror shows you as an astronaut. Wave, and your astronaut waves back!", 5.2f);
            if (rf == Mathf.RoundToInt(27.6f * Fps)) Sub("And a window onto space shows the whole Earth from far out, with the satellite and the path it will take next.", 5.8f);
            if (rf == Mathf.RoundToInt(32.6f * Fps)) Sub("Sped up, you can watch EOSAT-1 travel along its orbit, high above the day and night sides of Earth.", 5.4f);
            if (rf == Mathf.RoundToInt(27.6f * Fps) && link != null) link.playbackSpeed = 120;
            Relax(restL, false, t); Relax(restR, true, t);
            PlayerAvatar.VideoLeftHand = restL;
            PlayerAvatar.VideoRightHand = restR;                 // Wave() takes the right hand while it waves

            if (t >= 7.3f && t < 9.4f) HandAim(tile1, 1f, true);
            else if (t >= 9.4f && t < 11.4f) HandAim(tile3, 1f, true);
            else if (mirror != null && t >= WaveFrom - 0.6f && t < WaveTo + 0.6f) Wave(wave, t, WaveFrom, WaveTo);
            else HandRest(false);
        }, fadeIn: true, fadeOut: true);
        PlayerAvatar.VideoRightHand = null;
        PlayerAvatar.VideoLeftHand = null;
        Destroy(waveGo); Destroy(restLGo); Destroy(restRGo);
        capture = false;
        Tag(null);
        Sub(null, 0f);
        HandHide();
    }

    // Which way the head faces between keyframes: each key's facing (from its position to what it looks at)
    // as a heading and a tilt, turned the short way round and eased like the positions. Blending the look
    // *points* instead swings the view through the camera when it crosses the room, and it flips.
    static Vector3 LookKeys(float[] t, Vector3[] pos, Vector3[] look, float x)
    {
        int i = 1;
        while (i < t.Length - 1 && x > t[i]) i++;
        float u = Mathf.Clamp01((x - t[i - 1]) / Mathf.Max(1e-4f, t[i] - t[i - 1]));
        if (x <= t[0]) { i = 1; u = 0f; }
        u = Ease(u);
        Vector3 a = look[i - 1] - pos[i - 1], b = look[i] - pos[i];
        float yawA = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, yawB = Mathf.Atan2(b.x, b.z) * Mathf.Rad2Deg;
        float pitchA = Mathf.Atan2(a.y, new Vector2(a.x, a.z).magnitude) * Mathf.Rad2Deg;
        float pitchB = Mathf.Atan2(b.y, new Vector2(b.x, b.z).magnitude) * Mathf.Rad2Deg;
        float yaw = Mathf.LerpAngle(yawA, yawB, u) * Mathf.Deg2Rad, pitch = Mathf.Lerp(pitchA, pitchB, u) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
    }

    // A hand hanging relaxed by the hip (elbow a little bent, a slow sway), so the astronaut's arms
    // aren't stiff in the mirror when they aren't doing anything.
    void Relax(Transform hand, bool right, float t)
    {
        if (roomCam == null) return;
        Transform c = roomCam.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(c.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, fwd) * (right ? 1f : -1f);
        float sway = Mathf.Sin(t * 1.3f + (right ? 0f : 1.7f));
        hand.position = c.position - Vector3.up * 0.8f + side * 0.21f + fwd * (0.1f + sway * 0.025f);
        hand.rotation = Quaternion.LookRotation(fwd * 0.75f - Vector3.up * 0.65f, Vector3.up);
    }

    // A wave at the mirror: the right hand comes up beside the face, rocks side to side a few times,
    // then drops. The astronaut in the mirror follows it (PlayerAvatar.VideoRightHand), and the
    // controller itself is seen at the right edge of the view, as you'd see your own hand.
    void Wave(Transform target, float t, float from, float to)
    {
        if (hand == null || handCam == null) return;
        Transform c = handCam.transform;
        float up = Ease(Mathf.Clamp01((t - (from - 0.6f)) / 0.6f)) * (1f - Ease(Mathf.Clamp01((t - to) / 0.6f)));
        float rock = Mathf.Sin((t - from) * 7.5f) * Mathf.Clamp01((t - from) / 0.3f) * Mathf.Clamp01((to - t) / 0.3f);
        Vector3 rest = c.position + c.right * 0.2f - c.up * 0.45f + c.forward * 0.3f;
        Vector3 raised = c.position + c.right * 0.27f + c.up * 0.03f + c.forward * 0.4f + c.right * rock * 0.07f;
        target.position = Vector3.Lerp(rest, raised, up);
        Vector3 aim = Vector3.Lerp(c.forward, c.up * 0.9f + c.forward * 0.35f, up);
        target.rotation = Quaternion.AngleAxis(rock * 22f, c.forward) * Quaternion.LookRotation(aim, -c.forward + c.up * 0.2f);

        if (up > 0.01f) PlayerAvatar.VideoRightHand = target;
        handShown = 1f;
        hand.SetActive(up > 0.01f);
        hand.transform.SetPositionAndRotation(target.position, target.rotation);
        if (handLaser != null) handLaser.enabled = false;
        handAimInit = false;
    }

    // =================================================================================
    //  Helpers
    // =================================================================================

    // Like Shot(), with the trailer's subtitles and feature tag, and the head swaying.
    IEnumerator TrailerShot(double simTime, float speed, bool showPanels, bool showLines, float seconds, string tag,
                            Action<float> place, bool fadeOut = true)
    {
        capture = false;
        Sub(null, 0f);
        subAlpha = 0f;
        Refs();
        if (link == null || rig == null) yield break;
        HandAttach(rig.viewCamera);
        rig.enabled = false;
        rig.SetView(VRViewRig.View.Orbit);
        if (panels != null) { panels.show = showPanels; panels.Unfreeze(); }
        if (indicators != null) indicators.show = showLines;
        link.SeekTo(simTime, false);
        link.playbackSpeed = speed;
        link.SetPaused(true);
        cuePrev = cueCur = 0f;
        if (place != null) place(0f);
        for (int i = 0; i < 45; i++) { if (place != null) place(0f); yield return null; }
        link.SetPaused(false);
        capture = true;
        Tag(tag);
        yield return Frames(seconds, place, fadeIn: true, fadeOut: fadeOut);
    }

    void Panel(int i, out Vector3 centre)
    {
        centre = Sat;
        RectTransform r = panels != null ? panels.GetPanelRect(i) : null;
        if (r == null) return;
        Vector3[] c = new Vector3[4];
        r.GetWorldCorners(c);
        centre = (c[0] + c[2]) * 0.5f;
    }

    // The head, as a headset moves it: a small sway on the head camera inside the rig.
    void HeadSway(float t, float amount = 1f)
    {
        if (rig == null || rig.viewCamera == null) return;
        Transform h = rig.viewCamera.transform;
        float s = t * 0.35f;
        float pitch = (Mathf.PerlinNoise(s, 1.3f) - 0.5f) * 3.0f * amount;
        float yaw = (Mathf.PerlinNoise(2.7f, s) - 0.5f) * 4.0f * amount;
        float roll = (Mathf.PerlinNoise(s * 0.7f, 5.1f) - 0.5f) * 1.4f * amount;
        h.localRotation = lookOffset * Quaternion.Euler(pitch, yaw, roll);
    }

    Quaternion lookOffset = Quaternion.identity;
    void Look(float yaw, float pitch) { lookOffset = Quaternion.Euler(pitch, yaw, 0f); }

    Camera MakeVideoCam(Camera player)
    {
        var vg = new GameObject("Video Menu Camera");
        Camera cam = vg.AddComponent<Camera>();
        cam.CopyFrom(player);
        cam.targetTexture = null;
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.05f;
        var pd = player.GetUniversalAdditionalCameraData();
        var cd = cam.GetUniversalAdditionalCameraData();
        if (pd != null && cd != null) cd.renderPostProcessing = pd.renderPostProcessing;
        player.enabled = false;
        videoCam = cam;
        HideRigControllers(player.gameObject.scene);
        EnsureTarget();
        return cam;
    }

    // The XR rig's controllers (with no headset they sit untracked at the rig's feet): out of the video.
    static void HideRigControllers(UnityEngine.SceneManagement.Scene scene)
    {
        if (!scene.IsValid()) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("XR Controller"))
                    foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
    }

    static MenuButton FindMenuButton(Transform root, string id)
    {
        if (root == null) return null;
        foreach (MenuButton b in root.GetComponentsInChildren<MenuButton>(true))
            if (b.id == id && b.gameObject.activeInHierarchy) return b;
        foreach (MenuButton b in FindObjectsByType<MenuButton>(FindObjectsSortMode.None))
            if (b.id == id && b.gameObject.activeInHierarchy) return b;
        return null;
    }

    static Vector3 ButtonPoint(MenuButton b)
    {
        if (b == null) return Vector3.zero;
        BoxCollider c = b.GetComponent<BoxCollider>();
        return c != null ? c.bounds.center : b.transform.position;
    }

    // Look at the menu, point at a button, light it up and press it (60% through).
    IEnumerator PressMenuButton(Camera cam, Vector3 eye, Vector3 console, MenuButton b, float seconds, float clock, bool fadeOut = false)
    {
        bool pressed = false;
        Vector3 at = b != null ? ButtonPoint(b) : console;
        yield return Frames(seconds, u =>
        {
            float t = clock + u * seconds;
            Vector3 look = Vector3.Lerp(console, at, 0.3f) - Vector3.up * 0.2f;   // the menu sits above the subtitles
            Vector3 pos = eye + (console - eye) * 0.03f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            Sway(cam.transform, t, 0.8f);
            HandAim(at, Ease(Mathf.Clamp01(u * 2.5f)), true);
            if (b == null) return;
            b.SetHover(u > 0.3f && !pressed);
            if (!pressed && u >= 0.55f) { pressed = true; b.SetHover(false); b.Click(); }
        }, fadeIn: false, fadeOut: fadeOut);
        if (b != null) b.SetHover(false);
    }

    IEnumerator Hold(Camera cam, Vector3 eye, Vector3 console, MenuButton b, float seconds, float clock, bool fadeOut = false)
    {
        yield return Frames(seconds, u =>
        {
            float t = clock + u * seconds;
            Vector3 pos = eye + (console - eye) * 0.03f;
            Vector3 look = console - Vector3.up * 0.2f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            Sway(cam.transform, t, 0.8f);
            HandRest(true);
        }, fadeIn: false, fadeOut: fadeOut);
    }

    // ---- the hand ----

    void HandAttach(Camera cam)
    {
        if (cam == null) return;
        if (hand != null && handCam == cam) return;
        HandHide();
        handCam = cam;
        Transform parent = cam.transform.parent != null && cam.transform.parent.GetComponentInParent<VRViewRig>() != null
            ? cam.transform.parent : cam.transform;
        hand = new GameObject("Video Hand");
        hand.transform.SetParent(parent, false);
        if (MetaControllerModel.Available) handModel = MetaControllerModel.Create(true, hand.transform);
        if (handModel == null)
        {
            GameObject fallback = Resources.Load<GameObject>(ControllerVisuals.ModelResource);
            if (fallback != null) handModel = Instantiate(fallback, hand.transform).transform;
        }
        if (handModel != null)
        {
            handModel.localPosition = Vector3.zero;
            handModel.localRotation = Quaternion.Euler(-35f, 0f, 0f);     // grip pose: the laser leaves the top of the ring
            foreach (Collider c in handModel.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        var lg = new GameObject("Video Laser");
        lg.transform.SetParent(hand.transform, false);
        handLaser = lg.AddComponent<LineRenderer>();
        handLaser.useWorldSpace = true;
        handLaser.positionCount = 2;
        Shader ls = Shader.Find("Universal Render Pipeline/Unlit");
        if (ls == null) ls = Shader.Find("Sprites/Default");
        var lm = new Material(ls);
        lm.color = Accent;
        if (lm.HasProperty("_BaseColor")) lm.SetColor("_BaseColor", Accent);
        handLaser.material = lm;
        handLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        handLaser.widthMultiplier = 0.005f;
        handLaser.numCapVertices = 2;
        handLaser.enabled = false;

        int layer = (cam.cullingMask & 1) != 0 ? 0 : FirstLayer(cam.cullingMask & ~(1 << CaptionLayer));
        foreach (Transform t in hand.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        handAimInit = false;
        handShown = 0f;
        hand.SetActive(false);
    }

    static int FirstLayer(int mask)
    {
        for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) return i;
        return 0;
    }

    void HandHide()
    {
        if (hand != null) Destroy(hand);
        hand = null; handModel = null; handLaser = null; handCam = null;
    }

    Vector3 HandHome
    {
        get
        {
            Transform c = handCam.transform;
            return c.position + c.right * 0.2f - c.up * 0.13f + c.forward * 0.42f;
        }
    }

    // The controller is only in view when it's needed: `up` = about to point (it rises into view, low
    // on the right); otherwise it drops out of view, as a player's hand would when not in use.
    void HandRest(bool up)
    {
        if (hand == null || handCam == null) return;
        Transform c = handCam.transform;
        Vector3 aim = c.position + c.forward * 4f - c.up * 0.3f + c.right * 0.5f;
        HandAim(aim, 0f, false, up);
    }

    float handShown;                          // 0 = out of view below, 1 = in view (eased between)
    const float HandMoveSeconds = 0.45f;

    // Point the controller at a world position; reach 0..1 lifts it from rest toward the target.
    void HandAim(Vector3 world, float reach, bool laser) { HandAim(world, reach, laser, true); }

    void HandAim(Vector3 world, float reach, bool laser, bool show)
    {
        if (hand == null || handCam == null) return;
        handShown = Mathf.MoveTowards(handShown, show ? 1f : 0f, 1f / (HandMoveSeconds * Fps));
        if (handShown <= 0f) { hand.SetActive(false); handAimInit = false; return; }
        hand.SetActive(true);
        Transform c = handCam.transform;
        Vector3 home = HandHome - c.up * 0.32f * (1f - Ease(handShown));   // slides up from below the view
        Vector3 pos = home + c.up * 0.05f * reach - c.right * 0.02f * reach;
        if (!show) laser = false;
        Vector3 target = Vector3.Lerp(c.position + c.forward * 4f - c.up * 0.9f + c.right * 0.5f, world, reach);
        if (!handAimInit) { handAimSmooth = target; handAimInit = true; }
        handAimSmooth = Vector3.Lerp(handAimSmooth, target, 0.35f);
        hand.transform.position = pos;
        Vector3 f = handAimSmooth - pos;
        if (f.sqrMagnitude > 1e-8f) hand.transform.rotation = Quaternion.LookRotation(f, c.up);
        if (handLaser != null)
        {
            handLaser.enabled = laser && reach > 0.2f;
            Vector3 o = pos + hand.transform.forward * 0.06f;
            handLaser.SetPosition(0, o);
            handLaser.SetPosition(1, handAimSmooth);
            float scale = Mathf.Max(0.004f, Vector3.Distance(c.position, o) * 0.016f);
            handLaser.widthMultiplier = scale;
            Color a = new Color(Accent.r, Accent.g, Accent.b, 0.9f);
            handLaser.startColor = a;
            handLaser.endColor = new Color(a.r, a.g, a.b, 0.5f);
        }
    }

    // ---- subtitles (bottom middle) and the feature tag (top left) ----

    void BuildTrailerOverlay(Transform canvas)
    {
        subBox = Rect("Subtitle", canvas, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                      new Vector2(0f, 44f), new Vector2(1300f, 130f));
        Image bg = subBox.gameObject.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.72f);
        subGroup = subBox.gameObject.AddComponent<CanvasGroup>();
        subText = Label("Subtitle Text", subBox, Vector2.zero, Vector2.zero, 48f, FontStyles.Normal, Color.white);
        TMP_FontAsset plain = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (plain != null) subText.font = plain;
        RectTransform st = subText.rectTransform;
        st.anchorMin = Vector2.zero; st.anchorMax = Vector2.one; st.pivot = new Vector2(0.5f, 0.5f);
        st.offsetMin = new Vector2(40f, 14f); st.offsetMax = new Vector2(-40f, -14f);
        subText.alignment = TextAlignmentOptions.Center;
        subText.lineSpacing = -4f;
        subGroup.alpha = 0f;

        tagBox = Rect("Feature Tag", canvas, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                      new Vector2(60f, -52f), new Vector2(520f, 64f));
        tagBox.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.10f, 0.78f);
        tagGroup = tagBox.gameObject.AddComponent<CanvasGroup>();
        RectTransform strip = Rect("Strip", tagBox, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(8f, 0f));
        strip.gameObject.AddComponent<Image>().color = Accent;
        tagText = Label("Tag Text", tagBox, Vector2.zero, Vector2.zero, 32f, FontStyles.Bold, new Color(0.55f, 0.86f, 1f));
        RectTransform tt = tagText.rectTransform;
        tt.anchorMin = Vector2.zero; tt.anchorMax = Vector2.one; tt.pivot = new Vector2(0f, 0.5f);
        tt.offsetMin = new Vector2(28f, 0f); tt.offsetMax = new Vector2(-16f, 0f);
        tagText.alignment = TextAlignmentOptions.MidlineLeft;
        tagText.characterSpacing = 6f;
        tagGroup.alpha = 0f;
    }

    void Sub(string text, float seconds)
    {
        if (subText == null) return;
        if (!string.IsNullOrEmpty(text) && text == subCurrent && subGoal > 0f) return;
        if (subCurrent != null) EndSrt();
        subFramesLeft = -1;
        if (string.IsNullOrEmpty(text)) { subGoal = 0f; subCurrent = null; return; }
        subText.text = text;
        subCurrent = text;
        subStart = framesWritten;
        // fit the box to the text: one or two lines
        subText.ForceMeshUpdate();
        float w = Mathf.Min(1340f, subText.GetPreferredValues(text, 1260f, 0f).x + 90f);
        Vector2 pref = subText.GetPreferredValues(text, w - 80f, 0f);
        subBox.sizeDelta = new Vector2(Mathf.Max(420f, w), pref.y + 30f);
        subGoal = 1f;
        if (seconds > 0f) subFramesLeft = Mathf.RoundToInt(seconds * Fps);
    }

    void EndSrt()
    {
        if (subCurrent == null || subStart < 0) return;
        int end = Mathf.Max(subStart + 1, framesWritten);
        srt.Add((srt.Count + 1) + "\n" + SrtTime(subStart) + " --> " + SrtTime(end) + "\n" + subCurrent + "\n");
        subStart = -1;
    }

    static string SrtTime(int frame)
    {
        TimeSpan t = TimeSpan.FromSeconds(frame / (double)Fps);
        return string.Format("{0:00}:{1:00}:{2:00},{3:000}", (int)t.TotalHours, t.Minutes, t.Seconds, t.Milliseconds);
    }

    void WriteSrt()
    {
        EndSrt();
        try
        {
            string p = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "EOSAT1_Trailer.srt"));
            File.WriteAllText(p, string.Join("\n", srt.ToArray()), new UTF8Encoding(false));
        }
        catch (Exception e) { Debug.LogWarning("FeatureVideo: couldn't write subtitles: " + e.Message); }
    }

    void Tag(string text)
    {
        if (tagText == null) return;
        if (string.IsNullOrEmpty(text)) { tagGoal = 0f; return; }
        tagText.text = text;
        tagText.ForceMeshUpdate();
        tagBox.sizeDelta = new Vector2(tagText.GetPreferredValues(text).x + 70f + text.Length * 7f, 64f);
        tagGoal = 1f;
    }

    void UpdateTrailerOverlay()
    {
        if (capture && subFramesLeft > 0 && --subFramesLeft == 0) { subGoal = 0f; EndSrt(); subCurrent = null; }
        subAlpha = Mathf.MoveTowards(subAlpha, subGoal, 5f / Fps);
        tagAlpha = Mathf.MoveTowards(tagAlpha, tagGoal, 4f / Fps);
        if (subGroup != null) subGroup.alpha = subAlpha;
        if (tagGroup != null) tagGroup.alpha = tagAlpha;
    }

    bool TrailerOverlayVisible()
    {
        return (subGroup != null && subGroup.alpha > 0.002f) || (tagGroup != null && tagGroup.alpha > 0.002f);
    }

    // A frame every 3 s goes to Recordings/TrailerFrames, to check the video without playing it.
    void SaveContactFrame(Texture2D f)
    {
        if (!Trailer || framesDir == null || framesWritten % (Fps * 3) != 0) return;
        try { File.WriteAllBytes(Path.Combine(framesDir, "t" + (framesWritten / Fps).ToString("000") + ".jpg"), f.EncodeToJPG(70)); }
        catch { }
    }

    // ---- settings ----

    void TakeSettings()
    {
        savedColour = ColourSettings.Current;
        savedPower = PowerSettings.Enabled;
        savedInfo = InfoSettings.Advanced;
        savedGraph = PowerFeed.ShowGraph;
        savedSettingsTaken = true;
    }

    void PutSettingsBack()
    {
        if (!savedSettingsTaken) return;
        savedSettingsTaken = false;
        ColourSettings.Current = savedColour;
        PowerSettings.Enabled = savedPower;
        InfoSettings.Advanced = savedInfo;
        PowerFeed.ShowGraph = savedGraph;
        VoiceControl.VideoMode = false;
        CameraWheel.VideoDriven = false;
    }
}
