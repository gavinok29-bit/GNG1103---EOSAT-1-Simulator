using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  MissionControl — the mission control room (MissionControl scene).
//
//  The room runs the real simulator behind its monitors: it loads the simulator scene
//  (SampleScene) on top of itself with LaunchSettings.MissionControlMode on, switches the
//  simulator's own camera off, and films it with its own cameras instead:
//
//    centre monitor   the camera you picked, big, with all five cameras underneath
//                     (FREE CAMERA, ONBOARD CAMERA, SATELLITE FIXED, SUN FIXED, PANELS FIXED);
//                     point at one and pull the trigger (or click it) to put it on the big screen
//    left monitor     POSITION & ATTITUDE and TIMING & PLAYBACK panels
//    right monitor    EVENTS & SATELLITE and GROUND TRACK panels
//    back wall        a window onto orbit: the satellite, the Earth and the Sun
//    desk             ENTER SIMULATION (goes into the simulator, same moment of the recording),
//                     MAIN MENU, SETTINGS (the pause menu: settings and keybinds), and
//                     pause / speed / skip buttons for the recording
//
//  The two worlds share one space, so they are kept apart with a layer: everything in the room
//  is on the Mission Control layer (30). The room's camera only draws that layer, the monitor
//  cameras draw everything else, the room's lights only light the room, and the room doesn't
//  collide with the simulator's objects.
//
//  Built by Tools > EOSAT-1 > Build Mission Control Scene (MissionControlBuilder), which fills in
//  the references below.
// =====================================================================================

[DefaultExecutionOrder(105)]   // after VRViewRig (100) has updated its orbit angles, before the panels face the camera (110)
public class MissionControl : MonoBehaviour, IMenuHandler
{
    public const int Layer = 30;
    public static MissionControl Instance { get; private set; }
    /// <summary>The simulator's floating info panels and arrows go on this layer while in the room,
    /// so the window (a view of space) can leave them out.</summary>
    public const int OverlayLayer = 29;
    /// <summary>The Sun / velocity / station / axis arrows and their labels (all views but the window).</summary>
    public const int ArrowsLayer = 28;
    /// <summary>The Earth arrow and its label (hidden in the onboard, satellite fixed and panels fixed views,
    /// as in the simulator).</summary>
    public const int EarthArrowLayer = 27;
    /// <summary>The satellite's own axis arrows (hidden in the onboard view, as in the simulator).</summary>
    public const int BodyAxesLayer = 26;

    [Header("Room (filled in by the builder)")]
    public Camera playerCamera;
    public MenuPointer pointer;
    public Renderer mainScreen;
    public Renderer[] tileScreens = new Renderer[5];
    public TextMeshPro[] tileLabels = new TextMeshPro[5];
    public Renderer leftTopScreen, leftBottomScreen, rightTopScreen, rightBottomScreen;
    public Renderer windowScreen;
    public TextMeshPro title, mainLabel, statusText, hintText, windowLabel, pickHint;
    public TextMeshPro[] buttonLabels;      // matched to MenuButton ids by name: "Label <id>"

    [Header("Monitors")]
    public int mainWidth = 1280, mainHeight = 720;
    public int tileWidth = 400, tileHeight = 225;
    public int panelTextureWidth = 900;
    public int windowWidth = 1600, windowHeight = 700;
    public float windowDistance = 9f;       // window camera: units behind the satellite
    public float windowFov = 75f;
    public float onboardNearClip = 0.9f;    // skip the inside of the satellite's hull

    // ---------------------------------------------------------------------------------

    VRLinkClient link;
    VRViewRig rig;
    SatelliteInfoPanel panels;
    Scene simScene;
    bool ready, leaving;
    int selected;                            // index into VRViewRig.AllViews
    float nextText;

    Camera mainCam, windowCam;
    readonly Camera[] tileCams = new Camera[5];
    readonly Camera[] panelCams = new Camera[4];
    readonly Renderer[] panelScreens = new Renderer[4];
    readonly List<Object> owned = new List<Object>();
    readonly bool[] ignoredBefore = new bool[32];

    // ---------------------------------------------------------------------------------

    void Awake()
    {
        Instance = this;
        LaunchSettings.MissionControlMode = true;
        AddSettingsButton();
        AddSolidColliders();
        // The room never bumps into the simulator's satellite / Earth colliders.
        for (int i = 0; i < 32; i++)
        {
            if (i == Layer) continue;
            ignoredBefore[i] = Physics.GetIgnoreLayerCollision(Layer, i);
            Physics.IgnoreLayerCollision(Layer, i, true);
        }
        if (GetComponent<MissionControlPanels>() == null) gameObject.AddComponent<MissionControlPanels>();
        if (playerCamera != null) playerCamera.cullingMask = 1 << Layer;
        if (pointer != null) pointer.raycastMask = 1 << Layer;

        foreach (MenuButton b in FindObjectsByType<MenuButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (b.gameObject.scene == gameObject.scene) b.handler = this;
    }

    // The outer walls, floor and desk already collide. Rooms built before this also let you walk
    // through the monitors, their stands, the window and the sci-fi kit's columns and wall panels:
    // give those a box too, so the player's body (CharacterController) stops at them.
    void AddSolidColliders()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<CharacterController>(true) != null) continue;   // the player
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<Collider>() != null || r.GetComponentInParent<MenuButton>() != null) continue;
                if (!IsSolid(r.transform)) continue;
                r.gameObject.AddComponent<BoxCollider>();        // fits the mesh
                r.gameObject.layer = Layer;
            }
        }
    }

    static bool IsSolid(Transform t)
    {
        string n = t.name;
        if (n == "Frame" || n == "Stand" || n == "Sill") return true;
        for (Transform p = t; p != null; p = p.parent)
            if (p.name.Contains("Column") || p.name.Contains("Wall_")) return true;
        return false;
    }

    // Rooms built before the SETTINGS button existed: split the MAIN MENU button on the desk into
    // MAIN MENU + SETTINGS. (Tools > EOSAT-1 > Build Mission Control Scene now builds both.)
    void AddSettingsButton()
    {
        MenuButton menu = null;
        foreach (MenuButton b in FindObjectsByType<MenuButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (b.gameObject.scene != gameObject.scene) continue;
            if (b.id == "settings") return;               // already there
            if (b.id == "menu") menu = b;
        }
        if (menu == null) return;

        // Copies are made while the original is switched off, so their Awake / Start run after
        // they've been resized and moved.
        GameObject src = menu.gameObject;
        bool wasActive = src.activeSelf;
        src.SetActive(false);
        BoxCollider col = src.GetComponent<BoxCollider>();
        float w = col != null ? col.size.x : 0.9f;
        float gap = 0.04f, half = (w - gap) * 0.5f;
        Vector3 p = src.transform.localPosition;
        MenuButton newMenu = CopyButton(src, "menu", p + new Vector3(-(half + gap) * 0.5f, 0f, 0f), half / w);
        MenuButton settings = CopyButton(src, "settings", p + new Vector3((half + gap) * 0.5f, 0f, 0f), half / w);
        settings.baseColor = new Color(0.16f, 0.32f, 0.55f);
        settings.hoverColor = new Color(0.30f, 0.62f, 1f);

        var list = new List<TextMeshPro>();
        if (buttonLabels != null)
            foreach (TextMeshPro t in buttonLabels) if (t != null && t != menu.label) list.Add(t);
        list.Add(newMenu.label);
        list.Add(settings.label);
        buttonLabels = list.ToArray();

        Destroy(src);
        newMenu.gameObject.SetActive(wasActive);
        settings.gameObject.SetActive(wasActive);
    }

    static MenuButton CopyButton(GameObject src, string id, Vector3 localPos, float widthScale)
    {
        GameObject go = Instantiate(src, src.transform.parent, false);
        go.name = "Button " + id;
        go.transform.localPosition = localPos;
        MenuButton b = go.GetComponent<MenuButton>();
        b.id = id;
        BoxCollider col = go.GetComponent<BoxCollider>();
        if (col != null) col.size = Vector3.Scale(col.size, new Vector3(widthScale, 1f, 1f));
        if (b.body != null && b.body.transform != go.transform)
            b.body.transform.localScale = Vector3.Scale(b.body.transform.localScale, new Vector3(widthScale, 1f, 1f));
        if (b.label != null)
        {
            b.label.name = "Label " + id;
            var size = b.label.rectTransform.sizeDelta;
            b.label.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.1f, size.x * widthScale), size.y);
        }
        return b;
    }

    void OnEnable() { Loc.Changed += RefreshText; }
    void OnDisable() { Loc.Changed -= RefreshText; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        for (int i = 0; i < 32; i++)
            if (i != Layer) Physics.IgnoreLayerCollision(Layer, i, ignoredBefore[i]);
        RenderPipelineManager.beginCameraRendering -= FaceLabels;
        if (ViewFocus.Override != null && ViewFocus.Override.transform.parent == transform) ViewFocus.Override = null;
        foreach (Object o in owned) if (o != null) Destroy(o);
        if (!leaving) LaunchSettings.MissionControlMode = false;
    }

    IEnumerator Start()
    {
        RefreshText();
        SetStatus(Loc.T("mc_loading"));

        simScene = SceneManager.GetSceneByName(LaunchSettings.SimulatorScene);
        if (!simScene.isLoaded)
        {
            if (!Application.CanStreamedLevelBeLoaded(LaunchSettings.SimulatorScene))
            {
                SetStatus("Simulator scene '" + LaunchSettings.SimulatorScene + "' is not in the build settings.");
                yield break;
            }
            AsyncOperation op = SceneManager.LoadSceneAsync(LaunchSettings.SimulatorScene, LoadSceneMode.Additive);
            while (!op.isDone) yield return null;
            simScene = SceneManager.GetSceneByName(LaunchSettings.SimulatorScene);
        }
        // Space lighting and the starfield come from the simulator scene.
        SceneManager.SetActiveScene(simScene);
        yield return null;                    // let the simulator's Start methods run
        yield return null;

        HookSimulator();
        BuildCameras();
        Select(0);
        ready = true;
        SetStatus("");
    }

    // ---- taking over the simulator scene -------------------------------------------

    void HookSimulator()
    {
        link = FindAnyObjectByType<VRLinkClient>();
        rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        panels = FindAnyObjectByType<SatelliteInfoPanel>();

        foreach (GameObject root in simScene.GetRootGameObjects())
        {
            // its own cameras and ears are off: you are in the room
            foreach (Camera c in root.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (AudioListener a in root.GetComponentsInChildren<AudioListener>(true)) a.enabled = false;
            foreach (TrackedPoseDriver t in root.GetComponentsInChildren<TrackedPoseDriver>(true)) t.enabled = false;
            // the Sun lights space, not the room
            foreach (Light l in root.GetComponentsInChildren<Light>(true)) l.cullingMask &= ~(1 << Layer);
            foreach (CameraWheel w in root.GetComponentsInChildren<CameraWheel>(true)) w.enabled = false;
        }
        if (rig != null)
        {
            rig.InputBlocked = true;          // WASD walks you round the room instead
            rig.SetView(VRViewRig.View.Orbit);
        }
        if (panels != null)
        {
            panels.allowGrab = false;
            SetLayer(panels.transform, OverlayLayer);
        }
        foreach (SunEarthIndicators ind in FindObjectsByType<SunEarthIndicators>(FindObjectsSortMode.None))
        {
            SetLayer(ind.transform, ArrowsLayer);
            foreach (Transform t in ind.GetComponentsInChildren<Transform>(true))
                if (t.name == "Earth Line" || t.name == "Earth Label") t.gameObject.layer = EarthArrowLayer;
                else if (t.name.StartsWith("Body Axis")) t.gameObject.layer = BodyAxesLayer;
            foreach (TextMeshPro label in ind.GetComponentsInChildren<TextMeshPro>(true)) labels.Add(label.transform);
        }
        RenderPipelineManager.beginCameraRendering += FaceLabels;
    }

    // What each monitor shows. The floating info panels only appear on the free camera (on the
    // other views they'd be seen from the side or from behind); the Earth arrow is left out where
    // the simulator hides it too.
    static int MaskFor(VRViewRig.View v)
    {
        int m = ~((1 << Layer) | (1 << 5));
        switch (v)
        {
            case VRViewRig.View.Orbit: return m;
            case VRViewRig.View.SunFixed: return m & ~(1 << OverlayLayer);
            case VRViewRig.View.Onboard: return m & ~((1 << OverlayLayer) | (1 << EarthArrowLayer) | (1 << BodyAxesLayer));
            default: return m & ~((1 << OverlayLayer) | (1 << EarthArrowLayer));
        }
    }

    // The arrow labels turn to face whichever monitor camera is drawing them, so they're never
    // seen backwards.
    readonly List<Transform> labels = new List<Transform>();

    void FaceLabels(ScriptableRenderContext ctx, Camera cam)
    {
        if (!ready || cam == null || cam.targetTexture == null || cam.transform.parent != transform) return;
        Vector3 up = cam.transform.up;
        foreach (Transform t in labels)
        {
            if (t == null) continue;
            Vector3 away = t.position - cam.transform.position;
            if (away.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(away, up);
        }
    }

    // ---- monitor cameras ----------------------------------------------------------

    void BuildCameras()
    {
        Camera simCam = rig != null ? rig.viewCamera : null;
        mainCam = MakeCamera("MC Main Feed", mainWidth, mainHeight, simCam);
        AssignTexture(mainScreen, mainCam.targetTexture);

        for (int i = 0; i < tileCams.Length; i++)
        {
            tileCams[i] = MakeCamera("MC Feed " + VRViewRig.AllViews[i], tileWidth, tileHeight, simCam);
            if (i < tileScreens.Length) AssignTexture(tileScreens[i], tileCams[i].targetTexture);
            tileCams[i].cullingMask = MaskFor(VRViewRig.AllViews[i]);
        }
        // the panels (only on the free camera) turn toward the free camera
        ViewFocus.Override = tileCams[0];

        panelScreens[0] = leftTopScreen;     // POSITION & ATTITUDE
        panelScreens[1] = rightTopScreen;    // EVENTS & SATELLITE
        panelScreens[2] = leftBottomScreen;  // TIMING & PLAYBACK
        panelScreens[3] = rightBottomScreen; // GROUND TRACK
        for (int i = 0; i < 4; i++)
        {
            Renderer screen = panelScreens[i];
            float aspect = ScreenAspect(screen, 1.4f);
            int w = panelTextureWidth, h = Mathf.Max(64, Mathf.RoundToInt(w / aspect));
            Camera c = MakeCamera("MC Panel Feed " + i, w, h, null);
            c.orthographic = true;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.01f, 0.02f, 0.04f, 1f);
            c.nearClipPlane = 2.8f;
            c.farClipPlane = 3.2f;           // only the panel itself, not what's behind it
            c.cullingMask = 1 << OverlayLayer;
            panelCams[i] = c;
            AssignTexture(screen, c.targetTexture);
        }

        windowCam = MakeCamera("MC Window", windowWidth, windowHeight, simCam);
        windowCam.fieldOfView = windowFov;
        windowCam.cullingMask &= ~((1 << OverlayLayer) | (1 << ArrowsLayer) | (1 << EarthArrowLayer) | (1 << BodyAxesLayer));   // a window onto space: no panels or arrows
        AssignTexture(windowScreen, windowCam.targetTexture);
    }

    Camera MakeCamera(string name, int w, int h, Camera copyFrom)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        owned.Add(go);
        var c = go.AddComponent<Camera>();
        if (copyFrom != null)
        {
            c.clearFlags = copyFrom.clearFlags;
            c.backgroundColor = copyFrom.backgroundColor;
            c.fieldOfView = copyFrom.fieldOfView;
        }
        else c.fieldOfView = 60f;
        c.nearClipPlane = 0.05f;
        c.farClipPlane = 20000f;              // the Sun is ~2000 units out
        c.cullingMask = ~((1 << Layer) | (1 << 5));   // not the room, not head-locked UI
        var rt = new RenderTexture(w, h, 24) { name = name, antiAliasing = 2 };
        rt.Create();
        owned.Add(rt);
        c.targetTexture = rt;
        c.aspect = (float)w / h;
        return c;
    }

    void AssignTexture(Renderer screen, Texture tex)
    {
        if (screen == null) return;
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        var m = new Material(sh);
        m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        m.SetColor("_BaseColor", Color.white);
        owned.Add(m);
        screen.sharedMaterial = m;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    static float ScreenAspect(Renderer r, float fallback)
    {
        if (r == null) return fallback;
        Vector3 s = r.transform.lossyScale;
        return s.y > 1e-4f ? Mathf.Abs(s.x / s.y) : fallback;
    }

    // ---- every frame ------------------------------------------------------------

    void LateUpdate()
    {
        if (!ready || rig == null) return;

        Vector3 pos; Quaternion rot;
        rig.GetViewPose(VRViewRig.AllViews[selected], out pos, out rot);
        Place(mainCam, pos, rot, VRViewRig.AllViews[selected]);
        for (int i = 0; i < tileCams.Length; i++)
        {
            rig.GetViewPose(VRViewRig.AllViews[i], out pos, out rot);
            Place(tileCams[i], pos, rot, VRViewRig.AllViews[i]);
        }
        PlaceWindow();

        if (Time.unscaledTime >= nextText) { nextText = Time.unscaledTime + 0.5f; RefreshText(); }
    }

    void Place(Camera c, Vector3 pos, Quaternion rot, VRViewRig.View v)
    {
        c.transform.SetPositionAndRotation(pos, rot);
        c.nearClipPlane = v == VRViewRig.View.Onboard ? onboardNearClip : 0.05f;
        c.cullingMask = MaskFor(v);
    }

    // Behind the satellite, looking out between the Earth and the Sun, so the window shows
    // the satellite with the Earth and (when they're not on opposite sides) the Sun.
    void PlaceWindow()
    {
        if (link == null || link.satellite == null || link.earth == null) return;
        Vector3 sat = link.satellite.position;
        Vector3 e = (link.earth.position - sat).normalized;
        Vector3 s = link.sun != null ? (link.sun.position - sat).normalized : e;
        Vector3 look = Vector3.Dot(e, s) < -0.6f ? e : (e + s).normalized;
        if (look.sqrMagnitude < 1e-6f) look = e;
        Vector3 up = Vector3.ProjectOnPlane(-e, look);
        if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.up, look);
        windowCam.transform.SetPositionAndRotation(sat - look * windowDistance + up.normalized * 1.5f,
                                                   Quaternion.LookRotation(look, up.normalized));
    }

    // Called after the info panels have turned (MissionControlPanels runs later in the frame).
    internal void PlacePanelCameras()
    {
        if (!ready || panels == null) return;
        for (int i = 0; i < 4; i++)
        {
            Camera c = panelCams[i];
            var rt = panels.GetPanelRect(i);
            if (c == null || rt == null) continue;
            Transform t = rt.transform;
            c.transform.SetPositionAndRotation(t.position - t.forward * 3f, t.rotation);
            Vector2 size = Vector2.Scale(rt.rect.size, new Vector2(t.lossyScale.x, t.lossyScale.y));
            float half = Mathf.Max(size.y * 0.5f, size.x * 0.5f / Mathf.Max(0.1f, c.aspect));
            c.orthographicSize = half * 1.03f;
        }
    }

    // ---- buttons ----------------------------------------------------------------

    public void OnButton(string id)
    {
        if (leaving) return;
        if (id.StartsWith("cam"))
        {
            int i;
            if (int.TryParse(id.Substring(3), out i)) Select(i);
            return;
        }
        switch (id)
        {
            case "enter": Leave(LaunchSettings.SimulatorScene, true); break;
            case "menu": Leave(LaunchSettings.IntroScene, false); break;
            case "settings": if (PauseMenu.Instance != null) PauseMenu.Instance.Open(); break;
            case "pause": if (link != null) link.TogglePause(); break;
            case "slower": if (link != null) link.Slower(); break;
            case "faster": if (link != null) link.Faster(); break;
            case "back60": if (link != null) link.SkipBack(); break;
            case "fwd60": if (link != null) link.SkipForward(); break;
        }
    }

    void Select(int i)
    {
        selected = Mathf.Clamp(i, 0, VRViewRig.AllViews.Length - 1);
        RefreshText();
    }

    void Leave(string scene, bool keepTime)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            SetStatus("Scene '" + scene + "' is not in the build settings.");
            return;
        }
        leaving = true;
        if (keepTime) LaunchSettings.RememberTime(link);
        LaunchSettings.MissionControlMode = false;
        if (ViewFocus.Override == mainCam) ViewFocus.Override = null;
        SetStatus(Loc.T("menu_loading"));
        SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
    }

    // ---- text -------------------------------------------------------------------

    void RefreshText()
    {
        Set(title, Loc.T("mc_title"));
        Set(hintText, Loc.T("mc_hint"));
        Set(windowLabel, Loc.T("mc_window"));
        Set(pickHint, Loc.T("mc_pick"));
        var views = VRViewRig.AllViews;
        if (mainLabel != null)
        {
            string extra = link != null && link.IsFilePlayback
                ? "   <color=#8FB3D9>" + Loc.Met(link.SimTime) + "  x" + Loc.N(link.EffectiveSpeed, "0.##") +
                  (link.IsPaused ? "  " + Loc.T("pb_paused") : "") + "</color>"
                : "";
            mainLabel.text = VRViewRig.ViewName(views[selected]) + extra;
        }
        for (int i = 0; i < tileLabels.Length && i < views.Length; i++)
        {
            if (tileLabels[i] == null) continue;
            // the camera on the big screen is marked with brackets and bold, not just colour
            tileLabels[i].text = i == selected ? "<b>[ " + VRViewRig.ViewName(views[i]) + " ]</b>" : VRViewRig.ViewName(views[i]);
            tileLabels[i].color = i == selected ? Palette.Good : new Color(0.85f, 0.92f, 1f);
        }
        if (buttonLabels != null)
            foreach (TextMeshPro t in buttonLabels)
            {
                if (t == null) continue;
                switch (t.name)
                {
                    case "Label enter": t.text = Loc.T("mc_enter"); break;
                    case "Label menu": t.text = Loc.T("mc_menu"); break;
                    case "Label settings": t.text = Loc.T("mc_settings"); break;
                    case "Label pause": t.text = Loc.T(link != null && link.IsPaused ? "mc_play" : "mc_pause"); break;
                    case "Label slower": t.text = Loc.T("mc_slower"); break;
                    case "Label faster": t.text = Loc.T("mc_faster"); break;
                    case "Label back60": t.text = "-60 s"; break;
                    case "Label fwd60": t.text = "+60 s"; break;
                }
            }
    }

    void SetStatus(string s) { Set(statusText, s); }
    static void Set(TextMeshPro t, string s) { if (t != null) t.text = s; }
}
