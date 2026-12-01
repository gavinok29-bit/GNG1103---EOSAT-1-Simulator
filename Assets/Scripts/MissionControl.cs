using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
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
//    power monitor    on the right wall: the POWER panel (POWER DATA setting only; otherwise it says
//                     how to turn it on), with a POWER GRAPH button on its bezel that shows / hides
//                     the power history graph. Added by this script, so older rooms get it too.
//    back wall        a window onto orbit: the whole Earth from far out, the satellite marked, and
//                     its predicted path for the next orbit (OrbitPathView)
//  The floating info panels are only on the side monitors, not on the camera views.
//    left wall        a full-length mirror (MirrorSurface) showing you as an astronaut (PlayerAvatar)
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
    public float windowFov = 75f;
    public float onboardNearClip = 0.9f;    // skip the inside of the satellite's hull

    [Header("Power monitor (right wall)")]
    public bool powerMonitor = true;
    public float powerMonitorZ = 0.9f;      // along the right wall: beside the desk, clear of the racks
    public float powerScreenWidth = 1.7f;
    public Color graphButtonColor = new Color(0.55f, 0.30f, 0.10f, 1f);
    public Color graphButtonHover = new Color(1.00f, 0.55f, 0.25f, 1f);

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
    readonly Camera[] panelCams = new Camera[5];
    readonly Renderer[] panelScreens = new Renderer[5];
    Renderer powerScreen;
    TextMeshPro powerTitle, powerOffText;
    MenuButton graphButton;
    readonly List<Object> owned = new List<Object>();
    readonly bool[] ignoredBefore = new bool[32];

    // ---------------------------------------------------------------------------------

    void Awake()
    {
        Instance = this;
        LaunchSettings.MissionControlMode = true;
        DimCrates();
        RemoveWindowBars();
        AddSettingsButton();
        AddSolidColliders();
        BuildPowerMonitor();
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

    // ---- mirror and avatar ---------------------------------------------------------

    [Header("Mirror (left wall)")]
    public bool mirror = true;
    public Vector3 mirrorCentre = new Vector3(-5.05f, 1.25f, -2.4f);
    public Vector2 mirrorSize = new Vector2(1.2f, 2.0f);
    [Tooltip("Your body in the mirror (a rigged astronaut). Empty = a simple astronaut made of primitives. " +
             "Tools > EOSAT-1 > Decorate Mission Control sets the Low-Poly Sci-Fi Pack's astronaut.")]
    public GameObject avatarPrefab;

    void BuildMirror()
    {
        if (!mirror || playerCamera == null) return;
        int avatarBit = 1 << PlayerAvatar.AvatarLayer;

        // the room's lights also light the avatar (they only light the room's layer)
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
                if ((l.cullingMask & (1 << Layer)) != 0) l.cullingMask |= avatarBit;

        Transform origin = pointer != null ? pointer.transform : playerCamera.transform.root;
        Transform left = pointer != null ? pointer.leftController : null;
        Transform right = pointer != null ? pointer.rightController : null;
        PlayerAvatar avatar = PlayerAvatar.Create(playerCamera.transform, left, right, origin, avatarPrefab);
        owned.Add(avatar.gameObject);

        Vector3 facing = Vector3.right;                                   // into the room from the left wall
        // the kit's wall panels are thick: find their real surface (they got solid boxes in Awake)
        Vector3 centre = mirrorCentre;
        RaycastHit wallHit;
        Vector3 from = new Vector3(0f, centre.y, centre.z);
        if (Physics.Raycast(from, -facing, out wallHit, 10f, 1 << Layer, QueryTriggerInteraction.Ignore))
            centre.x = wallHit.point.x + 0.09f;                           // just in front of it (the frame is 6 cm deep)
        MirrorSurface m = MirrorSurface.Create(null, centre, facing, mirrorSize, playerCamera,
                                               (1 << Layer) | avatarBit, Layer);
        owned.Add(m.gameObject);

        // a dark frame behind the glass, down to the floor, solid so you can't walk into it
        GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Mirror Frame";
        frame.layer = Layer;
        frame.transform.SetParent(m.transform, false);
        float bottom = centre.y - mirrorSize.y * 0.5f - 0.1f;
        float h = mirrorSize.y + 0.2f + bottom;                           // to the floor
        frame.transform.localPosition = new Vector3(0f, (bottom > 0f ? -bottom * 0.5f : 0f), 0.04f);
        frame.transform.localScale = new Vector3(mirrorSize.x + 0.12f, h, 0.06f);
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var fm = new Material(sh != null ? sh : Shader.Find("Standard"));
        fm.SetColor("_BaseColor", new Color(0.10f, 0.12f, 0.16f)); fm.color = new Color(0.10f, 0.12f, 0.16f);
        fm.SetFloat("_Metallic", 0.6f); fm.SetFloat("_Smoothness", 0.5f);
        frame.GetComponent<MeshRenderer>().sharedMaterial = fm;
        owned.Add(fm);
        // glow strip on top, like the monitors
        GameObject glow = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(glow.GetComponent<Collider>());
        glow.name = "Mirror Glow";
        glow.layer = Layer;
        glow.transform.SetParent(m.transform, false);
        glow.transform.localPosition = new Vector3(0f, mirrorSize.y * 0.5f + 0.06f, 0f);
        glow.transform.localScale = new Vector3(mirrorSize.x + 0.12f, 0.025f, 0.05f);
        var gm = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        gm.SetColor("_BaseColor", new Color(0.3f, 0.85f, 1f)); gm.color = new Color(0.3f, 0.85f, 1f);
        glow.GetComponent<MeshRenderer>().sharedMaterial = gm;
        owned.Add(gm);
    }

    // The window onto orbit is one seamless view: rooms built before take out its two dividing bars.
    void RemoveWindowBars()
    {
        if (windowScreen == null || windowScreen.transform.parent == null) return;
        foreach (Transform t in windowScreen.transform.parent.GetComponentsInChildren<Transform>(true))
            if (t.name == "Bar") t.gameObject.SetActive(false);
    }

    // The sci-fi kit's crates glow green: each has a green point light, glowing side-light strips
    // (Light_SideLight_*) and an emission map on its material. Switch all of that off, on the crates only
    // (their materials are shared with other kit pieces, so the crates get their own copies).
    void DimCrates()
    {
        var copies = new Dictionary<Material, Material>();
        var stripCopies = new Dictionary<Material, Material>();
        Color unlitStrip = new Color(0.12f, 0.14f, 0.16f, 1f);            // a dark, switched-off strip
        int crates = 0, lights = 0;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Crate_") || (t.parent != null && t.parent.name.StartsWith("Crate_"))) continue;
                crates++;
                foreach (Light l in t.GetComponentsInChildren<Light>(true)) { l.enabled = false; lights++; }
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                {
                    bool strip = r.name.Contains("Light");                  // the glowing strips
                    var cache = strip ? stripCopies : copies;
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material src = mats[i];
                        if (src == null) continue;
                        Material m;
                        if (!cache.TryGetValue(src, out m))
                        {
                            m = new Material(src) { name = src.name + " (no glow)" };
                            m.DisableKeyword("_EMISSION");
                            foreach (string p in new[] { "_EmissionColor", "_EmissionColorUI" })
                                if (m.HasProperty(p)) m.SetColor(p, Color.black);
                            if (strip)
                                foreach (string p in new[] { "_BaseColor", "_Color", "_TintColor" })
                                    if (m.HasProperty(p)) m.SetColor(p, unlitStrip);
                            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                            cache[src] = m;
                            owned.Add(m);
                        }
                        mats[i] = m;
                    }
                    r.sharedMaterials = mats;
                }
            }
        if (crates > 0) Debug.Log("MissionControl: switched off the glow on " + crates + " crates (" + lights + " lights).");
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

    // ---- power monitor (right wall) --------------------------------------------------

    // Built here rather than by the scene builder, so rooms built before it get it too. Built in Awake,
    // before the desk buttons' Start, so the copied button gets its Lean GUI skin at its new size.
    void BuildPowerMonitor()
    {
        if (!powerMonitor) return;
        Transform right = rightTopScreen != null ? rightTopScreen.transform.parent : null;
        Material frameMat = PartMaterial(right, "Frame"), glowMat = PartMaterial(right, "Glow"),
                 standMat = PartMaterial(right, "Stand");

        // Against the right wall's surface (the sci-fi kit's wall panels are thick).
        float x = 6f - 0.45f;
        Physics.SyncTransforms();
        RaycastHit hit;
        if (Physics.Raycast(new Vector3(0f, 1.8f, powerMonitorZ), Vector3.right, out hit, 10f, 1 << Layer, QueryTriggerInteraction.Ignore))
            x = hit.point.x - 0.13f;

        var mon = new GameObject("Power Monitor").transform;
        mon.gameObject.layer = Layer;
        mon.SetPositionAndRotation(new Vector3(x, 0f, powerMonitorZ), Quaternion.Euler(0f, 90f, 0f));   // faces into the room
        owned.Add(mon.gameObject);

        float w = powerScreenWidth, h = w * 700f / 660f;     // the power panel's shape
        const float bottomY = 1.0f, frameBottom = 0.58f;
        float topY = bottomY + h, frameTop = topY + 0.1f;
        RoomBox(mon, "Stand", new Vector3(0f, frameBottom / 2f, 0.1f), new Vector3(0.25f, frameBottom, 0.25f), standMat, true);
        RoomBox(mon, "Frame", new Vector3(0f, (frameTop + frameBottom) / 2f, 0.06f), new Vector3(w + 0.16f, frameTop - frameBottom, 0.1f), frameMat, true);
        RoomBox(mon, "Glow", new Vector3(0f, frameTop + 0.02f, 0.04f), new Vector3(w + 0.16f, 0.03f, 0.06f), glowMat, false);

        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Screen Power";
        q.layer = Layer;
        q.transform.SetParent(mon, false);
        q.transform.localPosition = new Vector3(0f, bottomY + h / 2f, -0.01f);
        q.transform.localScale = new Vector3(w, h, 1f);
        powerScreen = q.GetComponent<Renderer>();
        powerScreen.shadowCastingMode = ShadowCastingMode.Off;
        powerScreen.receiveShadows = false;
        var off = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        off.SetColor("_BaseColor", new Color(0.01f, 0.02f, 0.04f)); off.color = new Color(0.01f, 0.02f, 0.04f);
        powerScreen.sharedMaterial = off;
        owned.Add(off);

        powerTitle = RoomText(mon, "Power Title", new Vector3(0f, frameTop + 0.2f, -0.01f), new Vector2(w + 0.2f, 0.24f), 2.4f);
        powerOffText = RoomText(mon, "Power Off Note", new Vector3(0f, bottomY + h / 2f, -0.02f), new Vector2(w - 0.3f, h - 0.5f), 1.5f);
        powerOffText.textWrappingMode = TextWrappingModes.Normal;
        powerOffText.color = new Color(0.75f, 0.85f, 1f);

        graphButton = CopyDeskButton("powergraph", mon, new Vector3(0f, (bottomY + frameBottom) / 2f, -0.04f), 1.0f);
        if (graphButton != null)
        {
            var list = new List<TextMeshPro>();
            if (buttonLabels != null) list.AddRange(buttonLabels);
            if (graphButton.label != null) list.Add(graphButton.label);
            buttonLabels = list.ToArray();
        }
    }

    static Material PartMaterial(Transform monitor, string part)
    {
        Transform t = monitor != null ? monitor.Find(part) : null;
        Renderer r = t != null ? t.GetComponent<Renderer>() : null;
        if (r != null && r.sharedMaterial != null) return r.sharedMaterial;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh != null ? sh : Shader.Find("Standard"));
        Color c = part == "Glow" ? new Color(0.3f, 0.85f, 1f) : new Color(0.10f, 0.12f, 0.16f);
        m.SetColor("_BaseColor", c); m.color = c;
        return m;
    }

    static void RoomBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool solid)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        b.layer = Layer;
        b.transform.SetParent(parent, false);
        b.transform.localPosition = pos;
        b.transform.localScale = scale;
        b.GetComponent<Renderer>().sharedMaterial = mat;
        if (!solid) Destroy(b.GetComponent<Collider>());
    }

    TextMeshPro RoomText(Transform parent, string name, Vector3 pos, Vector2 size, float fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = Layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        if (title != null) { t.font = title.font; t.fontSharedMaterial = title.fontSharedMaterial; }
        t.rectTransform.sizeDelta = size;
        t.alignment = TextAlignmentOptions.Center;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.3f;
        t.fontSizeMax = fontSize;
        t.fontSize = fontSize;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.color = new Color(0.85f, 0.92f, 1f);
        return t;
    }

    // A copy of a desk button (same look and click behaviour) on another part of the room.
    MenuButton CopyDeskButton(string id, Transform parent, Vector3 localPos, float width)
    {
        MenuButton src = null;
        foreach (MenuButton b in FindObjectsByType<MenuButton>(FindObjectsInactive.Include))
        {
            if (b.gameObject.scene != gameObject.scene || b.id.StartsWith("cam")) continue;
            if (b.id == "pause" || src == null) src = b;
        }
        if (src == null) return null;

        GameObject s = src.gameObject;
        bool wasActive = s.activeSelf;
        s.SetActive(false);                            // the copy wakes up after it's been resized and moved
        GameObject go = Instantiate(s, parent, false);
        s.SetActive(wasActive);
        go.name = "Button " + id;
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        MenuButton mb = go.GetComponent<MenuButton>();
        mb.id = id;
        mb.handler = this;
        mb.baseColor = graphButtonColor;
        mb.hoverColor = graphButtonHover;
        BoxCollider col = go.GetComponent<BoxCollider>();
        float ws = col != null && col.size.x > 1e-4f ? width / col.size.x : 1f;
        if (col != null) col.size = Vector3.Scale(col.size, new Vector3(ws, 1f, 1f));
        if (mb.body != null && mb.body.transform != go.transform)
            mb.body.transform.localScale = Vector3.Scale(mb.body.transform.localScale, new Vector3(ws, 1f, 1f));
        if (mb.label != null)
        {
            mb.label.name = "Label " + id;
            var size = mb.label.rectTransform.sizeDelta;
            mb.label.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.1f, size.x * ws), size.y);
        }
        go.SetActive(true);
        return mb;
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

    void OnEnable()
    {
        Loc.Changed += RefreshText;
        PowerSettings.Changed += RefreshText;
        PowerFeed.GraphChanged += RefreshText;
    }

    void OnDisable()
    {
        Loc.Changed -= RefreshText;
        PowerSettings.Changed -= RefreshText;
        PowerFeed.GraphChanged -= RefreshText;
    }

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
        MainMenu.StandOut(hintText);
        if (hintText != null)
        {
            hintText.textWrappingMode = TMPro.TextWrappingModes.NoWrap;   // one line, shrunk to fit the strip
            hintText.enableAutoSizing = true;
            hintText.fontSizeMin = 0.05f;
        }
        BuildMirror();
        RefreshText();
        AddBubbles();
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

    // What each monitor shows. The floating info panels are on the side monitors, so no camera view
    // shows them (on the free camera they'd only cover the satellite); the Earth arrow is left out
    // where the simulator hides it too. The window's orbit path and satellite marker are only in the window.
    static int MaskFor(VRViewRig.View v)
    {
        int m = ~((1 << Layer) | (1 << 5) | (1 << PlayerAvatar.AvatarLayer) | (1 << OrbitPathView.Layer) | (1 << PassthroughView.Layer));   // never the room, your avatar or the pause menu's AR view
        switch (v)
        {
            case VRViewRig.View.Orbit: return m & ~(1 << OverlayLayer);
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
        panelScreens[4] = powerScreen;       // POWER (right wall, POWER DATA setting)
        for (int i = 0; i < panelScreens.Length; i++)
        {
            Renderer screen = panelScreens[i];
            if (screen == null) continue;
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
        windowCam.nearClipPlane = 5f;                 // it stands ~1000 units out: keeps the Earth's depth precise
        AssignTexture(windowScreen, windowCam.targetTexture);
        // the whole Earth from far out, with the satellite marked and its predicted orbit drawn
        orbitView = OrbitPathView.Create(transform, link, windowCam);
        owned.Add(orbitView.gameObject);
    }

    OrbitPathView orbitView;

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
        c.cullingMask = ~((1 << Layer) | (1 << 5) | (1 << PlayerAvatar.AvatarLayer) | (1 << PassthroughView.Layer));   // not the room, not head-locked UI, not your avatar, not the pause menu in its AR view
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

    // Far out in space, looking at the whole Earth with the satellite and its orbit in view (OrbitPathView).
    void PlaceWindow()
    {
        if (orbitView != null) orbitView.PlaceCamera();
    }

    // Called after the info panels have turned (MissionControlPanels runs later in the frame).
    internal void PlacePanelCameras()
    {
        if (!ready || panels == null) return;
        for (int i = 0; i < panelCams.Length; i++)
        {
            Camera c = panelCams[i];
            var rt = panels.GetPanelRect(i);
            if (c == null || rt == null) continue;
            // The power monitor with POWER DATA off: film nothing (a plain dark screen behind the note),
            // not whatever panel happens to sit where the hidden power panel is.
            int mask = i == 4 && !PowerFeed.Active ? 0 : 1 << OverlayLayer;
            if (c.cullingMask != mask) c.cullingMask = mask;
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
            case "powergraph": PowerFeed.ToggleGraph(); RefreshText(); break;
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

        // power monitor: the panel itself with POWER DATA on, otherwise a note saying how to get it
        bool power = PowerFeed.Active;
        Set(powerTitle, Loc.T("mc_power_title"));
        if (powerOffText != null)
        {
            if (powerOffText.gameObject.activeSelf == power) powerOffText.gameObject.SetActive(!power);
            powerOffText.text = Loc.T("mc_power_off");
        }
        if (graphButton != null && graphButton.gameObject.activeSelf != power) graphButton.gameObject.SetActive(power);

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
                    case "Label powergraph": t.text = Loc.T(PowerFeed.ShowGraph ? "mc_graph_hide" : "mc_graph_show"); break;
                }
            }
        UpdateBubbles();
    }

    void SetStatus(string s) { Set(statusText, s); }
    static void Set(TextMeshPro t, string s) { if (t != null) t.text = s; }

    // ---- label bubbles --------------------------------------------------------------
    //
    // A small "bubble" behind the room's labels: the title, the big screen's camera label, VIEW FROM ORBIT,
    // POWER and the camera-pick hint, in the sci-fi pack's bracket frame (Button-1; a Lean GUI pill if it's
    // missing); and a small sci-fi panel behind the power monitor's "power data is off" note. Each is a child of its text, so it moves and hides with
    // it, and is resized to the text whenever the text changes (RefreshText).

    class Bubble
    {
        public TextMeshPro text;
        public RectTransform card;
        public bool sciFi;
        public string lastText;
    }

    readonly List<Bubble> bubbles = new List<Bubble>();
    static readonly Color BubbleFill = new Color(0.03f, 0.06f, 0.11f, 0.85f);
    static readonly Color BubbleEdge = new Color(0.30f, 0.85f, 1.00f, 0.90f);
    static readonly Color PowerNoteFill = new Color(0.03f, 0.06f, 0.11f, 0.95f);
    static readonly Color PowerNoteEdge = new Color(1.00f, 0.55f, 0.25f, 0.95f);   // the power panel's colour
    const float BubblePadX = 0.09f, BubblePadY = 0.04f;           // room for the frame's corner brackets

    void AddBubbles()
    {
        if (!LeanSkin.Available) return;
        foreach (TextMeshPro t in new[] { title, mainLabel, windowLabel, powerTitle, pickHint }) AddBubble(t, false);
        AddBubble(powerOffText, true);
        UpdateBubbles();
    }

    void AddBubble(TextMeshPro t, bool sciFi)
    {
        if (t == null) return;
        bubbles.Add(new Bubble { text = t, sciFi = sciFi });   // the card is made by UpdateBubbles once there is text
    }

    RectTransform MakeBubbleCard(TextMeshPro t, bool sciFi, Vector2 size)
    {
        float scale = Mathf.Max(1e-4f, Mathf.Abs(t.transform.localScale.x));
        if (!sciFi && LeanSkin.LabelFrames)
        {
            // the sci-fi pack's bracket frame (Button-1) around a dark fill
            RectTransform lc = LeanSkin.LabelCard(t.transform, t.name + " Bubble", Vector3.zero, size,
                                                  BubbleFill, BubbleEdge, t.sortingOrder - 1);
            lc.localScale = Vector3.one / (LeanSkin.PixelsPerMetre * scale);
            return lc;
        }
        Image fill = LeanSkin.Card(t.transform, t.name + " Bubble", Vector3.zero, size,
                                   sciFi ? PowerNoteFill : BubbleFill, sciFi ? PowerNoteEdge : BubbleEdge,
                                   size.y * 0.5f, !sciFi, t.sortingOrder - 1, false, sciFi);   // pill: corners half its height
        if (fill == null) return null;
        var card = (RectTransform)fill.transform.parent;
        card.localScale = Vector3.one / (LeanSkin.PixelsPerMetre * scale);   // metres, whatever the text's scale
        return card;
    }

    // The text's own extent (metres, in its parent's units) plus a margin.
    static Vector2 BubbleSize(TextMeshPro t, bool sciFi)
    {
        t.ForceMeshUpdate();
        Bounds b = t.textBounds;
        float s = Mathf.Abs(t.transform.localScale.x);
        if (string.IsNullOrEmpty(t.text) || b.size.x <= 1e-4f) return Vector2.zero;
        float px = sciFi ? BubblePadX * 1.5f : BubblePadX, py = sciFi ? BubblePadY * 2f : BubblePadY;
        return new Vector2(b.size.x * s + 2f * px, b.size.y * s + 2f * py);
    }

    void UpdateBubbles()
    {
        foreach (Bubble bb in bubbles)
        {
            if (bb.text == null || !bb.text.gameObject.activeInHierarchy) continue;   // hidden texts keep their bubble as is
            if (bb.card != null && bb.text.text == bb.lastText && bb.card.gameObject.activeSelf) continue;
            bb.lastText = bb.text.text;
            Vector2 size = BubbleSize(bb.text, bb.sciFi);
            bool show = size.x > 0f;
            if (!show) { if (bb.card != null) bb.card.gameObject.SetActive(false); continue; }
            if (bb.card == null)
            {
                bb.card = MakeBubbleCard(bb.text, bb.sciFi, size);
                if (bb.card == null) continue;
            }
            else if (bb.sciFi)
            {
                // the sci-fi frame is laid out for its size when made: make it again for new text
                Destroy(bb.card.gameObject);
                bb.card = MakeBubbleCard(bb.text, true, size);
                if (bb.card == null) continue;
            }
            if (!bb.card.gameObject.activeSelf) bb.card.gameObject.SetActive(true);
            float scale = Mathf.Max(1e-4f, Mathf.Abs(bb.text.transform.localScale.x));
            Bounds b = bb.text.textBounds;
            if (!bb.sciFi) bb.card.sizeDelta = size * LeanSkin.PixelsPerMetre;
            // centred on the text, just behind it (the text faces -Z)
            bb.card.localPosition = new Vector3(b.center.x, b.center.y, 0.006f / scale);
        }
    }
}
