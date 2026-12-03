using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  TutorialController — the guided tour, started by TUTORIAL on the intro screen (or in the
//  pause menu's SETTINGS, which brings you back to the intro screen first).
//
//  It runs on the starting platform. The menu console makes way for a big screen, and the
//  real simulator runs on it: the simulator scene is loaded alongside the platform (like the
//  mission control room does) and filmed from the camera you're controlling.
//
//    * a caption card under the screen says what to do (English or French)
//    * reading steps go on with NEXT (point at it and pull the trigger, or click it)
//    * doing steps wait until you've really done it (looked around, started the simulation,
//      flown round the satellite, switched cameras ...), then say DONE and move on
//    * the last step lets you try everything, then ENTER SIMULATION goes into the real
//      simulator (MAIN MENU goes back); the menu button or Esc leaves at any time
//
//  The two worlds share one space, so they're kept apart with a layer, as in mission control:
//  the platform (and this tour's screen and card) goes on layer 30, your headset camera only
//  draws that layer, and the screen's camera draws everything else.
//
//  The steps' text is in TutorialSteps.cs. Nothing needs setting up: MainMenu calls Begin().
// =====================================================================================

[DefaultExecutionOrder(130)]   // after VRViewRig (100) and the panels (110): the screen camera follows the view
public partial class TutorialController : MonoBehaviour, IMenuHandler   // the step texts are in TutorialSteps.cs
{
    public static TutorialController Instance { get; private set; }

    /// <summary>The platform's layer during the tour (the same layer mission control uses for its room).</summary>
    public const int PlatformLayer = MissionControl.Layer;

    public double tourTime = 1480;            // T+0:24:40: wings and antenna out, next event coming up
    public float startDistance = 7f;          // free camera distance at the start: a good look at the satellite
    public Vector2 screenSize = new Vector2(3.2f, 1.8f);
    public Color highlightColor = new Color(1f, 0.82f, 0.2f, 1f);
    public Color doneColor = new Color(0.45f, 1f, 0.55f, 1f);
    public Color frameColor = new Color(0.3f, 0.85f, 1f, 0.95f);
    public Color cardColor = new Color(0.03f, 0.06f, 0.11f, 0.97f);

    enum Goal { Next, LookAround, Play, PauseThenPlay, Orbit, Zoom, PanelsOffOn, CameraOnboard, CameraFree, Finish }

    class Step
    {
        public Goal goal;
        public bool sim;                      // needs the simulator on the screen
        public string titleEn, bodyEn, titleFr, bodyFr;
    }

    MainMenu menu;
    Scene platformScene, simScene;
    readonly List<GameObject> platformRoots = new List<GameObject>();
    readonly bool[] ignoredBefore = new bool[32];
    Camera headCam;
    PlatformLocomotion walk;
    MenuPointer pointer;

    VRLinkClient link;
    VRViewRig rig;
    SatelliteInfoPanel panels;
    PlaybackController playback;
    bool simReady;

    Transform ui, wheel, screenRoot;
    Camera screenCam;
    RenderTexture rt;
    Material screenMat;
    TextMeshPro screenText, progressText, titleText, bodyText, statusText, wheelTitle;
    MenuButton bNext, bEnter, bMenu;
    readonly MenuButton[] wheelButtons = new MenuButton[5];
    bool wheelOpen;
    InputAction leave, wheelKey;
    readonly List<Object> owned = new List<Object>();

    List<Step> steps;
    int index = -1;
    bool ready, done, leaving;
    float doneAt, nextRelayer;

    // what each doing step watches
    float yawRef, yawMin, yawMax, zoomRef;
    Quaternion orbitRef;
    bool saw;

    static string L(string en, string fr) { return Loc.IsFrench ? fr : en; }

    // ---------------------------------------------------------------------------------
    //  Start / stop
    // ---------------------------------------------------------------------------------

    /// <summary>Start the tour on the intro screen's platform.</summary>
    public static void Begin(MainMenu menu)
    {
        if (Instance != null) return;
        var go = new GameObject("Tutorial (platform tour)");
        go.layer = PlatformLayer;
        go.AddComponent<TutorialController>().menu = menu;
    }

    void Awake()
    {
        Instance = this;
        leave = Btn("Tour Leave", "<Keyboard>/escape", "<XRController>{LeftHand}/{MenuButton}");
        wheelKey = Btn("Tour Camera Wheel", "<Keyboard>/e", "<XRController>{RightHand}/{SecondaryButton}");   // B
    }

    static InputAction Btn(string name, params string[] bindings)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string b in bindings) a.AddBinding(b);
        a.Enable();
        return a;
    }

    void OnEnable()
    {
        Loc.Changed += RefreshText;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
        RenderPipelineManager.endCameraRendering += AfterCamera;
    }

    void OnDisable()
    {
        Loc.Changed -= RefreshText;
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        RenderPipelineManager.endCameraRendering -= AfterCamera;
        AfterCamera(default(ScriptableRenderContext), screenCam);
    }

    // The screen's camera is lit by the simulator's Sun alone. URP picks one "main" directional light
    // per camera (the brightest it can see), and the platform's own sun would win and light nothing
    // there, leaving the satellite black. So the platform's lights are off while the screen draws.
    readonly List<Light> platformLights = new List<Light>();
    Light simSun, sunBefore;
    bool lightsSwapped;

    void BeforeCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == null || cam != screenCam || lightsSwapped) return;
        lightsSwapped = true;
        foreach (Light l in platformLights) if (l != null) l.enabled = false;
        sunBefore = RenderSettings.sun;
        if (simSun != null) RenderSettings.sun = simSun;
    }

    void AfterCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == null || cam != screenCam || !lightsSwapped) return;
        lightsSwapped = false;
        foreach (Light l in platformLights) if (l != null) l.enabled = true;
        RenderSettings.sun = sunBefore;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        LaunchSettings.TutorialMode = false;
        if (ViewFocus.Override == screenCam && screenCam != null) ViewFocus.Override = null;
        for (int i = 0; i < 32; i++)
            if (i != PlatformLayer) Physics.IgnoreLayerCollision(PlatformLayer, i, ignoredBefore[i]);
        foreach (InputAction a in new[] { leave, wheelKey }) if (a != null) a.Dispose();
        if (rt != null) rt.Release();
        foreach (Object o in owned) if (o != null) Destroy(o);
    }

    IEnumerator Start()
    {
        platformScene = gameObject.scene;
        walk = FindAnyObjectByType<PlatformLocomotion>();
        pointer = FindAnyObjectByType<MenuPointer>();
        headCam = walk != null && walk.viewCamera != null ? walk.viewCamera
                : pointer != null && pointer.viewCamera != null ? pointer.viewCamera : Camera.main;

        if (menu != null)
        {
            if (menu.menuPanel != null) menu.menuPanel.SetActive(false);     // the screen takes the console's place
            if (menu.tutorialPanel != null) menu.tutorialPanel.SetActive(false);
        }
        PlacePlayer();
        steps = BuildSteps();
        BuildUi();
        SeparatePlatform();
        ready = true;
        Show(0);
        yield return LoadSimulator();
    }

    // Stand in the usual spot, facing the console (where the screen now is).
    void PlacePlayer()
    {
        if (walk == null || menu == null) return;
        Transform root = menu.transform;
        Vector3 fwd = root.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 at = root.position - fwd * 2.8f;
        at.y = walk.transform.position.y;
        CharacterController cc = walk.body;
        bool was = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;
        walk.transform.SetPositionAndRotation(at, Quaternion.LookRotation(fwd, Vector3.up));
        if (cc != null) cc.enabled = was;
    }

    // Everything on the platform goes on its own layer, seen by your headset and lit by its own lights;
    // the simulator (loaded next) stays on the others and never collides with the platform.
    void SeparatePlatform()
    {
        foreach (GameObject r in platformScene.GetRootGameObjects()) platformRoots.Add(r);
        Relayer();
        for (int i = 0; i < 32; i++)
        {
            if (i == PlatformLayer) continue;
            ignoredBefore[i] = Physics.GetIgnoreLayerCollision(PlatformLayer, i);
            Physics.IgnoreLayerCollision(PlatformLayer, i, true);
        }
        foreach (GameObject r in platformRoots)
        {
            foreach (Light l in r.GetComponentsInChildren<Light>(true))
            {
                l.cullingMask = 1 << PlatformLayer;
                if (l.enabled) platformLights.Add(l);
            }
            foreach (Camera c in r.GetComponentsInChildren<Camera>(true))
                if (c.targetTexture == null) c.cullingMask = 1 << PlatformLayer;
        }
        if (headCam != null) headCam.cullingMask = 1 << PlatformLayer;
        if (pointer != null) pointer.raycastMask = 1 << PlatformLayer;
    }

    // Also run now and then: buttons build their skins when they first show.
    void Relayer()
    {
        foreach (GameObject r in platformRoots) if (r != null) SetPlatformLayer(r.transform);
    }

    static void SetPlatformLayer(Transform t)
    {
        // volumes keep their layer: the cameras' volume masks pick them up by it
        if (t.gameObject.layer != PlatformLayer && t.GetComponent<Volume>() == null) t.gameObject.layer = PlatformLayer;
        foreach (Transform c in t) SetPlatformLayer(c);
    }

    IEnumerator LoadSimulator()
    {
        LaunchSettings.TutorialMode = true;    // the simulator plays the built-in recording, with no pause menu
        LaunchSettings.MarkChosen();
        string scene = LaunchSettings.SimulatorScene;
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            screenText.text = "Simulator scene '" + scene + "' is not in the build settings.";
            yield break;
        }
        AsyncOperation op = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
        while (!op.isDone) yield return null;
        simScene = SceneManager.GetSceneByName(scene);
        // Space lighting comes from the simulator scene (as in mission control): the platform scene's
        // baked environment left the satellite's metal and solar panels black on the screen.
        SceneManager.SetActiveScene(simScene);
        DynamicGI.UpdateEnvironment();
        yield return null;                     // let the simulator's Start methods run
        yield return null;

        HookSimulator();
        float wait = 0f;
        while ((link == null || !link.IsFilePlayback) && wait < 8f) { wait += Time.unscaledDeltaTime; yield return null; }
        if (link != null && link.IsFilePlayback)
        {
            link.SeekTo(tourTime, false);
            link.SetPaused(true);
        }
        if (rig != null)
        {
            rig.SetView(VRViewRig.View.Orbit);
            rig.orbitDistance = startDistance;
        }
        BuildScreenCamera();
        simReady = true;
        Show(index);                           // the current step can start now
    }

    // The simulator's own cameras, ears, head tracking and camera wheel are off: you're on the platform.
    void HookSimulator()
    {
        foreach (GameObject root in simScene.GetRootGameObjects())
        {
            foreach (Camera c in root.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (AudioListener a in root.GetComponentsInChildren<AudioListener>(true)) a.enabled = false;
            foreach (TrackedPoseDriver t in root.GetComponentsInChildren<TrackedPoseDriver>(true)) t.enabled = false;
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                l.cullingMask &= ~(1 << PlatformLayer);
                if (l.type == LightType.Directional && l.enabled && (simSun == null || l.intensity > simSun.intensity)) simSun = l;
            }
        }
        link = FindAnyObjectByType<VRLinkClient>();
        rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        panels = FindAnyObjectByType<SatelliteInfoPanel>();
        playback = FindAnyObjectByType<PlaybackController>();
        if (panels != null) panels.allowGrab = false;
        DisableSimExtras();
    }

    // The simulator's camera wheel and controller models (made at its start) belong to its own camera.
    void DisableSimExtras()
    {
        if (!simScene.IsValid() || !simScene.isLoaded) return;
        foreach (CameraWheel w in FindObjectsByType<CameraWheel>(FindObjectsSortMode.None)) if (w.enabled) w.enabled = false;
        foreach (ControllerVisuals c in FindObjectsByType<ControllerVisuals>(FindObjectsSortMode.None)) if (c.enabled) c.enabled = false;
    }

    void BuildScreenCamera()
    {
        var go = new GameObject("Tour Screen Camera");
        go.transform.SetParent(transform, false);
        screenCam = go.AddComponent<Camera>();
        Camera src = rig != null ? rig.viewCamera : null;
        if (src != null) { screenCam.clearFlags = src.clearFlags; screenCam.backgroundColor = src.backgroundColor; }
        screenCam.fieldOfView = 60f;
        screenCam.nearClipPlane = 0.05f;
        screenCam.farClipPlane = 20000f;      // the Sun is ~2000 units out
        screenCam.cullingMask = ~((1 << PlatformLayer) | (1 << 5) | (1 << PlayerAvatar.AvatarLayer));
        rt = new RenderTexture(1600, 900, 24) { name = "Tour Screen", antiAliasing = 2 };
        rt.Create();
        owned.Add(rt);
        screenCam.targetTexture = rt;
        screenCam.aspect = 16f / 9f;
        var data = screenCam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;
        ViewFocus.Override = screenCam;       // the panels and labels turn toward the screen's camera
        ShowFeed(steps[Mathf.Max(0, index)].sim);
    }

    void EnterSimulation()
    {
        if (leaving) return;
        leaving = true;
        statusText.text = Loc.T("menu_loading");
        LaunchSettings.TutorialMode = false;
        LaunchSettings.MarkChosen();
        ViewFocus.Override = null;
        SceneManager.LoadSceneAsync(LaunchSettings.SimulatorScene, LoadSceneMode.Single);   // starts with its "press A to start" prompt
    }

    void BackToMenu()
    {
        if (leaving) return;
        leaving = true;
        LaunchSettings.TutorialMode = false;
        ViewFocus.Override = null;
        SceneManager.LoadSceneAsync(LaunchSettings.IntroScene, LoadSceneMode.Single);
    }

    // ---------------------------------------------------------------------------------
    //  The screen, the caption card and the camera wheel
    // ---------------------------------------------------------------------------------

    static readonly Vector3 ScreenCentre = new Vector3(0f, 2.25f, 0.5f);   // in the console's space
    static readonly Vector3 CardCentre = new Vector3(0f, 0.78f, -0.2f);    // in front of the pedestal, its frame clear of the screen's
    static readonly Vector2 CardSize = new Vector2(2.9f, 0.62f);

    void BuildUi()
    {
        ui = new GameObject("Tour UI").transform;
        ui.SetParent(transform, false);
        if (menu != null) ui.SetPositionAndRotation(menu.transform.position, menu.transform.rotation);
        else ui.position = new Vector3(0f, 0f, 2.8f);

        // ---- screen (hidden until the simulation is on it) ----
        screenRoot = new GameObject("Screen").transform;
        screenRoot.SetParent(ui, false);
        if (LeanSkin.Available)
            LeanSkin.Card(screenRoot, "Screen Frame", ScreenCentre + new Vector3(0f, 0f, 0.03f), screenSize + new Vector2(0.08f, 0.08f),
                          cardColor, frameColor, 0.05f, true, 17, false, false);   // plain frame: the sci-fi one's tabs hit the title and the card
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        screenMat = new Material(sh);
        owned.Add(screenMat);
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Screen Picture";
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(screenRoot, false);
        q.transform.localPosition = ScreenCentre;
        q.transform.localScale = new Vector3(screenSize.x, screenSize.y, 1f);
        var qr = q.GetComponent<MeshRenderer>();
        qr.sharedMaterial = screenMat;
        qr.shadowCastingMode = ShadowCastingMode.Off;
        qr.receiveShadows = false;
        screenText = Text(screenRoot, "Screen Text", ScreenCentre + new Vector3(0f, 0f, -0.01f), screenSize * 0.8f, 6f, TextAlignmentOptions.Center);
        screenText.color = new Color(0.45f, 0.85f, 1f);
        screenText.fontStyle = FontStyles.Bold;
        ShowFeed(false);

        // ---- caption card ----
        if (LeanSkin.Available)
            LeanSkin.Card(ui, "Caption Card", CardCentre + new Vector3(0f, 0f, 0.02f), CardSize, cardColor, highlightColor, 0.05f, true, 18);
        float left = -CardSize.x / 2f + 0.1f, textW = 1.95f, cx = left + textW / 2f, z = CardCentre.z - 0.01f;
        progressText = Text(ui, "Progress", new Vector3(cx, CardCentre.y + 0.25f, z), new Vector2(textW, 0.07f), 0.8f, TextAlignmentOptions.Left);
        progressText.color = new Color(0.6f, 0.75f, 0.9f);
        titleText = Text(ui, "Title", new Vector3(cx, CardCentre.y + 0.15f, z), new Vector2(textW, 0.13f), 2.2f, TextAlignmentOptions.Left);
        titleText.color = highlightColor;
        titleText.fontStyle = FontStyles.Bold;
        bodyText = Text(ui, "Body", new Vector3(cx, CardCentre.y - 0.07f, z), new Vector2(textW, 0.28f), 1.4f, TextAlignmentOptions.TopLeft);
        bodyText.color = Color.white;
        bodyText.textWrappingMode = TextWrappingModes.Normal;
        statusText = Text(ui, "Status", new Vector3(cx, CardCentre.y - 0.255f, z), new Vector2(textW, 0.07f), 1.1f, TextAlignmentOptions.Left);
        statusText.fontStyle = FontStyles.Bold;

        float bx = CardSize.x / 2f - 0.42f;   // buttons right of the text (the text ends at x = left + textW)
        bNext = Button(ui, "next", new Vector3(bx, CardCentre.y, CardCentre.z), new Vector2(0.62f, 0.24f),
                       new Color(0.10f, 0.42f, 0.20f), new Color(0.20f, 0.80f, 0.40f));
        bEnter = Button(ui, "enter", new Vector3(bx, CardCentre.y + 0.13f, CardCentre.z), new Vector2(0.66f, 0.21f),
                        new Color(0.10f, 0.42f, 0.20f), new Color(0.20f, 0.80f, 0.40f));
        bMenu = Button(ui, "mainmenu", new Vector3(bx, CardCentre.y - 0.13f, CardCentre.z), new Vector2(0.66f, 0.21f),
                       new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f));

        // ---- camera wheel (in front of the screen; hold B / E) ----
        wheel = new GameObject("Camera Wheel").transform;
        wheel.SetParent(ui, false);
        wheel.localPosition = ScreenCentre + new Vector3(0f, 0f, -0.25f);
        if (LeanSkin.Available)
            LeanSkin.Card(wheel, "Wheel Card", new Vector3(0f, 0f, 0.02f), new Vector2(2.5f, 1.45f), new Color(0.03f, 0.06f, 0.11f, 0.9f), frameColor, 0.05f, true, 18);
        wheelTitle = Text(wheel, "Wheel Title", new Vector3(0f, 0f, -0.01f), new Vector2(0.9f, 0.3f), 1.6f, TextAlignmentOptions.Center);
        wheelTitle.color = highlightColor;
        wheelTitle.fontStyle = FontStyles.Bold;
        for (int i = 0; i < wheelButtons.Length; i++)
        {
            float a = (90f - i * 72f) * Mathf.Deg2Rad;
            var p = new Vector3(Mathf.Cos(a) * 0.82f, Mathf.Sin(a) * 0.5f, 0f);
            wheelButtons[i] = Button(wheel, "view" + i, p, new Vector2(0.78f, 0.2f),
                                     new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f));
        }
        wheel.gameObject.SetActive(false);
        SetPlatformLayer(ui);
    }

    // The screen only appears for the steps that use the simulation (before that there's nothing on it).
    void ShowFeed(bool on)
    {
        if (screenMat == null) return;
        if (screenRoot != null && screenRoot.gameObject.activeSelf != on) screenRoot.gameObject.SetActive(on);
        bool feed = on && simReady && rt != null;
        Texture t = feed ? rt : null;
        Color c = feed ? Color.white : new Color(0.02f, 0.04f, 0.07f);
        screenMat.mainTexture = t;
        screenMat.SetTexture("_BaseMap", t);
        screenMat.SetColor("_BaseColor", c);
        screenMat.color = c;
        screenText.gameObject.SetActive(!feed);
        screenText.text = L("Loading the simulation…", "Chargement de la simulation…");
    }

    TextMeshPro Text(Transform parent, string name, Vector3 pos, Vector2 size, float maxFont, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = maxFont;
        t.alignment = align;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.sortingOrder = 20;
        return t;
    }

    MenuButton Button(Transform parent, string id, Vector3 pos, Vector2 size, Color baseC, Color hoverC)
    {
        var go = new GameObject("Button " + id);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;                    // before MenuButton.Awake reads its rest position
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(size.x, size.y, 0.04f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(go.transform, false);
        body.transform.localScale = new Vector3(size.x, size.y, 0.04f);
        var r = body.GetComponent<MeshRenderer>();
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        m.SetColor("_BaseColor", Color.white);
        owned.Add(m);
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        TextMeshPro label = Text(go.transform, "Label", new Vector3(0f, 0f, -0.025f), new Vector2(size.x - 0.08f, size.y - 0.06f), 1.4f,
                                 TextAlignmentOptions.Center);
        label.color = Color.white;
        label.fontStyle = FontStyles.Bold;

        var b = go.AddComponent<MenuButton>();
        b.id = id;
        b.handler = this;
        b.label = label;
        b.body = r;
        b.pressDepth = 0.015f;
        b.baseColor = baseC;
        b.hoverColor = hoverC;
        return b;
    }

    void OpenWheel()
    {
        wheelOpen = true;
        RefreshWheel();
        wheel.gameObject.SetActive(true);
        SetPlatformLayer(wheel);
    }

    void CloseWheel()
    {
        wheelOpen = false;
        wheel.gameObject.SetActive(false);
        foreach (MenuButton b in wheelButtons) if (b != null) b.SetHover(false);
    }

    void RefreshWheel()
    {
        wheelTitle.text = Loc.T("cam_wheel_title");
        for (int i = 0; i < wheelButtons.Length; i++)
        {
            VRViewRig.View v = VRViewRig.AllViews[i];
            bool current = rig != null && rig.CurrentView == v;
            wheelButtons[i].label.text = (current ? "<color=#73FF8C>" : "") + VRViewRig.ViewName(v) + (current ? "</color>" : "");
        }
    }

    void SelectView(int i)
    {
        if (rig != null && i >= 0 && i < VRViewRig.AllViews.Length) rig.SetView(VRViewRig.AllViews[i]);
        CloseWheel();
    }

    public void OnButton(string id)
    {
        if (leaving || !ready) return;
        if (id.StartsWith("view"))
        {
            int i;
            if (int.TryParse(id.Substring(4), out i)) SelectView(i);
            return;
        }
        switch (id)
        {
            case "next": if (steps[index].goal == Goal.Next) Advance(); break;
            case "enter": EnterSimulation(); break;
            case "mainmenu": BackToMenu(); break;
        }
    }

    // ---------------------------------------------------------------------------------
    //  Steps
    // ---------------------------------------------------------------------------------

    void Show(int i)
    {
        index = Mathf.Clamp(i, 0, steps.Count - 1);
        Step s = steps[index];
        done = false;
        CloseWheel();
        RefreshText();
        ShowFeed(s.sim);
        if (s.sim && !simReady) return;        // starts again once the simulation has loaded

        // What you can use in this step (so A on NEXT doesn't also pause the simulation, and so on).
        bool simStage = s.sim;
        bool flying = s.goal == Goal.Orbit || s.goal == Goal.Zoom || s.goal == Goal.Finish;   // sticks / right mouse fly the camera
        if (walk != null)
        {
            // You can always look around (head, or right mouse on desktop); on the simulation's steps the
            // sticks drive it instead of walking, and while the right mouse flies the camera the desktop
            // view turns gently back to the screen.
            walk.enabled = true;
            walk.lookOnly = simStage;
            walk.mouseLook = !(simStage && flying);
            walk.easeToFace = true;
            if (menu != null) walk.faceForward = menu.transform.forward;
        }
        if (rig != null) rig.InputBlocked = !flying;
        if (playback != null) playback.enabled = s.goal == Goal.Play || s.goal == Goal.PauseThenPlay || s.goal == Goal.Finish;

        saw = false;
        switch (s.goal)
        {
            case Goal.LookAround: yawRef = HeadYaw(); yawMin = yawMax = 0f; break;
            case Goal.Play: if (link != null && link.IsFilePlayback) link.SetPaused(true); break;
            case Goal.Orbit:
                if (rig != null)
                {
                    if (rig.CurrentView != VRViewRig.View.Orbit) rig.SetView(VRViewRig.View.Orbit);
                    Vector3 p; rig.GetViewPose(VRViewRig.View.Orbit, out p, out orbitRef);
                }
                break;
            case Goal.Zoom:
                if (rig != null) { if (rig.CurrentView != VRViewRig.View.Orbit) rig.SetView(VRViewRig.View.Orbit); zoomRef = rig.orbitDistance; }
                break;
            case Goal.PanelsOffOn: if (panels != null) panels.show = true; break;
            case Goal.CameraOnboard: if (rig != null && rig.CurrentView == VRViewRig.View.Onboard) rig.SetView(VRViewRig.View.Orbit); break;
        }
        // After trying a camera, the tour brings you back to the free camera itself (no second switch needed).
        bool cameraStep = s.goal == Goal.CameraOnboard || s.goal == Goal.CameraFree || s.goal == Goal.Finish;
        if (!cameraStep && rig != null && rig.CurrentView != VRViewRig.View.Orbit) rig.SetView(VRViewRig.View.Orbit);
    }

    void Advance()
    {
        if (index < steps.Count - 1) Show(index + 1);
    }

    void RefreshText()
    {
        if (steps == null || index < 0 || titleText == null) return;
        Step s = steps[index];
        bool fr = Loc.IsFrench;
        progressText.text = (fr ? "TUTORIEL  ·  Étape " : "TUTORIAL  ·  Step ") + (index + 1) + " / " + steps.Count +
                            (fr ? "      Quitter : Menu / Échap" : "      Leave: Menu / Esc");
        titleText.text = fr ? s.titleFr : s.titleEn;
        bodyText.text = fr ? s.bodyFr : s.bodyEn;
        bool next = s.goal == Goal.Next, finish = s.goal == Goal.Finish;
        bNext.gameObject.SetActive(next);
        bEnter.gameObject.SetActive(finish);
        bMenu.gameObject.SetActive(finish);
        bNext.label.text = L("NEXT", "SUIVANT");
        bEnter.label.text = L("START", "LANCER");
        bMenu.label.text = Loc.T("pause_mainmenu");
        if (done) { statusText.text = L("DONE!", "BRAVO !"); statusText.color = doneColor; }
        else if (s.sim && !simReady) { statusText.text = L("Loading the simulation…", "Chargement de la simulation…"); statusText.color = highlightColor; }
        else if (next || finish) statusText.text = "";
        else { statusText.text = L("Your turn!", "À vous !"); statusText.color = highlightColor; }
        if (wheelOpen) RefreshWheel();
        if (screenText != null && screenText.gameObject.activeSelf) ShowFeed(s.sim);
    }

    float HeadYaw() { return headCam != null ? headCam.transform.eulerAngles.y : 0f; }

    void Update()
    {
        if (!ready || leaving) return;
        if (leave.WasPressedThisFrame()) { BackToMenu(); return; }
        if (Time.unscaledTime >= nextRelayer)
        {
            nextRelayer = Time.unscaledTime + 1f;
            Relayer();
            DisableSimExtras();
        }

        Step s = steps[index];
        UpdateWheel(s);
        if (s.sim && !simReady) return;
        if (done)
        {
            if (Time.unscaledTime >= doneAt) Advance();
            return;
        }
        if (GoalMet(s))
        {
            if (s.goal == Goal.LookAround) { Advance(); return; }   // straight on, no DONE pause
            done = true;
            doneAt = Time.unscaledTime + 1.2f;
            RefreshText();
        }
    }

    // Hold B (or E), point at a camera, let go; or point and pull the trigger.
    void UpdateWheel(Step s)
    {
        bool allowed = simReady && (s.goal == Goal.CameraOnboard || s.goal == Goal.CameraFree || s.goal == Goal.Finish);
        if (!allowed) { if (wheelOpen) CloseWheel(); return; }
        if (!wheelOpen && wheelKey.WasPressedThisFrame()) OpenWheel();
        else if (wheelOpen && wheelKey.WasReleasedThisFrame())
        {
            int pick = -1;
            for (int i = 0; i < wheelButtons.Length; i++) if (wheelButtons[i].Hovered) pick = i;
            if (pick >= 0) SelectView(pick); else CloseWheel();
        }
    }

    bool GoalMet(Step s)
    {
        switch (s.goal)
        {
            case Goal.LookAround:
            {
                float d = Mathf.DeltaAngle(yawRef, HeadYaw());
                yawMin = Mathf.Min(yawMin, d); yawMax = Mathf.Max(yawMax, d);
                return yawMax >= 20f && yawMin <= -20f;           // a glance each way is enough
            }
            case Goal.Play:
                return link == null || !link.IsFilePlayback || !link.IsPaused;
            case Goal.PauseThenPlay:
                if (link == null || !link.IsFilePlayback) return true;
                if (link.IsPaused) saw = true;
                return saw && !link.IsPaused;
            case Goal.Orbit:
            {
                if (rig == null) return true;
                Vector3 p; Quaternion r;
                rig.GetViewPose(VRViewRig.View.Orbit, out p, out r);
                return Quaternion.Angle(orbitRef, r) >= 40f;
            }
            case Goal.Zoom:
                return rig == null || Mathf.Abs(rig.orbitDistance - zoomRef) >= 2.5f;
            case Goal.PanelsOffOn:
                if (panels == null) return true;
                if (!panels.show) saw = true;
                return saw && panels.show;
            case Goal.CameraOnboard:
                return rig == null || rig.CurrentView == VRViewRig.View.Onboard;
            case Goal.CameraFree:
                return rig == null || rig.CurrentView == VRViewRig.View.Orbit;
        }
        return false;                                               // NEXT / the last step: a button moves on
    }

    void LateUpdate()
    {
        if (!simReady || screenCam == null || rig == null) return;
        Vector3 pos; Quaternion rot;
        VRViewRig.View v = rig.CurrentView;
        rig.GetViewPose(v, out pos, out rot);
        screenCam.transform.SetPositionAndRotation(pos, rot);
        screenCam.nearClipPlane = v == VRViewRig.View.Onboard ? 0.9f : 0.05f;   // skip the inside of the hull
    }

    // ---------------------------------------------------------------------------------
    //  Controls pages (the pause menu's KEYBINDS)
    // ---------------------------------------------------------------------------------

    // Two columns, one line per row: the text is never wrapped, so auto-size shrinks it until the
    // longest row fits the box, and nothing (French especially) runs into the other column.
    static string Row(string what, string how)
    {
        return what + "<pos=44%><color=#FFD040>" + how + "</color>\n";
    }

    public static string PageVr(bool fr)
    {
        if (fr)
            return "<size=130%><b>COMMANDES : CASQUE RV</b></size>\n\n" +
                   Row("Regarder", "Tourner la tête") +
                   Row("Caméras (roue)", "Maintenir B, viser, relâcher") +
                   Row("Tourner autour", "Joystick G gauche / droite") +
                   Row("Dessus / dessous", "Joystick G haut / bas") +
                   Row("Zoom", "Poignée G / D") +
                   Row("Recentrer la caméra", "Cliquer un joystick") +
                   Row("Pause / lecture", "A") +
                   Row("Vitesse", "Joystick D gauche / droite") +
                   Row("Événements", "Joystick D haut / bas") +
                   Row("Lignes Soleil / Terre", "Y") +
                   Row("Flèche de vitesse", "Maintenir Y") +
                   Row("Panneaux", "X") +
                   Row("Panneaux en place", "Maintenir X") +
                   Row("Déplacer un panneau", "Viser + gâchette") +
                   Row("± 60 s", "Gâchette G / D") +
                   Row("Centre de contrôle", "Bouton du satellite") +
                   Row("Marcher / tourner", "Joystick G / D") +
                   Row("Voix", "« Ordinateur » + commande") +
                   Row("Menu pause", "Bouton menu");
        return "<size=130%><b>CONTROLS: VR HEADSET</b></size>\n\n" +
               Row("Look around", "Turn your head") +
               Row("Cameras (wheel)", "Hold B, point, let go") +
               Row("Circle the satellite", "Left stick left / right") +
               Row("Over / under", "Left stick up / down") +
               Row("Zoom", "Left / right grip") +
               Row("Reset camera", "Click a thumbstick") +
               Row("Pause / play", "A") +
               Row("Speed", "Right stick left / right") +
               Row("Events", "Right stick up / down") +
               Row("Sun / Earth lines", "Y") +
               Row("Velocity arrow", "Hold Y") +
               Row("Panels", "X") +
               Row("Reset panels", "Hold X") +
               Row("Move a panel", "Point + hold trigger") +
               Row("± 60 s", "Left / right trigger") +
               Row("Mission control", "Satellite's button") +
               Row("Walk / turn", "Left / right stick") +
               Row("Voice", "\"Computer\" + command") +
               Row("Pause menu", "Menu button");
    }

    public static string PageKeyboard(bool fr)
    {
        if (fr)
            return "<size=130%><b>COMMANDES : CLAVIER ET SOURIS</b></size>\n\n" +
                   Row("Regarder / tourner", "Clic droit + glisser, W A S D") +
                   Row("Zoom", "Molette, Q / Z") +
                   Row("Caméras (roue)", "Maintenir E") +
                   Row("Pause / lecture", "Espace") +
                   Row("Vitesse", "- / =") +
                   Row("± 60 s", "Flèches gauche / droite") +
                   Row("Événements", "P / N") +
                   Row("Au début", "R") +
                   Row("Lignes Soleil / Terre", "L") +
                   Row("Panneaux", "I  (1 à 4 : un seul)") +
                   Row("Énergie / graphique", "5 / 6") +
                   Row("Déplacer un panneau", "Clic gauche + glisser") +
                   Row("Panneaux en place", "H") +
                   Row("Centre de contrôle", "Clic sur le satellite") +
                   Row("Marcher", "W A S D") +
                   Row("Recentrer", "C") +
                   Row("Menu pause", "Échap");
        return "<size=130%><b>CONTROLS: KEYBOARD AND MOUSE</b></size>\n\n" +
               Row("Look / fly around", "Right-drag, or W A S D") +
               Row("Zoom", "Mouse wheel, Q / Z") +
               Row("Cameras (wheel)", "Hold E") +
               Row("Pause / play", "Space") +
               Row("Speed", "- / =") +
               Row("± 60 s", "Left / Right arrow") +
               Row("Events", "P / N") +
               Row("Back to start", "R") +
               Row("Sun / Earth lines", "L") +
               Row("Panels", "I  (1 to 4: one panel)") +
               Row("Power / graph", "5 / 6") +
               Row("Move a panel", "Left-drag") +
               Row("Reset panels", "H") +
               Row("Mission control", "Click the satellite") +
               Row("Walk", "W A S D") +
               Row("Re-centre", "C") +
               Row("Pause menu", "Esc");
    }

    // ---------------------------------------------------------------------------------
    //  Step builders (used in TutorialSteps.cs)
    // ---------------------------------------------------------------------------------

    static Step S(Goal goal, bool sim, string tEn, string bEn, string tFr, string bFr)
    {
        return new Step { goal = goal, sim = sim, titleEn = tEn, bodyEn = bEn, titleFr = tFr, bodyFr = bFr };
    }
}
