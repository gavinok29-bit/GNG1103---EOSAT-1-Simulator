#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// =====================================================================================
//  Tools > EOSAT-1 > Decorate Mission Control (textures and details)
//
//  Dresses the mission control room with the sci-fi kit's own textures and some detail:
//    * desk top: dark metal plate;   desk front: equipment rack with vents and status lights
//    * monitor and window frames: bolted metal bezel;   stands, window bars and sill: metal
//    * equipment racks against the back wall and the right wall
//    * crates in the corners
//    * your mirror avatar: the Low-Poly Sci-Fi Pack's astronaut (Assets/Floreswa), and the Stylized
//      Astronaut (Assets/Stylized_Astronaut) standing in the room as a figure
//    * a yellow safety line on the floor in front of the big monitor, a mug on the desk
//    * a solid desk (sides, back, a body under the slanted console) and a dark strip on the desk
//      front for the controls hint; the big monitor's frame reaches below the camera tiles
//  Everything is placed from the kit's real wall and column sizes, so nothing pokes into them.
//  The textures are cropped from the kit's texture sheets (HD_Floor_02, HD_Wall_01) into new
//  materials in Assets/EOSAT/Materials (MC_*.mat). Safe to run again: it replaces what it added.
//  Build Mission Control Scene runs this too, so a rebuilt room keeps the look.
// =====================================================================================

public static class MissionControlDecor
{
    const string ScenePath = "Assets/MissionControl.unity";
    const string MatFolder = "Assets/EOSAT/Materials";
    const string KitMats = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/Materials/";
    const float HalfX = 6f, HalfZ = 6f, Height = 4.6f;

    [MenuItem("Tools/EOSAT-1/Decorate Mission Control (textures and details)")]
    public static void MenuItem()
    {
        string r = DecorateScene();
        Debug.Log(r);
        EditorUtility.DisplayDialog("EOSAT-1 Mission Control", r, "OK");
    }

    /// <summary>Open MissionControl.unity, decorate it, save it, and go back to the scene you had.</summary>
    public static string DecorateScene()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                return "Save your open scene first (" + SceneManager.GetSceneAt(i).name + " has unsaved changes), then run this again.";
        if (!File.Exists(ScenePath)) return "Can't find " + ScenePath + ". Run Tools > EOSAT-1 > Build Mission Control Scene first.";

        SceneSetup[] before = EditorSceneManager.GetSceneManagerSetup();
        Scene mc = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GameObject room = GameObject.Find("EOSAT MC - Room");
        if (room == null) { EditorSceneManager.RestoreSceneManagerSetup(before); return "No 'EOSAT MC - Room' in " + ScenePath + "."; }

        var notes = new List<string>();
        Apply(room.transform, notes);
        SetLayer(room.transform, MissionControl.Layer);
        EditorSceneManager.MarkSceneDirty(mc);
        EditorSceneManager.SaveScene(mc);
        if (before.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(before);
        return "Mission control decorated.\n\n" + string.Join("\n", notes);
    }

    /// <summary>Textures and details for the room under `root` (also called by MissionControlBuilder.Build).</summary>
    internal static void Apply(Transform root, List<string> notes)
    {
        Material floor = AssetDatabase.LoadAssetAtPath<Material>(KitMats + "HD_Floor_02_Norm.mat");
        Material rack = AssetDatabase.LoadAssetAtPath<Material>(KitMats + "HD_Wall_01_Norm.mat");
        if (floor == null || rack == null) { notes.Add("Sci-fi kit materials not found: no textures added."); return; }
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/EOSAT", "Materials");

        // crops of the kit's texture sheets (UV scale, offset)
        Material deskTop = Crop("MC_DeskTop", floor, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f));      // dark plate
        Material bezel = Crop("MC_Bezel", floor, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f));        // bolted frame
        Material metal = Crop("MC_Metal", floor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f));        // panelled metal
        Material deskFront = Crop("MC_DeskFront", rack, new Vector2(1f, 0.27f), new Vector2(0f, 0f));    // vents + lights
        Material rackFull = Crop("MC_Rack", rack, Vector2.one, Vector2.zero);                            // a whole rack
        Material yellow = Plain("MC_SafetyYellow", new Color(1f, 0.78f, 0.1f), 0f, 0.3f);
        Material mug = Plain("MC_Mug", new Color(0.9f, 0.92f, 0.95f), 0f, 0.7f);

        int textured = 0;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name, p = r.transform.parent != null ? r.transform.parent.name : "";
            Material m = null;
            if (p == "Desk" && n == "Top") m = deskTop;
            else if (p == "Desk" && n == "Front") m = deskFront;
            else if (n == "Frame" && (p.Contains("Monitor") || p == "Window")) m = bezel;
            else if (n == "Stand" || (p == "Window" && (n == "Sill" || n == "Bar"))) m = metal;
            if (m == null) continue;
            r.sharedMaterial = m;
            textured++;
        }
        notes.Add("Textured " + textured + " desk, monitor and window parts with the sci-fi kit's metal and rack textures.");

        Material dark = Plain("MC_DarkPanel", new Color(0.05f, 0.06f, 0.08f), 0.3f, 0.4f);
        FixDesk(root, metal, dark, notes);
        FixCentreMonitor(root, notes);

        // where the room's inside really is: the kit wall panels and columns are thick
        float innerL = -HalfX, innerR = HalfX;
        var columns = new List<Bounds>();
        Transform kit = root.Find("Sci-fi Kit");
        if (kit != null)
            foreach (Transform piece in kit)
            {
                Bounds b = IntroScreenBuilder.WorldBounds(piece.gameObject);
                if (piece.name.Contains("Wall_"))
                {
                    if (b.center.x < 0f) innerL = Mathf.Max(innerL, b.max.x);
                    else innerR = Mathf.Min(innerR, b.min.x);
                }
                else if (piece.name.Contains("Column")) columns.Add(b);
            }
        notes.Add(string.Format("Room inside: x {0:0.00} to {1:0.00} (kit wall panels).", innerL, innerR));

        Transform old = root.Find("Details");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var details = new GameObject("Details").transform;
        details.SetParent(root, false);
        int added = 0;

        // equipment racks (the rack texture on a tall box), turned to face into the room
        const float rackDepth = 0.7f, windowEdge = 3.45f + 0.1f;   // the window frame is 6.9 m wide
        var racks = new List<KeyValuePair<Vector3, float>>();   // centre (floor), yaw; width is 1 m unless squeezed
        var widths = new List<float>();
        foreach (float s in new[] { -1f, 1f })
        {
            // between the window frame and the back corner column
            float col = s < 0f ? innerL : innerR;
            foreach (Bounds b in columns)
                if (b.center.z < 0f && Mathf.Sign(b.center.x) == s) col = s < 0f ? Mathf.Max(col, b.max.x) : Mathf.Min(col, b.min.x);
            float gap = Mathf.Abs(col) - 0.08f - windowEdge;
            if (gap >= 0.55f)
            {
                float w = Mathf.Min(1.0f, gap);
                racks.Add(new KeyValuePair<Vector3, float>(new Vector3(s * (windowEdge + gap * 0.5f), 0f, -HalfZ + rackDepth * 0.5f + 0.03f), 180f));
                widths.Add(w);
            }
        }
        foreach (float z in new[] { -1.9f, -3.0f })                   // against the right wall's panels
        {
            racks.Add(new KeyValuePair<Vector3, float>(new Vector3(innerR - rackDepth * 0.5f - 0.03f, 0f, z), 90f));
            widths.Add(1.0f);
        }
        for (int i = 0; i < racks.Count; i++)
        {
            GameObject g = Box(details, "Equipment Rack", racks[i].Key + new Vector3(0f, 1.15f, 0f), new Vector3(widths[i], 2.3f, rackDepth), rackFull, true);
            g.transform.localRotation = Quaternion.Euler(0f, racks[i].Value, 0f);
            Box(g.transform, "Rack Glow", new Vector3(0f, 0.505f, -0.5f), new Vector3(1f, 0.01f, 0.02f), yellow, false);
            added++;
        }

        // crates and pipes from the kit (MissionControl switches off their green glow when the room opens)
        GameObject crate = IntroScreenBuilder.Kit("Crate_01");
        if (crate != null)
        {
            GameObject first = null;
            foreach (Vector3 c in new[] { new Vector3(innerR - 0.5f, 0f, 2.6f), new Vector3(innerR - 0.5f, 0f, 1.75f),
                                          new Vector3(innerL + 0.5f, 0f, 2.4f) })
            {
                GameObject g = IntroScreenBuilder.Place(crate, details, c, 15f * added, null, 0.8f);
                if (first == null) first = g;
                Solid(g);
                added++;
            }
            // one stacked on top of the first
            GameObject top = IntroScreenBuilder.Place(crate, details, new Vector3(innerR - 0.5f, 0f, 2.6f), 40f, null, 0.6f);
            IntroScreenBuilder.AlignBottomOn(top, IntroScreenBuilder.WorldBounds(first).max.y);
            Solid(top);
            added++;
        }
        added += Astronauts(root, details, innerR, notes);

        // safety line on the floor in front of the big monitor, and a mug on the desk
        Box(details, "Safety Line", new Vector3(0f, 0.012f, HalfZ - 1.05f), new Vector3(5.4f, 0.01f, 0.1f), yellow, false);
        GameObject cup = Prim(PrimitiveType.Cylinder, details, "Mug", new Vector3(1.8f, 0.84f, 1.15f), new Vector3(0.08f, 0.05f, 0.08f), mug);
        Prim(PrimitiveType.Cube, cup.transform, "Handle", new Vector3(0.7f, 0f, 0f), new Vector3(0.35f, 0.9f, 0.2f), mug);
        added += 2;

        notes.Add("Added " + added + " details: equipment racks, crates, an astronaut figure, a floor safety line and a mug.");
    }

    // ---- the desk: solid sides, back and a body under the console; a strip for the hint ----

    static void FixDesk(Transform root, Material metal, Material dark, List<string> notes)
    {
        Transform desk = root.Find("Desk");
        if (desk == null) return;
        for (int i = desk.childCount - 1; i >= 0; i--)
            if (desk.GetChild(i).name.StartsWith("Detail ")) Object.DestroyImmediate(desk.GetChild(i).gameObject);

        // the desk top is 3.8 x 0.9 at 0.76 m; the front panel is at z -0.43
        // the sides sit between the front panel (z -0.43) and the back, so nothing overlaps
        Box(desk, "Detail Side L", new Vector3(-1.87f, 0.365f, 0.0f), new Vector3(0.04f, 0.73f, 0.82f), metal, true);
        Box(desk, "Detail Side R", new Vector3(1.87f, 0.365f, 0.0f), new Vector3(0.04f, 0.73f, 0.82f), metal, true);
        Box(desk, "Detail Back", new Vector3(0f, 0.365f, 0.43f), new Vector3(3.8f, 0.73f, 0.04f), metal, true);

        // a solid body behind the slanted console slab, so it isn't a floating sheet
        Transform console = desk.Find("Console");
        if (console != null)
        {
            GameObject body = Box(console, "Detail Console Body", new Vector3(0f, -0.02f, 0.16f), new Vector3(3.5f, 0.62f, 0.22f), dark, true);
            body.transform.SetParent(desk, true);                 // keep it, but outside the console's own list
        }

        // the controls hint sits on its own dark strip, above the vents
        Transform hint = desk.Find("Hint");
        if (hint != null)
        {
            SetPos(hint, new Vector3(0f, 0.6f, -0.465f));      // text objects keep their place in anchoredPosition
            var rt = hint as RectTransform;
            if (rt != null) rt.sizeDelta = new Vector2(3.4f, 0.13f);
            Box(desk, "Detail Hint Strip", new Vector3(0f, 0.6f, -0.452f), new Vector3(3.7f, 0.17f, 0.01f), dark, false);
        }
        notes.Add("Desk: solid sides, back and console body; controls hint on its own strip above the vents.");
    }

    // ---- the big monitor: frame reaches below the camera tiles; tile pictures above their names ----

    static void FixCentreMonitor(Transform root, List<string> notes)
    {
        Transform mon = root.Find("Centre Monitor");
        if (mon == null) return;
        Transform frame = mon.Find("Frame");
        float tilesBottom = float.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            Transform t = mon.Find("Button cam" + i);
            if (t == null) continue;
            Transform screen = t.Find("Screen");
            if (screen != null)
            {
                screen.localPosition = new Vector3(0f, 0.07f, screen.localPosition.z);   // picture in the top part
                screen.localScale = new Vector3(0.84f, 0.42f, 1f);
            }
            Transform label = t.Find("Label");
            if (label != null) SetPos(label, new Vector3(0f, -0.3f, -0.005f));
            tilesBottom = Mathf.Min(tilesBottom, t.localPosition.y - 0.06f - 0.35f);
        }
        if (frame != null && tilesBottom < float.MaxValue)
        {
            // the bezel's metal border is ~0.25 m wide at this size: keep the tiles inside it
            float top = frame.localPosition.y + frame.localScale.y * 0.5f;
            float bottom = Mathf.Max(0.05f, tilesBottom - 0.32f);
            // wide enough that the five tiles (4.8 m) sit inside the bezel's metal border
            frame.localScale = new Vector3(5.9f, top - bottom, frame.localScale.z);
            Transform glow = mon.Find("Glow");
            if (glow != null) glow.localScale = new Vector3(5.9f, glow.localScale.y, glow.localScale.z);
            frame.localPosition = new Vector3(frame.localPosition.x, (top + bottom) * 0.5f, frame.localPosition.z);
        }
        notes.Add("Big monitor: frame extended below the camera tiles; tile pictures sit above their names.");
    }

    // ---- the astronauts ---------------------------------------------------------------

    const string LowPolyAstronaut = "Assets/Floreswa/Prefabs/astronaut.prefab";
    const string StylizedAstronaut = "Assets/Stylized_Astronaut/Stylized Astronaut.prefab";

    static int Astronauts(Transform root, Transform details, float innerR, List<string> notes)
    {
        int added = 0;
        // your body in the mirror: the low-poly astronaut
        GameObject low = AssetDatabase.LoadAssetAtPath<GameObject>(LowPolyAstronaut);
        MissionControl ctrl = Object.FindAnyObjectByType<MissionControl>();
        if (low != null && ctrl != null)
        {
            ctrl.avatarPrefab = low;
            EditorUtility.SetDirty(ctrl);
            notes.Add("Mirror avatar: " + LowPolyAstronaut + " (other suit colours are in Assets/Floreswa/Prefabs).");
        }
        else notes.Add("Low-Poly Sci-Fi Pack astronaut not found: the mirror shows the simple astronaut.");

        // the stylized astronaut stands by the window, looking into the room
        GameObject sty = AssetDatabase.LoadAssetAtPath<GameObject>(StylizedAstronaut);
        if (sty != null)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Stylized_Astronaut" }))
                IntroScreenBuilder.ConvertToUrp(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)));
            GameObject fig = IntroScreenBuilder.Place(sty, details, new Vector3(innerR - 0.9f, 0f, -4.3f), -35f, 1.75f, null);
            fig.name = "Astronaut Figure";
            foreach (Behaviour b in fig.GetComponentsInChildren<Behaviour>(true))
                if (b is MonoBehaviour) Object.DestroyImmediate(b);        // its demo player / camera scripts
            foreach (CharacterController cc in fig.GetComponentsInChildren<CharacterController>(true)) Object.DestroyImmediate(cc);
            foreach (Rigidbody rb in fig.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (Camera cam in fig.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
            Solid(fig);
            added++;
            notes.Add("Astronaut figure: " + StylizedAstronaut + " by the window (materials converted to URP).");
        }
        return added;
    }

    // Position a child; text (RectTransform) keeps x / y in anchoredPosition.
    static void SetPos(Transform t, Vector3 p)
    {
        var rt = t as RectTransform;
        if (rt != null) rt.anchoredPosition3D = p; else t.localPosition = p;
    }

    // ---- helpers ------------------------------------------------------------------------

    static Material Crop(string name, Material src, Vector2 scale, Vector2 offset)
    {
        string path = MatFolder + "/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
        else m.CopyPropertiesFromMaterial(src);
        m.shader = src.shader;
        foreach (string prop in new[] { "_BaseMap", "_MainTex" })
            if (m.HasProperty(prop)) { m.SetTextureScale(prop, scale); m.SetTextureOffset(prop, offset); }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Plain(string name, Color c, float metallic, float smooth)
    {
        string path = MatFolder + "/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(sh != null ? sh : Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c); m.color = c;
        m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool collider)
    {
        GameObject g = Prim(PrimitiveType.Cube, parent, name, pos, scale, m);
        if (collider) g.AddComponent<BoxCollider>();
        return g;
    }

    static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g;
    }

    // A kit prop you can't walk through: one box around it.
    static void Solid(GameObject g)
    {
        StripColliders(g);
        Bounds b = IntroScreenBuilder.WorldBounds(g);
        var col = g.AddComponent<BoxCollider>();
        col.center = g.transform.InverseTransformPoint(b.center);
        Vector3 s = g.transform.lossyScale;
        col.size = new Vector3(b.size.x / Mathf.Max(1e-4f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(1e-4f, Mathf.Abs(s.y)),
                               b.size.z / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
    }

    static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Light l in go.GetComponentsInChildren<Light>(true)) { l.cullingMask = 1 << MissionControl.Layer; l.shadows = LightShadows.None; }
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }
}
#endif
