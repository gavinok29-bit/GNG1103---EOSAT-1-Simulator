#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// =====================================================================================
//  Tools > EOSAT-1 > Build Mission Control Scene
//
//  Makes Assets/MissionControl.unity, a mission control room built from the same sci-fi kit
//  as the intro screen's floor (floor tiles, roof, walls, columns):
//
//    * front: one big monitor with the chosen camera and all five cameras under it (clickable)
//    * left / right: monitors with the four info panels (position, timing / events, ground track)
//    * behind you: a window onto orbit (the satellite, the Earth and the Sun)
//    * a desk with ENTER SIMULATION, MAIN MENU and pause / speed / skip buttons
//    * the player: a copy of the intro screen's XR Origin (walk, turn, point and click)
//    * textures and details (MissionControlDecor); a mirror and your avatar are added at runtime
//
//  It also adds a MISSION CONTROL VIEW button to the intro screen's menu, names layer 30
//  "Mission Control" and puts the new scene in Build Settings. The room works through the
//  MissionControl component (see MissionControl.cs).
//
//  Run it again any time: it rebuilds the MissionControl scene from scratch.
//  Your open scene is reopened afterwards; save it first (the tool stops if it isn't saved).
// =====================================================================================

public static class MissionControlBuilder
{
    const string ScenePath = "Assets/MissionControl.unity";
    const string IntroPath = "Assets/StartingScreen.unity";
    const string SimPath = "Assets/Scenes/SampleScene.unity";
    const int Layer = MissionControl.Layer;

    const float HalfX = 6f, HalfZ = 6f, Height = 4.6f;

    [MenuItem("Tools/EOSAT-1/Build Mission Control Scene")]
    public static void BuildMenuItem()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("EOSAT-1 Mission Control", result, "OK");
    }

    /// <summary>Builds the scene and returns a report (also callable from scripts).</summary>
    public static string Build()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                return "Save your open scene first (" + SceneManager.GetSceneAt(i).name + " has unsaved changes), then run this again.";
        if (!File.Exists(IntroPath)) return "Can't find " + IntroPath + ".";

        SceneSetup[] before = EditorSceneManager.GetSceneManagerSetup();
        var notes = new List<string>();
        NameLayer(notes);

        // ---- intro screen: copy its player, add the menu button ----
        Scene intro = EditorSceneManager.OpenScene(IntroPath, OpenSceneMode.Single);
        MainMenu menu = Object.FindAnyObjectByType<MainMenu>();
        if (menu != null)
        {
            AddMissionControlButton(menu, IntroScreenBuilder.MakeMaterials());
            EditorSceneManager.MarkSceneDirty(intro);
            EditorSceneManager.SaveScene(intro);
            notes.Add("Intro screen: MISSION CONTROL VIEW button added under START.");
        }
        else notes.Add("Intro screen: no MainMenu found, so no MISSION CONTROL VIEW button was added.");
        XROrigin introOrigin = Object.FindAnyObjectByType<XROrigin>();

        // ---- the new scene ----
        Scene mc = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(mc);
        GameObject player = null;
        if (introOrigin != null)
        {
            player = Object.Instantiate(introOrigin.gameObject);
            player.name = "EOSAT MC - Player (XR Origin)";
            SceneManager.MoveGameObjectToScene(player, mc);
        }
        EditorSceneManager.CloseScene(intro, true);

        IntroScreenBuilder.Mats m = IntroScreenBuilder.MakeMaterials();
        Material screenOff = IntroScreenBuilder.Lit("MissionControlScreenOff", new Color(0.02f, 0.03f, 0.05f), 0f, 0.9f, null, new Color(0.01f, 0.02f, 0.04f));
        Material wallMat = IntroScreenBuilder.Lit("MissionControlWall", new Color(0.13f, 0.15f, 0.19f), 0.3f, 0.4f);

        var root = new GameObject("EOSAT MC - Room").transform;
        BuildShell(root, wallMat, m, notes);
        BuildKitRoom(root, notes);
        BuildLights(root);

        var mcGo = new GameObject("EOSAT MC - Mission Control");
        var ctrl = mcGo.AddComponent<MissionControl>();
        var labels = new List<TextMeshPro>();
        BuildCentreMonitor(root, m, screenOff, ctrl);
        BuildSideMonitors(root, m, screenOff, ctrl);
        BuildWindow(root, m, screenOff, ctrl);
        BuildDesk(root, m, ctrl, labels);
        MissionControlDecor.Apply(root, notes);                    // kit textures, racks, crates, pipes
        ctrl.buttonLabels = labels.ToArray();

        SetUpPlayer(player, ctrl, notes);

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.16f, 0.18f, 0.22f);

        foreach (GameObject go in mc.GetRootGameObjects()) SetLayer(go.transform, Layer);

        EditorSceneManager.SaveScene(mc, ScenePath);
        AddToBuild(notes);

        EditorSceneManager.RestoreSceneManagerSetup(before.Length > 0 ? before : new[] { new SceneSetup { path = ScenePath, isActive = true, isLoaded = true } });
        return "Mission control built in " + ScenePath + ".\n\n" + string.Join("\n", notes) +
               "\n\nOpen the intro screen and press MISSION CONTROL VIEW, or open MissionControl and press Play.";
    }

    // ---------------------------------------------------------------------------------
    //  Intro screen menu button (also used by IntroScreenBuilder when it rebuilds the menu)
    // ---------------------------------------------------------------------------------

    internal static void AddMissionControlButton(MainMenu menu, IntroScreenBuilder.Mats m)
    {
        if (menu == null || menu.startButton == null) return;
        Transform panel = menu.startButton.transform.parent;
        if (menu.missionControlButton == null)
        {
            menu.missionControlButton = IntroScreenBuilder.Button(panel, m, "missioncontrol", Vector3.zero, new Vector2(2.2f, 0.3f),
                                                                  new Color(0.45f, 0.25f, 0.08f), new Color(0.95f, 0.60f, 0.20f));
            menu.missionControlButton.label.text = "MISSION CONTROL VIEW";
        }
        // Five buttons now share the console: START stays big, the rest are a little slimmer.
        SetButton(menu.startButton, new Vector3(0f, 2.05f, 0f), new Vector2(2.2f, 0.40f));
        SetButton(menu.missionControlButton, new Vector3(0f, 1.63f, 0f), new Vector2(2.2f, 0.30f));
        SetButton(menu.sourceButton, new Vector3(0f, 1.27f, 0f), new Vector2(2.2f, 0.30f));
        SetButton(menu.tutorialButton, new Vector3(0f, 0.93f, 0f), new Vector2(2.2f, 0.30f));
        SetButton(menu.languageButton, new Vector3(0f, 0.59f, 0f), new Vector2(2.2f, 0.30f));
        if (menu.sourceInfo != null)
        {
            menu.sourceInfo.transform.localPosition = new Vector3(0f, 0.33f, 0.02f);
            menu.sourceInfo.rectTransform.sizeDelta = new Vector2(2.4f, 0.18f);
        }
        EditorUtility.SetDirty(menu);
    }

    static void SetButton(MenuButton b, Vector3 pos, Vector2 size)
    {
        if (b == null) return;
        b.transform.localPosition = pos;
        var col = b.GetComponent<BoxCollider>();
        if (col != null) col.size = new Vector3(size.x, size.y, 0.06f);
        if (b.body != null) b.body.transform.localScale = new Vector3(size.x, size.y, 0.06f);
        if (b.label != null) b.label.rectTransform.sizeDelta = new Vector2(size.x - 0.2f, size.y - 0.08f);
        EditorUtility.SetDirty(b);
        EditorUtility.SetDirty(b.transform);
    }

    // ---------------------------------------------------------------------------------
    //  Room
    // ---------------------------------------------------------------------------------

    // A plain, closed box (with colliders) so the room is sealed whatever the kit pieces look like.
    static void BuildShell(Transform root, Material wall, IntroScreenBuilder.Mats m, List<string> notes)
    {
        var shell = new GameObject("Shell").transform;
        shell.SetParent(root, false);
        const float t = 0.2f;
        // a deep floor, so nothing can slip through it
        Box(shell, "Floor", new Vector3(0f, -1.5f, 0f), new Vector3(2 * HalfX + 2 * t, 3f, 2 * HalfZ + 2 * t), m.dark, true);
        Box(shell, "Ceiling", new Vector3(0f, Height + t / 2f, 0f), new Vector3(2 * HalfX + 2 * t, t, 2 * HalfZ + 2 * t), wall, false);
        Box(shell, "Wall Front", new Vector3(0f, Height / 2f, HalfZ + t / 2f), new Vector3(2 * HalfX, Height, t), wall, true);
        Box(shell, "Wall Back", new Vector3(0f, Height / 2f, -HalfZ - t / 2f), new Vector3(2 * HalfX, Height, t), wall, true);
        Box(shell, "Wall Left", new Vector3(-HalfX - t / 2f, Height / 2f, 0f), new Vector3(t, Height, 2 * HalfZ), wall, true);
        Box(shell, "Wall Right", new Vector3(HalfX + t / 2f, Height / 2f, 0f), new Vector3(t, Height, 2 * HalfZ), wall, true);
        // glowing strips along the top and bottom of the walls
        foreach (float y in new[] { 0.08f, Height - 0.12f })
        {
            Box(shell, "Glow", new Vector3(0f, y, HalfZ - 0.03f), new Vector3(2 * HalfX, 0.04f, 0.04f), m.glow, false);
            Box(shell, "Glow", new Vector3(0f, y, -HalfZ + 0.03f), new Vector3(2 * HalfX, 0.04f, 0.04f), m.glow, false);
            Box(shell, "Glow", new Vector3(-HalfX + 0.03f, y, 0f), new Vector3(0.04f, 0.04f, 2 * HalfZ), m.glow, false);
            Box(shell, "Glow", new Vector3(HalfX - 0.03f, y, 0f), new Vector3(0.04f, 0.04f, 2 * HalfZ), m.glow, false);
        }
    }

    // The sci-fi kit's floor tiles (as on the intro screen's deck), roof tiles, side walls and columns.
    static void BuildKitRoom(Transform root, List<string> notes)
    {
        var kit = new GameObject("Sci-fi Kit").transform;
        kit.SetParent(root, false);
        GameObject floorA = IntroScreenBuilder.Kit("Floor_Squared_01_6x6"), floorB = IntroScreenBuilder.Kit("Floor_Squared_02_6x6");
        GameObject roof = IntroScreenBuilder.Kit("Roof_Squared_01_6x6");
        int pieces = 0;
        for (int ix = 0; ix < 3; ix++)
            for (int iz = 0; iz < 3; iz++)
            {
                Vector3 c = new Vector3(-4f + 4f * ix, 0f, -4f + 4f * iz);
                if (floorA != null)
                {
                    GameObject tile = ((ix + iz) % 2 == 0 || floorB == null) ? floorA : floorB;
                    GameObject f = IntroScreenBuilder.Place(tile, kit, c, 0f, null, 4f);
                    IntroScreenBuilder.AlignTop(f, 0.005f);
                    StripColliders(f);
                    pieces++;
                }
                if (roof != null)
                {
                    GameObject r = IntroScreenBuilder.Place(roof, kit, c, 0f, null, 4f);
                    IntroScreenBuilder.AlignTop(r, Height);
                    StripColliders(r);
                    pieces++;
                }
            }

        // side walls: kit wall panels standing against the left and right walls
        GameObject wall = IntroScreenBuilder.Kit("Wall_Simple_01_Long");
        if (wall != null)
        {
            for (int i = 0; i < 3; i++)
            {
                float z = -4f + 4f * i;
                pieces += WallPanel(wall, kit, new Vector3(-HalfX + 0.02f, 0f, z), 90f) ? 1 : 0;
                pieces += WallPanel(wall, kit, new Vector3(HalfX - 0.02f, 0f, z), -90f) ? 1 : 0;
            }
        }
        GameObject column = IntroScreenBuilder.Kit("Column_01_Big");
        if (column != null)
            foreach (Vector3 c in new[] { new Vector3(-HalfX + 0.4f, 0f, -HalfZ + 0.4f), new Vector3(HalfX - 0.4f, 0f, -HalfZ + 0.4f),
                                          new Vector3(-HalfX + 0.4f, 0f, HalfZ - 0.4f), new Vector3(HalfX - 0.4f, 0f, HalfZ - 0.4f) })
            {
                GameObject col = IntroScreenBuilder.Place(column, kit, c, 0f, Height, null);
                StripColliders(col);
                pieces++;
            }
        notes.Add(pieces > 0 ? "Room: " + pieces + " sci-fi kit pieces (floor, roof, walls, columns) inside a sealed shell."
                             : "Room: sci-fi kit not found, plain walls only.");
    }

    // Stand a kit wall piece with its back to the room's wall: 4 m wide, full height.
    static bool WallPanel(GameObject prefab, Transform parent, Vector3 basePos, float yaw)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Bounds b0 = IntroScreenBuilder.WorldBounds(go);
        bool longIsX = b0.size.x >= b0.size.z;
        go.transform.rotation = Quaternion.Euler(0f, yaw + (longIsX ? 0f : 90f), 0f) * go.transform.rotation;
        Bounds b = IntroScreenBuilder.WorldBounds(go);
        float len = Mathf.Max(b.size.x, b.size.z);
        Vector3 s = go.transform.localScale;
        float kLen = 4f / Mathf.Max(1e-3f, len), kH = Height / Mathf.Max(1e-3f, b.size.y);
        go.transform.localScale = new Vector3(s.x * kLen, s.y * kH, s.z * kLen);
        b = IntroScreenBuilder.WorldBounds(go);
        // keep it inside the room: its outer face on the wall
        float inward = basePos.x < 0f ? 1f : -1f;
        float depth = b.size.x;
        Vector3 target = new Vector3(basePos.x + inward * depth / 2f, 0f, basePos.z);
        go.transform.position += new Vector3(target.x - b.center.x, -b.min.y, target.z - b.center.z);
        StripColliders(go);
        return true;
    }

    static void BuildLights(Transform root)
    {
        var lights = new GameObject("Lights").transform;
        lights.SetParent(root, false);
        foreach (Vector3 p in new[] { new Vector3(-3f, Height - 0.5f, -3f), new Vector3(3f, Height - 0.5f, -3f),
                                      new Vector3(-3f, Height - 0.5f, 3f), new Vector3(3f, Height - 0.5f, 3f),
                                      new Vector3(0f, Height - 0.5f, 0f) })
        {
            var go = new GameObject("Room Light");
            go.transform.SetParent(lights, false);
            go.transform.localPosition = p;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 10f;
            l.intensity = 2.2f;
            l.color = new Color(0.85f, 0.92f, 1f);
            l.shadows = LightShadows.None;
            l.cullingMask = 1 << Layer;
        }
        // ceiling light panels
        foreach (Vector3 p in new[] { new Vector3(-3f, 0f, -3f), new Vector3(3f, 0f, -3f), new Vector3(-3f, 0f, 3f), new Vector3(3f, 0f, 3f), Vector3.zero })
        {
            Material glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/EOSAT/Materials/MenuGlow.mat");
            Box(lights, "Ceiling Panel", new Vector3(p.x, Height - 0.06f, p.z), new Vector3(1.6f, 0.03f, 0.5f), glow, false);
        }
    }

    // ---------------------------------------------------------------------------------
    //  Monitors
    // ---------------------------------------------------------------------------------

    static void BuildCentreMonitor(Transform root, IntroScreenBuilder.Mats m, Material off, MissionControl ctrl)
    {
        var mon = new GameObject("Centre Monitor").transform;
        mon.SetParent(root, false);
        mon.localPosition = new Vector3(0f, 0f, HalfZ - 0.3f);

        // (the kit roof hangs down to ~4.25 m, so everything stays below that)
        Box(mon, "Frame", new Vector3(0f, 2.25f, 0.06f), new Vector3(5.3f, 3.4f, 0.12f), m.console, true);
        Box(mon, "Glow", new Vector3(0f, 3.97f, 0.0f), new Vector3(5.3f, 0.03f, 0.06f), m.glow, false);
        ctrl.title = IntroScreenBuilder.Text(mon, "Title", new Vector3(0f, 4.11f, -0.01f), new Vector2(5f, 0.2f), 3f,
                                             TextAlignmentOptions.Center, new Color(0.45f, 0.85f, 1f), true);
        ctrl.title.text = "EOSAT-1 MISSION CONTROL";

        ctrl.mainScreen = Screen(mon, "Main Screen", new Vector3(0f, 2.68f, -0.01f), new Vector2(4.0f, 2.25f), off);
        ctrl.mainLabel = IntroScreenBuilder.Text(mon, "Main Label", new Vector3(-0.2f, 3.87f, -0.02f), new Vector2(4.4f, 0.14f), 1.5f,
                                                 TextAlignmentOptions.Left, Color.white, true);
        ctrl.mainLabel.text = "FREE CAMERA";
        ctrl.statusText = IntroScreenBuilder.Text(mon, "Status", new Vector3(0f, 2.68f, -0.03f), new Vector2(3.6f, 0.5f), 3f,
                                                  TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.3f), true);
        ctrl.statusText.text = "";

        // the five cameras, clickable
        ctrl.tileScreens = new Renderer[5];
        ctrl.tileLabels = new TextMeshPro[5];
        for (int i = 0; i < 5; i++)
        {
            Vector3 p = new Vector3(-1.92f + 0.96f * i, 1.08f, -0.02f);
            var go = new GameObject("Button cam" + i);
            go.transform.SetParent(mon, false);
            go.transform.localPosition = p;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(0.9f, 0.62f, 0.05f);
            col.center = new Vector3(0f, -0.06f, 0f);
            GameObject frame = Box(go.transform, "Body", new Vector3(0f, -0.06f, 0.02f), new Vector3(0.94f, 0.7f, 0.02f), m.button, false);
            var b = go.AddComponent<MenuButton>();
            b.id = "cam" + i;
            b.body = frame.GetComponent<Renderer>();
            b.baseColor = new Color(0.10f, 0.18f, 0.30f);
            b.hoverColor = new Color(0.30f, 0.62f, 1f);
            b.pressDepth = 0.02f;
            ctrl.tileScreens[i] = Screen(go.transform, "Screen", new Vector3(0f, 0.03f, 0f), new Vector2(0.88f, 0.495f), off);
            ctrl.tileLabels[i] = IntroScreenBuilder.Text(go.transform, "Label", new Vector3(0f, -0.33f, -0.005f), new Vector2(0.88f, 0.1f), 1.1f,
                                                         TextAlignmentOptions.Center, Color.white, true);
            ctrl.tileLabels[i].text = "CAMERA " + (i + 1);
            b.label = ctrl.tileLabels[i];
        }
        var hint = IntroScreenBuilder.Text(mon, "Pick Hint", new Vector3(0f, 1.46f, -0.02f), new Vector2(4.8f, 0.09f), 0.9f,
                                           TextAlignmentOptions.Center, new Color(0.6f, 0.75f, 0.9f), false);
        hint.text = "Point at a camera and pull the trigger (or click) to show it on the big screen";
        ctrl.pickHint = hint;
    }

    static void BuildSideMonitors(Transform root, IntroScreenBuilder.Mats m, Material off, MissionControl ctrl)
    {
        Renderer top, bottom;
        // screen heights match the panels' shapes (width 1.45 m)
        SideMonitor(root, m, off, "Left Monitor", new Vector3(-3.9f, 0f, 4.4f), -40f,
                    out top, out bottom, 1.45f * 540f / 580f, 1.45f * 330f / 640f);
        ctrl.leftTopScreen = top; ctrl.leftBottomScreen = bottom;
        SideMonitor(root, m, off, "Right Monitor", new Vector3(3.9f, 0f, 4.4f), 40f,
                    out top, out bottom, 1.45f * 580f / 640f, 1.45f * 470f / 760f);
        ctrl.rightTopScreen = top; ctrl.rightBottomScreen = bottom;
    }

    static void SideMonitor(Transform root, IntroScreenBuilder.Mats m, Material off, string name, Vector3 pos, float yaw,
                            out Renderer top, out Renderer bottom, float topH, float bottomH)
    {
        var mon = new GameObject(name).transform;
        mon.SetParent(root, false);
        mon.localPosition = pos;
        mon.localRotation = Quaternion.Euler(0f, yaw, 0f);
        const float w = 1.45f, gap = 0.12f;
        float bottomY = 1.0f, topY = bottomY + bottomH + gap;
        float frameTop = topY + topH + 0.1f, frameBottom = bottomY - 0.1f;
        Box(mon, "Stand", new Vector3(0f, frameBottom / 2f, 0.1f), new Vector3(0.25f, frameBottom, 0.25f), m.dark, true);
        Box(mon, "Frame", new Vector3(0f, (frameTop + frameBottom) / 2f, 0.06f), new Vector3(w + 0.16f, frameTop - frameBottom, 0.1f), m.console, true);
        Box(mon, "Glow", new Vector3(0f, frameTop + 0.02f, 0.04f), new Vector3(w + 0.16f, 0.03f, 0.06f), m.glow, false);
        top = Screen(mon, "Screen Top", new Vector3(0f, topY + topH / 2f, -0.01f), new Vector2(w, topH), off);
        bottom = Screen(mon, "Screen Bottom", new Vector3(0f, bottomY + bottomH / 2f, -0.01f), new Vector2(w, bottomH), off);
    }

    static void BuildWindow(Transform root, IntroScreenBuilder.Mats m, Material off, MissionControl ctrl)
    {
        var win = new GameObject("Window").transform;
        win.SetParent(root, false);
        win.localPosition = new Vector3(0f, 0f, -HalfZ + 0.1f);
        win.localRotation = Quaternion.Euler(0f, 180f, 0f);      // faces into the room
        const float w = 6.4f, h = 2.8f, y = 2.3f;
        Box(win, "Frame", new Vector3(0f, y, 0.08f), new Vector3(w + 0.3f, h + 0.3f, 0.12f), m.grey, true);
        ctrl.windowScreen = Screen(win, "View", new Vector3(0f, y, -0.0f), new Vector2(w, h), off);
        // window bars so it reads as a window, not a screen
        Box(win, "Bar", new Vector3(-w / 6f, y, -0.04f), new Vector3(0.07f, h, 0.06f), m.grey, false);
        Box(win, "Bar", new Vector3(w / 6f, y, -0.04f), new Vector3(0.07f, h, 0.06f), m.grey, false);
        Box(win, "Sill", new Vector3(0f, y - h / 2f - 0.12f, -0.15f), new Vector3(w + 0.5f, 0.08f, 0.35f), m.grey, true);
        ctrl.windowLabel = IntroScreenBuilder.Text(win, "Window Label", new Vector3(0f, y + h / 2f + 0.35f, -0.02f), new Vector2(4f, 0.25f), 2.5f,
                                                   TextAlignmentOptions.Center, new Color(0.45f, 0.85f, 1f), true);
        ctrl.windowLabel.text = "VIEW FROM ORBIT";
    }

    static void BuildDesk(Transform root, IntroScreenBuilder.Mats m, MissionControl ctrl, List<TextMeshPro> labels)
    {
        var desk = new GameObject("Desk").transform;
        desk.SetParent(root, false);
        desk.localPosition = new Vector3(0f, 0f, 1.45f);
        Box(desk, "Top", new Vector3(0f, 0.76f, 0f), new Vector3(3.8f, 0.06f, 0.9f), m.dark, true);
        Box(desk, "Front", new Vector3(0f, 0.38f, -0.43f), new Vector3(3.8f, 0.74f, 0.04f), m.console, true);
        Box(desk, "Glow", new Vector3(0f, 0.7f, -0.455f), new Vector3(3.8f, 0.025f, 0.02f), m.glow, false);
        ctrl.hintText = IntroScreenBuilder.Text(desk, "Hint", new Vector3(0f, 0.45f, -0.46f), new Vector2(3.6f, 0.14f), 1f,
                                                TextAlignmentOptions.Center, new Color(0.6f, 0.75f, 0.9f), false);
        ctrl.hintText.text = "Left stick: walk   Right stick: turn   Trigger: press a button";

        // slanted console on the desk, facing you
        var console = new GameObject("Console").transform;
        console.SetParent(desk, false);
        console.localPosition = new Vector3(0f, 0.98f, 0.12f);
        console.localRotation = Quaternion.Euler(40f, 0f, 0f);
        Box(console, "Slab", new Vector3(0f, 0f, 0.03f), new Vector3(3.5f, 0.66f, 0.05f), m.console, false);

        labels.Add(DeskButton(console, m, "enter", new Vector3(-1.0f, 0.1f, 0f), new Vector2(1.25f, 0.3f),
                              new Color(0.10f, 0.42f, 0.20f), new Color(0.20f, 0.85f, 0.40f), "ENTER SIMULATION"));
        labels.Add(DeskButton(console, m, "menu", new Vector3(-1.23f, -0.19f, 0f), new Vector2(0.43f, 0.18f),
                              new Color(0.30f, 0.22f, 0.50f), new Color(0.58f, 0.45f, 1f), "MAIN MENU"));
        labels.Add(DeskButton(console, m, "settings", new Vector3(-0.77f, -0.19f, 0f), new Vector2(0.43f, 0.18f),
                              new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f), "SETTINGS"));
        Color pb = new Color(0.16f, 0.32f, 0.55f), pbh = new Color(0.30f, 0.62f, 1f);
        labels.Add(DeskButton(console, m, "back60", new Vector3(0.25f, 0.1f, 0f), new Vector2(0.42f, 0.26f), pb, pbh, "-60 s"));
        labels.Add(DeskButton(console, m, "pause", new Vector3(0.75f, 0.1f, 0f), new Vector2(0.5f, 0.26f), pb, pbh, "PAUSE"));
        labels.Add(DeskButton(console, m, "fwd60", new Vector3(1.25f, 0.1f, 0f), new Vector2(0.42f, 0.26f), pb, pbh, "+60 s"));
        labels.Add(DeskButton(console, m, "slower", new Vector3(0.5f, -0.19f, 0f), new Vector2(0.48f, 0.18f), pb, pbh, "SLOWER"));
        labels.Add(DeskButton(console, m, "faster", new Vector3(1.0f, -0.19f, 0f), new Vector2(0.48f, 0.18f), pb, pbh, "FASTER"));
    }

    static TextMeshPro DeskButton(Transform parent, IntroScreenBuilder.Mats m, string id, Vector3 pos, Vector2 size,
                                  Color baseC, Color hoverC, string text)
    {
        MenuButton b = IntroScreenBuilder.Button(parent, m, id, pos, size, baseC, hoverC);
        b.pressDepth = 0.02f;
        b.label.name = "Label " + id;
        b.label.text = text;
        return b.label;
    }

    // ---------------------------------------------------------------------------------
    //  Player
    // ---------------------------------------------------------------------------------

    static void SetUpPlayer(GameObject player, MissionControl ctrl, List<string> notes)
    {
        if (player == null) { notes.Add("No XR Origin found in the intro screen: add one to the room, with PlatformLocomotion and MenuPointer."); return; }
        player.transform.SetPositionAndRotation(new Vector3(0f, 0f, -0.6f), Quaternion.identity);
        var origin = player.GetComponent<XROrigin>();
        Camera cam = origin != null && origin.Camera != null ? origin.Camera : player.GetComponentInChildren<Camera>();
        if (cam != null)
        {
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            cam.tag = "MainCamera";
        }
        var ptr = player.GetComponent<MenuPointer>();
        if (ptr == null) ptr = player.AddComponent<MenuPointer>();
        ptr.viewCamera = cam;
        ptr.raycastMask = 1 << Layer;
        var loco = player.GetComponent<PlatformLocomotion>();
        if (loco == null) loco = player.AddComponent<PlatformLocomotion>();
        loco.viewCamera = cam;
        ctrl.playerCamera = cam;
        ctrl.pointer = ptr;
        notes.Add("Player: copy of the intro screen's XR Origin (walk, turn, point and click), at the desk.");
    }

    // ---------------------------------------------------------------------------------
    //  Helpers
    // ---------------------------------------------------------------------------------

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool collider)
    {
        return IntroScreenBuilder.Prim(PrimitiveType.Cube, name, parent, pos, Quaternion.identity, scale, mat, collider);
    }

    // A quad facing into the room (visible from the -Z side of its parent).
    static Renderer Screen(Transform parent, string name, Vector3 pos, Vector2 size, Material mat)
    {
        GameObject q = IntroScreenBuilder.Prim(PrimitiveType.Quad, name, parent, pos, Quaternion.identity,
                                               new Vector3(size.x, size.y, 1f), mat, false);
        var r = q.GetComponent<Renderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Light l in go.GetComponentsInChildren<Light>(true))
        {
            l.cullingMask = 1 << Layer;
            l.shadows = LightShadows.None;
        }
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    static void NameLayer(List<string> notes)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;
        var so = new SerializedObject(assets[0]);
        SerializedProperty layers = so.FindProperty("layers");
        if (layers == null || layers.arraySize <= Layer) return;
        SerializedProperty p = layers.GetArrayElementAtIndex(Layer);
        if (string.IsNullOrEmpty(p.stringValue))
        {
            p.stringValue = "Mission Control";
            so.ApplyModifiedProperties();
            notes.Add("Layer 30 named \"Mission Control\" (the room's own layer).");
        }
        else if (p.stringValue != "Mission Control")
            notes.Add("Note: layer 30 is already called \"" + p.stringValue + "\"; the room uses it anyway.");
    }

    static void AddToBuild(List<string> notes)
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (list.Exists(s => s.path == ScenePath)) return;
        list.Add(new EditorBuildSettingsScene(ScenePath, true));
        if (!list.Exists(s => s.path == SimPath) && File.Exists(SimPath)) list.Add(new EditorBuildSettingsScene(SimPath, true));
        EditorBuildSettings.scenes = list.ToArray();
        notes.Add("Build Settings: MissionControl added.");
    }
}
#endif
