using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  PauseMenu — the in-game menu of the simulator scene.
//
//  Open / close:  Esc, or the menu button (≡) on the left controller.
//  Point with either controller and pull the trigger, or left click with the mouse.
//
//    PAUSED     RESUME       back to the simulation
//               SETTINGS  -> TUTORIAL (restarts the scene as the guided tour)
//                            LANGUAGE (English <-> Français)
//                            PANEL INFO (standard <-> advanced, see InfoSettings)
//                            COLOURS (standard <-> colour-blind safe, see ColourSettings)
//               KEYBINDS  -> every control, for the VR headset or the keyboard and mouse
//               MAIN MENU    back to the intro screen (StartingScreen)
//
//  Esc / menu button on a sub-page goes back one page; on the first page it resumes.
//  While open it follows you (walk and turn, it stays in front of you) and is drawn on top of
//  everything, so it never sinks into the desk, a wall or a panel.
//  AR view: in the headset, opening the menu swaps the simulation (or the mission control room)
//  for the real room around you (Meta Quest passthrough, see PassthroughView), with the menu still
//  in front of you. Without passthrough (desktop, or Quest Link with it switched off) it opens over
//  the simulation or the room.
//  While open, the simulation is hidden and you see the real world around the menu, like AR
//  (PassthroughView): the headset's passthrough cameras, or the webcam on desktop. Turn it off
//  with "AR While Paused" on this component.
//  The menu's card is solid to the lasers: they stop on it and can't click anything behind it.
//  While open, a recorded file is paused and the time controls (PlaybackController) are off.
//  Live data keeps running: the simulator owns time.
//
//  Nothing needs setting up: it creates itself when the simulator scene loads
//  (any scene with a VRLinkClient), except in tour mode, where TutorialController runs.
//  In the mission control room it opens from the SETTINGS button on the desk (or Esc / menu
//  button) in front of the room's camera; the room's own pointer clicks it there.
// =====================================================================================

[DefaultExecutionOrder(110)]   // after VRViewRig has placed the camera this frame
public class PauseMenu : MonoBehaviour, IMenuHandler
{
    public static PauseMenu Instance { get; private set; }

    public string introScene = "StartingScreen";
    public float distance = 2.5f;             // metres in front of the eyes
    public float drop = 0.15f;                // a little below eye level
    public Color frameColor = new Color(0.35f, 0.75f, 1f, 1f);
    public Color cardColor = new Color(0.03f, 0.06f, 0.11f, 1f);
    public Color titleColor = new Color(1f, 0.82f, 0.2f, 1f);

    [Tooltip("While the menu is open, hide the simulation and show the real world behind it (headset passthrough, or the webcam on desktop).")]
    public bool arWhilePaused = true;

    public bool IsOpen { get { return open; } }

    enum Page { Main, Settings, Keybinds }

    VRLinkClient link;
    VRViewRig rig;
    PlaybackController playback;
    InputAction toggle;

    Transform ui;
    GameObject pointerGo;
    PassthroughView passthrough;
    readonly Dictionary<Page, GameObject> pages = new Dictionary<Page, GameObject>();
    readonly List<Material> materials = new List<Material>();
    TextMeshPro mainTitle, mainNote, mainHint, settingsTitle, settingsNote, settingsHint, keysText;
    MenuButton bResume, bSettings, bKeys, bMainMenu, bTutorial, bLanguage, bInfo, bPower, bColour, bVoice, bSettingsBack, bKeysMode, bKeysBack;

    bool open, wasPaused, playbackWasEnabled, keysShowVr, leaving;
    Page page;

    // AR view while open (PassthroughView) and what it changed on the lasers
    readonly PassthroughView ar = new PassthroughView();
    MenuPointer roomPointer;                  // mission control's pointer, while it clicks the AR menu
    int roomPointerMask, roomLaserLayer, ownLaserLayer;

    // ---------------------------------------------------------------------------------
    //  Create automatically in the simulator scene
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
        if (LaunchSettings.TutorialMode || Instance != null) return;
        var l = FindAnyObjectByType<VRLinkClient>();
        if (l == null) return;
        new GameObject("Pause Menu").AddComponent<PauseMenu>().link = l;
    }

    void Awake()
    {
        Instance = this;
        toggle = new InputAction("Pause Menu", InputActionType.Button);
        toggle.AddBinding("<Keyboard>/escape");
        toggle.AddBinding("<XRController>{LeftHand}/{MenuButton}");
    }

    void OnEnable() { toggle.Enable(); Loc.Changed += Refresh; }
    void OnDisable() { toggle.Disable(); Loc.Changed -= Refresh; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        toggle.Dispose();
        if (ui != null) Destroy(ui.gameObject);
        if (pointerGo != null) Destroy(pointerGo);
        ar.Dispose();
        foreach (Material m in materials) if (m != null) Destroy(m);
    }

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        playback = FindAnyObjectByType<PlaybackController>();
        if (playback != null && !string.IsNullOrEmpty(playback.introScene)) introScene = playback.introScene;

        passthrough = gameObject.AddComponent<PassthroughView>();
        BuildUi();
        BuildPointer();
        ui.gameObject.SetActive(false);
        if (pointerGo != null) pointerGo.SetActive(false);
        Refresh();
    }

    void LateUpdate()
    {
        if (!open || ui == null) return;
        Follow();
        DrawOnTop();
        ar.Tick();
        ApplyLayer();
    }

    // In the AR view only the "Pause AR" layer is drawn; in the mission control room only the room's
    // layer is drawn and clicked. Everything in the menu (including the buttons' skins, built when
    // they first show) goes on the right one.
    void ApplyLayer()
    {
        if (ar.Active) SetLayer(ui, PassthroughView.Layer);
        else if (LaunchSettings.MissionControlMode) SetLayer(ui, MissionControl.Layer);
        else SetLayer(ui, 0);
    }

    static void SetLayer(Transform t, int layer)
    {
        if (t.gameObject.layer != layer) t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    void Update()
    {
        if (leaving || TutorialController.Instance != null) return;
        if (!toggle.WasPressedThisFrame()) return;
        if (!open) Open();
        else if (page != Page.Main) ShowPage(Page.Main);
        else Close();
    }

    // ---------------------------------------------------------------------------------
    //  Open / close / pages
    // ---------------------------------------------------------------------------------

    public void Open()
    {
        if (open || ui == null) return;
        open = true;
        if (link != null && link.IsFilePlayback) { wasPaused = link.IsPaused; link.SetPaused(true); }
        if (playback != null) { playbackWasEnabled = playback.enabled; playback.enabled = false; }
        keysShowVr = XRSettings.isDeviceActive;
        Place();
        ui.gameObject.SetActive(true);
        if (pointerGo != null) pointerGo.SetActive(true);
        if (arWhilePaused) EnterAr();
        ApplyLayer();
        ShowPage(Page.Main);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        ExitAr();
        ui.gameObject.SetActive(false);
        if (pointerGo != null) pointerGo.SetActive(false);
        SetLaserTarget(null);
        if (link != null && link.IsFilePlayback) link.SetPaused(wasPaused);
        if (playback != null) playback.enabled = playbackWasEnabled;
    }

    void ShowPage(Page p)
    {
        page = p;
        foreach (var kv in pages) kv.Value.SetActive(kv.Key == p);
        Refresh();
    }

    public void OnButton(string id)
    {
        if (leaving) return;
        switch (id)
        {
            case "resume": Close(); break;
            case "settings": ShowPage(Page.Settings); break;
            case "keybinds": ShowPage(Page.Keybinds); break;
            case "back": ShowPage(Page.Main); break;
            case "mainmenu": GoToMainMenu(); break;
            case "tutorial": StartTutorial(); break;
            case "language": Loc.Toggle(); break;          // Refresh runs from Loc.Changed
            case "info": InfoSettings.Toggle(); Refresh(); break;
            case "power": PowerSettings.Toggle(); Refresh(); break;
            case "colour": ColourSettings.Toggle(); Refresh(); break;
            case "voice": VoiceSettings.Toggle(); Refresh(); break;
            case "keysmode": keysShowVr = !keysShowVr; Refresh(); break;
        }
    }

    void GoToMainMenu()
    {
        if (!Application.CanStreamedLevelBeLoaded(introScene))
        {
            Debug.LogWarning("PauseMenu: scene '" + introScene + "' is not in the build settings.");
            return;
        }
        leaving = true;
        LaunchSettings.MissionControlMode = false;
        SetLabel(bMainMenu, Loc.T("menu_loading"));
        SceneManager.LoadSceneAsync(introScene);
    }

    // Same as the TUTORIAL button on the intro screen: the tour runs on the intro screen's platform,
    // so go back there and start it as soon as it opens.
    void StartTutorial()
    {
        if (!Application.CanStreamedLevelBeLoaded(introScene))
        {
            Debug.LogWarning("PauseMenu: scene '" + introScene + "' is not in the build settings.");
            return;
        }
        leaving = true;
        LaunchSettings.MissionControlMode = false;
        LaunchSettings.StartTourOnIntro = true;
        SetLabel(bTutorial, Loc.T("menu_loading"));
        SceneManager.LoadSceneAsync(introScene, LoadSceneMode.Single);
    }

    void Refresh()
    {
        if (ui == null) return;
        bool fr = Loc.IsFrench;
        Set(mainTitle, Loc.T("pause_title"));
        Set(mainNote, link != null && link.IsFilePlayback ? Loc.T("pause_note_file") : Loc.T("pause_note_live"));
        Set(mainHint, Loc.T("pause_hint"));
        SetLabel(bResume, Loc.T("pause_resume"));
        SetLabel(bSettings, Loc.T("pause_settings"));
        SetLabel(bKeys, Loc.T("pause_keybinds"));
        SetLabel(bMainMenu, Loc.T("pause_mainmenu"));

        Set(settingsTitle, Loc.T("pause_settings"));
        Set(settingsNote, Loc.T("pause_tutorial_note"));
        Set(settingsHint, Loc.T("pause_hint"));
        SetLabel(bTutorial, Loc.T("menu_tutorial"));
        SetLabel(bLanguage, Loc.T("menu_language"));
        SetLabel(bInfo, Loc.T(InfoSettings.Advanced ? "pause_info_adv" : "pause_info_std"));
        SetLabel(bPower, Loc.T(PowerSettings.Enabled ? "pause_power_on" : "pause_power_off"));
        SetLabel(bColour, Loc.T(ColourSettings.LabelKey));
        SetLabel(bVoice, !VoiceSettings.Supported ? Loc.T("pause_voice_na")
                         : Loc.T(VoiceSettings.Enabled ? "pause_voice_on" : "pause_voice_off"));
        SetLabel(bSettingsBack, Loc.T("menu_back"));

        Set(keysText, keysShowVr ? TutorialController.PageVr(fr) : TutorialController.PageKeyboard(fr));
        SetLabel(bKeysMode, keysShowVr ? Loc.T("pause_show_keyboard") : Loc.T("pause_show_vr"));
        SetLabel(bKeysBack, Loc.T("menu_back"));
    }

    static void Set(TextMeshPro t, string s) { if (t != null) t.text = s; }
    static void SetLabel(MenuButton b, string s) { if (b != null && b.label != null) b.label.text = s; }

    // ---------------------------------------------------------------------------------
    //  Placement: in front of the eyes, carried along with the camera rig
    // ---------------------------------------------------------------------------------

    Camera ViewCamera()
    {
        if (LaunchSettings.MissionControlMode && MissionControl.Instance != null && MissionControl.Instance.playerCamera != null)
            return MissionControl.Instance.playerCamera;          // the room's camera (the simulator's is off)
        if (rig != null && rig.viewCamera != null) return rig.viewCamera;
        return Camera.main;
    }

    void Place()
    {
        Camera cam = ViewCamera();
        if (cam == null) return;
        Transform head = cam.transform;
        Transform space = head.parent;                       // Look Pivot: moves with the rig
        ui.SetParent(space, false);
        float s = space != null ? space.lossyScale.x : 1f;
        ui.localScale = s > 1e-6f ? Vector3.one / s : Vector3.one;
        Vector3 pos; Quaternion rot;
        TargetPose(head, out pos, out rot);
        ui.SetPositionAndRotation(pos, rot);
    }

    // Where the menu wants to be: in front of the eyes, a little below eye level, facing you.
    void TargetPose(Transform head, out Vector3 pos, out Quaternion rot)
    {
        float d = LaunchSettings.MissionControlMode ? Mathf.Min(distance, 2.0f) : distance;   // a bit closer in the room (it's drawn on top of the walls anyway)
        pos = head.position + head.forward * d - head.up * drop;
        rot = Quaternion.LookRotation(head.forward, head.up);
    }

    [Header("Following you")]
    [Tooltip("How quickly the open menu catches up when you walk or turn (higher = snappier).")]
    public float followSpeed = 6f;

    // While open, the menu follows you (smoothly, so small head movements don't shake it): walk and turn
    // freely and it stays in front of you.
    void Follow()
    {
        Camera cam = ViewCamera();
        if (cam == null || ui == null) return;
        Vector3 pos; Quaternion rot;
        TargetPose(cam.transform, out pos, out rot);
        float k = 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime);
        ui.SetPositionAndRotation(Vector3.Lerp(ui.position, pos, k), Quaternion.Slerp(ui.rotation, rot, k));
    }

    // ---------------------------------------------------------------------------------
    //  AR view: the real world behind the menu (PassthroughView)
    // ---------------------------------------------------------------------------------

    void EnterAr()
    {
        ar.Enter(ViewCamera());
        if (!ar.Active) return;
        // the lasers must be on the AR layer to be seen, and the room's pointer must be able to hit it
        MenuPointer own = pointerGo != null ? pointerGo.GetComponent<MenuPointer>() : null;
        if (own != null) { ownLaserLayer = own.LaserLayer; own.SetLaserLayer(PassthroughView.Layer); }
        roomPointer = LaunchSettings.MissionControlMode && MissionControl.Instance != null ? MissionControl.Instance.pointer : null;
        if (roomPointer != null)
        {
            roomPointerMask = roomPointer.raycastMask;
            roomLaserLayer = roomPointer.LaserLayer;
            roomPointer.raycastMask = roomPointerMask | (1 << PassthroughView.Layer);
            roomPointer.SetLaserLayer(PassthroughView.Layer);
        }
    }

    void ExitAr()
    {
        if (!ar.Active) return;
        ar.Exit();
        MenuPointer own = pointerGo != null ? pointerGo.GetComponent<MenuPointer>() : null;
        if (own != null) own.SetLaserLayer(ownLaserLayer);
        if (roomPointer != null)
        {
            roomPointer.raycastMask = roomPointerMask;
            roomPointer.SetLaserLayer(roomLaserLayer);
            roomPointer = null;
        }
    }

    // ---------------------------------------------------------------------------------
    //  Always on top: the menu is drawn over everything (no sinking into the desk, walls or panels)
    // ---------------------------------------------------------------------------------

    Material uiOnTop;
    readonly Dictionary<Material, Material> textOnTop = new Dictionary<Material, Material>();
    const int ZTestAlways = (int)UnityEngine.Rendering.CompareFunction.Always;

    // Give every image and text in the menu a copy of its material that ignores depth. Run while open,
    // because the buttons build their skins when they first show.
    void DrawOnTop()
    {
        if (ui == null) return;
        if (uiOnTop == null)
        {
            uiOnTop = new Material(UnityEngine.UI.Graphic.defaultGraphicMaterial) { name = "Pause Menu UI (on top)" };
            uiOnTop.SetInt("unity_GUIZTestMode", ZTestAlways);
            materials.Add(uiOnTop);
        }
        foreach (UnityEngine.UI.Graphic g in ui.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
            if (!(g is TMP_Text) && g.material == g.defaultMaterial) g.material = uiOnTop;
        foreach (TMP_Text t in ui.GetComponentsInChildren<TMP_Text>(true))
        {
            Material src = t.fontSharedMaterial;
            if (src == null || textOnTop.ContainsValue(src)) continue;
            Material m;
            if (!textOnTop.TryGetValue(src, out m))
            {
                m = new Material(src) { name = src.name + " (on top)" };
                m.SetInt("unity_GUIZTestMode", ZTestAlways);
                if (m.HasProperty("_ZTestMode")) m.SetInt("_ZTestMode", ZTestAlways);
                textOnTop[src] = m;
                materials.Add(m);
            }
            t.fontSharedMaterial = m;
        }
        // the opaque depth quads behind the cards would still be hidden by the room: leave them out
        foreach (MeshRenderer r in ui.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name == "Depth Backing" && r.enabled) r.enabled = false;
    }

    // ---------------------------------------------------------------------------------
    //  Pointer: controller lasers in the headset, the mouse on desktop (MenuPointer)
    // ---------------------------------------------------------------------------------

    // While the menu is open the lasers (ours, or the mission control room's) hit only the menu:
    // panels, the satellite or the room's monitors in front of it no longer catch them first.
    void SetLaserTarget(Transform root)
    {
        if (pointerGo != null)
        {
            MenuPointer own = pointerGo.GetComponent<MenuPointer>();
            if (own != null) own.exclusiveRoot = root;
        }
        if (LaunchSettings.MissionControlMode && MissionControl.Instance != null && MissionControl.Instance.pointer != null)
            MissionControl.Instance.pointer.exclusiveRoot = root;
    }

    void BuildPointer()
    {
        if (LaunchSettings.MissionControlMode) return;       // the room's own pointer clicks the menu there
        Camera cam = ViewCamera();
        if (cam == null) { Debug.LogWarning("PauseMenu: no camera found, the menu can't be clicked."); return; }

        pointerGo = new GameObject("Pause Menu Pointer");
        pointerGo.SetActive(false);                          // so MenuPointer.Awake runs after we fill it in
        pointerGo.transform.SetParent(cam.transform.parent, false);
        Transform left = MakeController("Left", "LeftHand");
        Transform right = MakeController("Right", "RightHand");
        var mp = pointerGo.AddComponent<MenuPointer>();
        mp.viewCamera = cam;
        mp.leftController = left;
        mp.rightController = right;
        mp.followViewRig = true;                             // onboard view: lasers start at your hands, not a head-height away
    }

    Transform MakeController(string name, string hand)
    {
        var go = new GameObject(name + " Controller (pause menu)");
        go.transform.SetParent(pointerGo.transform, false);
        var tpd = go.AddComponent<TrackedPoseDriver>();
        tpd.positionInput = new InputActionProperty(new InputAction(name + " Controller Position", InputActionType.Value,
            "<XRController>{" + hand + "}/devicePosition", expectedControlType: "Vector3"));
        tpd.rotationInput = new InputActionProperty(new InputAction(name + " Controller Rotation", InputActionType.Value,
            "<XRController>{" + hand + "}/deviceRotation", expectedControlType: "Quaternion"));
        return go.transform;
    }

    // ---------------------------------------------------------------------------------
    //  Building the three pages
    // ---------------------------------------------------------------------------------

    const float BtnW = 0.9f, BtnH = 0.15f;

    void BuildUi()
    {
        ui = new GameObject("Pause Menu UI").transform;
        ui.SetParent(transform, false);

        // ---- main page ----
        Transform p = NewPage(Page.Main, new Vector2(1.2f, 1.36f));
        mainTitle = Text(p, "Title", new Vector3(0f, 0.53f, -0.01f), new Vector2(1.0f, 0.18f), 2.2f, TextAlignmentOptions.Center);
        mainTitle.color = titleColor; mainTitle.fontStyle = FontStyles.Bold;
        mainNote = Text(p, "Note", new Vector3(0f, 0.38f, -0.01f), new Vector2(1.0f, 0.07f), 0.6f, TextAlignmentOptions.Center);
        mainNote.color = new Color(0.6f, 0.75f, 0.9f);
        bResume = Button(p, "resume", new Vector3(0f, 0.20f, 0f), BtnW);
        bSettings = Button(p, "settings", new Vector3(0f, 0.01f, 0f), BtnW);
        bKeys = Button(p, "keybinds", new Vector3(0f, -0.18f, 0f), BtnW);
        bMainMenu = Button(p, "mainmenu", new Vector3(0f, -0.37f, 0f), BtnW);
        mainHint = Text(p, "Hint", new Vector3(0f, -0.57f, -0.01f), new Vector2(1.1f, 0.07f), 0.5f, TextAlignmentOptions.Center);
        mainHint.color = new Color(0.6f, 0.75f, 0.9f);

        // ---- settings page ----
        p = NewPage(Page.Settings, new Vector2(1.2f, 1.725f));
        settingsTitle = Text(p, "Title", new Vector3(0f, 0.7125f, -0.01f), new Vector2(1.0f, 0.18f), 2.2f, TextAlignmentOptions.Center);
        settingsTitle.color = titleColor; settingsTitle.fontStyle = FontStyles.Bold;
        bTutorial = Button(p, "tutorial", new Vector3(0f, 0.5425f, 0f), BtnW);
        settingsNote = Text(p, "Tutorial Note", new Vector3(0f, 0.4275f, -0.01f), new Vector2(1.0f, 0.06f), 0.6f, TextAlignmentOptions.Center);
        settingsNote.color = new Color(0.6f, 0.75f, 0.9f);
        bLanguage = Button(p, "language", new Vector3(0f, 0.3025f, 0f), BtnW);
        bInfo = Button(p, "info", new Vector3(0f, 0.1375f, 0f), BtnW);
        bPower = Button(p, "power", new Vector3(0f, -0.0275f, 0f), BtnW);
        bColour = Button(p, "colour", new Vector3(0f, -0.1925f, 0f), BtnW);
        bVoice = Button(p, "voice", new Vector3(0f, -0.3575f, 0f), BtnW);
        bSettingsBack = Button(p, "back", new Vector3(0f, -0.5425f, 0f), BtnW);
        settingsHint = Text(p, "Hint", new Vector3(0f, -0.7525f, -0.01f), new Vector2(1.1f, 0.07f), 0.5f, TextAlignmentOptions.Center);
        settingsHint.color = new Color(0.6f, 0.75f, 0.9f);

        // ---- keybinds page ----
        p = NewPage(Page.Keybinds, new Vector2(2.1f, 1.46f));
        keysText = Text(p, "Keybinds", new Vector3(0f, 0.08f, -0.01f), new Vector2(1.9f, 1.08f), 3f, TextAlignmentOptions.TopLeft);
        keysText.color = Color.white;
        keysText.textWrappingMode = TextWrappingModes.NoWrap;   // one line per row; auto-size makes it fit
        keysText.lineSpacing = 14f;                             // easier to read
        bKeysMode = Button(p, "keysmode", new Vector3(-0.48f, -0.6f, 0f), 0.85f);
        bKeysBack = Button(p, "back", new Vector3(0.48f, -0.6f, 0f), 0.85f);
    }

    Transform NewPage(Page id, Vector2 size)
    {
        var go = new GameObject(id + " Page");
        go.transform.SetParent(ui, false);
        pages[id] = go;
        // the panel itself stops the controllers' lasers (it isn't a button, so nothing happens on click)
        var stop = new GameObject("Laser Stop");
        stop.transform.SetParent(go.transform, false);
        stop.transform.localPosition = new Vector3(0f, 0f, 0.03f);
        stop.AddComponent<BoxCollider>().size = new Vector3(size.x, size.y, 0.02f);
        if (LeanSkin.Available)
            LeanSkin.Card(go.transform, "Card", new Vector3(0f, 0f, 0.03f), size, cardColor, frameColor, 0.06f, true, SortCard, true);   // Lean GUI look
        else
        {
            Quad(go.transform, "Card", new Vector3(0f, 0f, 0.03f), size, Unlit(cardColor));
            Quad(go.transform, "Frame", new Vector3(0f, 0f, 0.035f), size + new Vector2(0.04f, 0.04f), Unlit(frameColor));
        }
        // Solid to the lasers: they stop on the card instead of passing through to the room behind it,
        // and buttons behind the card can't be clicked through it (MenuPointer, MenuBlocker).
        // A trigger, so it never pushes you around; the pointer's raycasts still hit triggers.
        var blocker = new GameObject("Card Collider");
        blocker.transform.SetParent(go.transform, false);
        blocker.transform.localPosition = new Vector3(0f, 0f, 0.03f);
        var box = blocker.AddComponent<BoxCollider>();
        box.size = new Vector3(size.x + 0.04f, size.y + 0.04f, 0.01f);
        box.isTrigger = true;
        blocker.AddComponent<MenuBlocker>();
        return go.transform;
    }

    const int SortText = 20, SortCard = 18;   // buttons draw at 19, between the two

    MenuButton Button(Transform parent, string id, Vector3 pos, float width)
    {
        var go = new GameObject("Button " + id);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;                    // before MenuButton.Awake reads its rest position
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(width, BtnH, 0.04f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(go.transform, false);
        body.transform.localScale = new Vector3(width, BtnH, 0.04f);
        var r = body.GetComponent<MeshRenderer>();
        r.sharedMaterial = Unlit(Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        TextMeshPro label = Text(go.transform, "Label", new Vector3(0f, 0f, -0.025f),
                                 new Vector2(width - 0.06f, BtnH - 0.04f), 0.9f, TextAlignmentOptions.Center);
        label.color = Color.white;
        label.fontStyle = FontStyles.Bold;

        var b = go.AddComponent<MenuButton>();
        b.id = id;
        b.handler = this;
        b.label = label;
        b.body = r;
        b.pressDepth = 0.015f;
        return b;
    }

    void Quad(Transform parent, string name, Vector3 pos, Vector2 size, Material mat)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.localPosition = pos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    Material Unlit(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        materials.Add(m);
        return m;
    }

    static TextMeshPro Text(Transform parent, string name, Vector3 pos, Vector2 size, float maxFont, TextAlignmentOptions align)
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
        t.sortingOrder = SortText;              // on top of everything else in view
        return t;
    }
}
