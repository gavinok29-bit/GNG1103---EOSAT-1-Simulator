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
//  Tools > EOSAT-1 > Build Intro Screen In Open Scene      (open StartingScreen first)
//
//  Builds the intro screen around your existing platform and XR Origin:
//    * Earth backdrop: a huge Earth (your EarthRendering prefab) below and ahead, with the
//      same starfield skybox as the simulator scene and a Sun light from the side
//    * (optional, off) a space station made from simple shapes: set includeShapeStation = true
//    * the menu console: big "EOSAT-1 SIMULATOR" title, START, DATA SOURCE (live TCP /
//      recorded file), TUTORIAL (placeholder panel with BACK) and LANGUAGE buttons
//    * a sci-fi floor and railings on the platform from the "3D Scifi Kit Starter Kit"
//      (if imported); all the kit's materials are converted to URP
//    * a Moon behind the title
//    * walking on the platform (PlatformLocomotion) and pointing/clicking (MenuPointer)
//    * hides the URP template's indoor BackgroundMesh so you can see space
//    * puts StartingScreen first in Build Settings, followed by the simulator scene
//
//  Run it again any time: it deletes and rebuilds only the objects it made itself
//  (names starting with "EOSAT Intro"). Undo with Ctrl+Z. Save with Ctrl+S.
//  To use real 3D models later, delete "EOSAT Intro - Space Station" and drop yours in.
// =====================================================================================

public static class IntroScreenBuilder
{
    const string MatFolder = "Assets/EOSAT/Materials";
    const string TexFolder = "Assets/EOSAT/Textures";
    const string EarthPrefabGuid = "1cc11ffbe578fa547b800e780e45b9c1";   // the Earth used in SampleScene
    const string EarthMaterialGuid = "1683126e1dd776a4db908ca88829a532"; // the material SampleScene puts on it
    const string MoonMaterialGuid = "de2019a76aef815489b5b4de7da4231d";  // SampleScene's Moon material
    const string SunMaterialGuid = "6e9495b7d47427d4f9edb0c3edbfb801";   // SampleScene's Sun material
    const string SkyboxGuid = "729c2262bbfa2c146858c43cca75dc19";        // SampleScene's skybox
    const string SimulatorScenePath = "Assets/Scenes/SampleScene.unity";
    const string Prefix = "EOSAT Intro - ";

    // The station built from simple shapes is switched off (set true to bring it back).
    static bool includeShapeStation = false;

    internal class Mats
    {
        public Material white, grey, dark, gold, solar, button, console, glow;
    }

    [MenuItem("Tools/EOSAT-1/Build Intro Screen In Open Scene")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.name.Contains("Starting") &&
            !EditorUtility.DisplayDialog("EOSAT-1 Intro Screen",
                "The open scene is '" + scene.name + "', not StartingScreen. Build the intro screen here anyway?",
                "Build here", "Cancel"))
            return;
        if (string.IsNullOrEmpty(scene.path))
        {
            EditorUtility.DisplayDialog("EOSAT-1 Intro Screen", "Save the scene first, then run this again.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Build EOSAT-1 intro screen");
        int group = Undo.GetCurrentGroup();

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name.StartsWith(Prefix)) Undo.DestroyObjectImmediate(root);

        Mats m = MakeMaterials();
        var notes = new List<string>();

        HideIndoorBackdrop(notes);
        SetUpSkyAndSun(notes);
        BuildEarth(notes);
        BuildMoon(notes);
        if (includeShapeStation) BuildStation(m);   // off: the deck is kept clean so the Earth is visible
        BuildDeck(notes);
        MainMenu menu = BuildMenu(m);
        SetUpPlayer(notes);
        AddScenesToBuild(scene, notes);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();                  // keep the converted kit materials
        Selection.activeGameObject = menu.gameObject;

        string report = "Intro screen built in '" + scene.name + "'.\n\n" + string.Join("\n", notes) +
                        "\n\nPress Ctrl+S to save, then Play.\n" +
                        "Headset: left stick walk, right stick turn, trigger select.\n" +
                        "Desktop: WASD walk, right-mouse look, left click select.";
        Debug.Log(report);
        EditorUtility.DisplayDialog("EOSAT-1 Intro Screen", report, "OK");
    }

    // =================================================================================
    //  Materials
    // =================================================================================

    internal static Mats MakeMaterials()
    {
        EnsureFolder("Assets/EOSAT");
        EnsureFolder(MatFolder);
        EnsureFolder(TexFolder);
        var m = new Mats
        {
            white = Lit("StationWhite", new Color(0.88f, 0.89f, 0.90f), 0.15f, 0.55f),
            grey = Lit("StationGrey", new Color(0.45f, 0.47f, 0.50f), 0.6f, 0.5f),
            dark = Lit("StationDark", new Color(0.10f, 0.11f, 0.13f), 0.5f, 0.6f),
            gold = Lit("GoldFoil", new Color(0.85f, 0.62f, 0.20f), 1f, 0.75f),
            solar = Lit("SolarPanel", Color.white, 0.6f, 0.85f, SolarTexture()),
            button = Lit("MenuButton", new Color(0.16f, 0.32f, 0.55f), 0.2f, 0.7f, null, Color.black),
            console = Lit("MenuConsole", new Color(0.05f, 0.07f, 0.11f), 0.4f, 0.7f),
            glow = Lit("MenuGlow", new Color(0.3f, 0.85f, 1f), 0f, 0.5f, null, new Color(0.3f, 0.85f, 1f) * 2f),
        };
        return m;
    }

    internal static Material Lit(string name, Color color, float metallic, float smoothness, Texture tex = null, Color? emission = null)
    {
        string path = MatFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        mat = new Material(sh);
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (tex != null) { mat.SetTexture("_BaseMap", tex); mat.mainTexture = tex; }
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // Blue solar cells with a silver grid, two columns like the arrays in the reference picture.
    static Texture2D SolarTexture()
    {
        string path = TexFolder + "/SolarCells.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;

        const int W = 128, H = 512, cols = 2, rows = 18;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var cell = new Color(0.05f, 0.10f, 0.38f);
        var cellHi = new Color(0.10f, 0.20f, 0.60f);
        var line = new Color(0.70f, 0.72f, 0.76f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float cx = (x * cols) % W / (float)W;   // 0..1 inside a column
                float cy = (y * rows) % H / (float)H;   // 0..1 inside a row
                bool grid = cx < 0.04f || cx > 0.96f || cy < 0.06f || cy > 0.94f;
                bool spine = Mathf.Abs(x - W / 2f) < 2.5f;
                Color c = Color.Lerp(cell, cellHi, cy * 0.6f);
                tex.SetPixel(x, y, spine ? line * 1.1f : grid ? line : c);
            }
        tex.Apply();
        File.WriteAllBytes(Path.Combine(Directory.GetCurrentDirectory(), path), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // =================================================================================
    //  Environment
    // =================================================================================

    static void HideIndoorBackdrop(List<string> notes)
    {
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude))
        {
            if (go.name != "BackgroundMesh") continue;
            Undo.RecordObject(go, "Hide indoor backdrop");
            go.SetActive(false);
            notes.Add("Hid the indoor 'BackgroundMesh' (re-tick it to bring it back).");
        }
    }

    static void SetUpSkyAndSun(List<string> notes)
    {
        var sky = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(SkyboxGuid));
        if (sky != null)
        {
            RenderSettings.skybox = sky;
            notes.Add("Skybox: " + sky.name + " (same stars as the simulator).");
        }

        var sunGo = new GameObject(Prefix + "Sun Light");
        Undo.RegisterCreatedObjectUndo(sunGo, "Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.96f, 0.90f);
        sun.intensity = 1.6f;
        sun.shadows = LightShadows.Soft;
        Vector3 lightDir = new Vector3(-0.75f, -0.45f, 0.5f).normalized;   // sunlight travels this way
        sunGo.transform.rotation = Quaternion.LookRotation(lightDir);
        RenderSettings.sun = sun;

        // The Sun itself, behind the player (up and to the right), exactly where the light comes
        // from, so the Earth ahead shows its day side. Real size would be a dot (0.5°); this is ~7°.
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        disc.name = Prefix + "Sun";
        Object.DestroyImmediate(disc.GetComponent<Collider>());
        disc.transform.position = -lightDir * 3000f;
        disc.transform.localScale = Vector3.one * sunDiameter;
        var dr = disc.GetComponent<Renderer>();
        dr.shadowCastingMode = ShadowCastingMode.Off;
        dr.receiveShadows = false;
        var sunMat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(SunMaterialGuid));
        dr.sharedMaterial = DimmedSunMaterial(sunMat);
        Undo.RegisterCreatedObjectUndo(disc, "Sun");
        notes.Add("Sun: behind you, up to the right, in line with the sunlight.");

        // Softer bloom so the Sun and bright surfaces don't glare (only this scene's profile).
        foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude))
        {
            VolumeProfile prof = v.sharedProfile;
            UnityEngine.Rendering.Universal.Bloom bloom;
            if (prof == null || !prof.TryGet(out bloom)) continue;
            Undo.RecordObject(prof, "Softer bloom");
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.4f;
            bloom.threshold.overrideState = true; bloom.threshold.value = 1.1f;
            bloom.scatter.overrideState = true; bloom.scatter.value = 0.5f;
            EditorUtility.SetDirty(prof);
            notes.Add("Bloom: softened in '" + prof.name + "' (intensity 0.4, threshold 1.1).");
        }

        // Make the deck's overhead light bright and wide so the platform and menu are easy to see.
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (l.type != LightType.Spot || l.transform.parent == null || !l.transform.parent.name.Contains("Ceiling")) continue;
            Undo.RecordObject(l, "Brighter overhead light");
            l.intensity = Mathf.Max(l.intensity * 2.5f, 6f);
            l.range = Mathf.Max(l.range, 20f);
            l.spotAngle = 140f;
            l.innerSpotAngle = 90f;
            l.color = new Color(0.92f, 0.96f, 1f);

            // hide the lamp model itself; the light keeps shining
            foreach (Renderer r in l.transform.parent.GetComponentsInChildren<Renderer>(true))
            {
                Undo.RecordObject(r, "Hide lamp");
                r.enabled = false;
            }
            notes.Add("Overhead light: lamp model hidden; the light is brighter and wider so the deck is well lit.");
        }
    }

    // Sun disc size (units, at 3000 units away) and brightness (1 = as bright as SampleScene's Sun).
    static float sunDiameter = 380f;
    static float sunBrightness = 0.35f;

    // A copy of SampleScene's Sun material, toned down, so the simulator's Sun is unchanged.
    // Rebuilt every run, so changing sunBrightness above takes effect next time.
    static Material DimmedSunMaterial(Material source)
    {
        string path = MatFolder + "/IntroSun.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
        Material mat;
        if (source != null)
        {
            mat = new Material(source);
        }
        else
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", new Color(1f, 0.95f, 0.8f));
        }
        if (mat.HasProperty("_EmissionColor"))
            mat.SetColor("_EmissionColor", mat.GetColor("_EmissionColor") * sunBrightness);
        foreach (string prop in new[] { "_BaseColor", "_Color" })
            if (mat.HasProperty(prop))
            {
                Color c = mat.GetColor(prop);
                float k = Mathf.Lerp(sunBrightness, 1f, 0.5f);   // keep some colour, lose the glare
                mat.SetColor(prop, new Color(c.r * k, c.g * k, c.b * k, c.a));
            }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void BuildEarth(List<string> notes)
    {
        const float radius = 450f;
        var center = new Vector3(150f, -330f, 650f);     // fills the lower-right of the view, limb above eye level

        GameObject earth = null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(EarthPrefabGuid));
        if (prefab != null)
        {
            earth = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
            notes.Add("Earth: your '" + prefab.name + "' prefab, scaled up as the backdrop.");
        }
        else
        {
            earth = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(earth.GetComponent<Collider>());
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/EarthRendering Free/Materials/Earth_color_shadow.mat");
            if (mat != null) earth.GetComponent<Renderer>().sharedMaterial = mat;
            notes.Add("Earth: prefab not found, used a sphere with the Earth material.");
        }
        earth.name = Prefix + "Earth";
        Undo.RegisterCreatedObjectUndo(earth, "Earth");

        // The prefab's own material uses a Built-in shader; use the one SampleScene uses.
        var earthMat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(EarthMaterialGuid));
        if (earthMat != null)
        {
            Renderer er = earth.GetComponent<Renderer>();
            if (er == null) er = earth.GetComponentInChildren<Renderer>();
            if (er != null)
            {
                Material[] mats = er.sharedMaterials;
                if (mats.Length == 0) mats = new Material[1];
                mats[0] = earthMat;
                er.sharedMaterials = mats;
            }
        }

        // scale whatever the prefab's size is to the wanted radius
        Bounds b = new Bounds(earth.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in earth.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        float size = any ? Mathf.Max(b.size.x, 0.001f) : 1f;
        earth.transform.localScale *= 2f * radius / size;
        earth.transform.position = center;
        earth.transform.rotation = Quaternion.Euler(15f, 150f, -10f);
        foreach (Collider c in earth.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
    }

    // The Moon, hanging behind and above the title.
    static void BuildMoon(List<string> notes)
    {
        GameObject moon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        moon.name = Prefix + "Moon";
        Object.DestroyImmediate(moon.GetComponent<Collider>());
        moon.transform.position = new Vector3(-190f, 400f, 950f);
        moon.transform.localScale = Vector3.one * 180f;            // radius 90
        moon.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(MoonMaterialGuid));
        if (mat != null) moon.GetComponent<Renderer>().sharedMaterial = mat;
        moon.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Undo.RegisterCreatedObjectUndo(moon, "Moon");
        notes.Add("Moon: behind the title" + (mat != null ? ", with the Moon material from SampleScene." : " (Moon material not found)."));
    }

    // =================================================================================
    //  The space station (simple shapes, deterministic layout)
    // =================================================================================

    static System.Random rng;

    static void BuildStation(Mats m)
    {
        rng = new System.Random(1103);
        var root = new GameObject(Prefix + "Space Station").transform;

        Quaternion alongX = Quaternion.Euler(0f, 0f, 90f);
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);

        // Core modules framing the platform: behind, left, right.
        Module(root, m, new Vector3(0f, 1.6f, -9.5f), alongX, 2.2f, 21f);
        Module(root, m, new Vector3(-11.5f, 1.0f, 1.5f), alongZ, 2.0f, 19f);
        Module(root, m, new Vector3(12f, 2.2f, -1.5f), alongZ, 1.8f, 15f);

        // Docking nodes where they meet
        Node(root, m, new Vector3(-11.5f, 1.4f, -9.5f), 2.6f);
        Node(root, m, new Vector3(12f, 2.0f, -9.5f), 2.4f);

        // A tunnel from under the platform to the back module, and a support pylon
        Prim(PrimitiveType.Cylinder, "Tunnel", root, new Vector3(0f, -1.3f, -6.6f), alongZ, new Vector3(1.6f, 2.4f, 1.6f), m.white);
        Prim(PrimitiveType.Cylinder, "Pylon", root, new Vector3(0f, -4f, 0f), Quaternion.identity, new Vector3(1.2f, 3.5f, 1.2f), m.grey);
        Prim(PrimitiveType.Sphere, "Pylon Node", root, new Vector3(0f, -7.6f, 0f), Quaternion.identity, Vector3.one * 2.4f, m.white);

        // Right module ends in a truss and the two big vertical solar arrays (like the picture)
        Vector3 mast = new Vector3(12f, 2.2f, 10.5f);
        Prim(PrimitiveType.Cylinder, "Cone Adapter", root, new Vector3(12f, 2.2f, 6.8f), alongZ, new Vector3(2.4f, 0.6f, 2.4f), m.grey);
        Truss(root, m, new Vector3(12f, 2.2f, 7.4f), mast, 0.45f);
        Quaternion faceUs = Quaternion.LookRotation(new Vector3(-mast.x, 0f, -mast.z).normalized, Vector3.up);
        Prim(PrimitiveType.Cylinder, "Mast", root, mast, Quaternion.identity, new Vector3(0.3f, 19f, 0.3f), m.grey);
        SolarWing(root, m, mast + Vector3.up * 2.2f, faceUs, 4.8f, 15f);
        SolarWing(root, m, mast - Vector3.up * 2.2f, faceUs * Quaternion.Euler(0f, 0f, 180f), 4.8f, 15f);

        // Smaller solar wings sticking out from the side modules (face up to the Sun)
        foreach (float z in new[] { -4f, 6f })
            SolarWing(root, m, new Vector3(-13.6f, 1.0f, z), Quaternion.LookRotation(Vector3.up, Vector3.left), 2.6f, 8f);
        SolarWing(root, m, new Vector3(13.9f, 2.2f, -5f), Quaternion.LookRotation(Vector3.up, Vector3.right), 2.4f, 7f);

        // Overhead truss with radiators
        Truss(root, m, new Vector3(-14f, 9.5f, -6f), new Vector3(14f, 9.5f, -6f), 0.5f);
        Prim(PrimitiveType.Cylinder, "Truss Strut L", root, new Vector3(-11.5f, 5.5f, -6f), Quaternion.identity, new Vector3(0.35f, 4f, 0.35f), m.grey);
        Prim(PrimitiveType.Cylinder, "Truss Strut R", root, new Vector3(12f, 5.9f, -6f), Quaternion.identity, new Vector3(0.35f, 3.6f, 0.35f), m.grey);
        foreach (float x in new[] { -8f, -3f, 3f, 8f })
            Prim(PrimitiveType.Cube, "Radiator", root, new Vector3(x, 9.5f, -3.2f), Quaternion.Euler(10f, 0f, 0f),
                 new Vector3(3.2f, 0.05f, 5f), m.white);

        // Docked capsules (below the left module, on top of the back module)
        Capsule(root, m, new Vector3(-11.5f, -2.85f, 5f), Quaternion.identity, Vector3.forward);
        Capsule(root, m, new Vector3(-4f, 5.2f, -9.5f), Quaternion.Euler(180f, 0f, 0f), Vector3.right);

        Undo.RegisterCreatedObjectUndo(root.gameObject, "Space station");
    }

    internal static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale,
                           Material mat, bool keepCollider = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    // A pressurised module: white cylinder, grey bands, rounded ends, docking ports, some boxes.
    static void Module(Transform parent, Mats m, Vector3 center, Quaternion rot, float r, float length)
    {
        var t = new GameObject("Module").transform;
        t.SetParent(parent, false);
        t.localPosition = center;
        t.localRotation = rot;
        float d = 2f * r;
        Prim(PrimitiveType.Cylinder, "Hull", t, Vector3.zero, Quaternion.identity, new Vector3(d, length / 2f, d), m.white);
        int bands = Mathf.Max(2, Mathf.RoundToInt(length / 3.2f));
        for (int i = 0; i <= bands; i++)
        {
            float y = -length / 2f + length * i / bands;
            Prim(PrimitiveType.Cylinder, "Band", t, new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(d * 1.04f, 0.09f, d * 1.04f), m.grey);
        }
        foreach (float s in new[] { -1f, 1f })
        {
            Prim(PrimitiveType.Sphere, "End Dome", t, new Vector3(0f, s * length / 2f, 0f), Quaternion.identity, new Vector3(d, r * 0.7f, d), m.white);
            Prim(PrimitiveType.Cylinder, "Port", t, new Vector3(0f, s * (length / 2f + r * 0.35f), 0f), Quaternion.identity,
                 new Vector3(d * 0.45f, 0.25f, d * 0.45f), m.grey);
        }
        // equipment boxes and gold foil patches around the hull
        int boxes = Mathf.RoundToInt(length / 2.5f);
        for (int i = 0; i < boxes; i++)
        {
            float y = Mathf.Lerp(-length / 2f + 1f, length / 2f - 1f, (float)rng.NextDouble());
            float a = (float)rng.NextDouble() * 360f;
            Quaternion around = Quaternion.Euler(0f, a, 0f);
            Vector3 p = around * new Vector3(0f, 0f, r * 1.02f) + new Vector3(0f, y, 0f);
            bool gold = rng.NextDouble() < 0.4;
            Prim(PrimitiveType.Cube, gold ? "Foil" : "Box", t, p, around,
                 new Vector3(0.6f + (float)rng.NextDouble() * 0.8f, 0.5f + (float)rng.NextDouble() * 0.9f, 0.18f),
                 gold ? m.gold : m.dark);
        }
    }

    static void Node(Transform parent, Mats m, Vector3 pos, float d)
    {
        var t = new GameObject("Node").transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        Prim(PrimitiveType.Sphere, "Node Hull", t, Vector3.zero, Quaternion.identity, Vector3.one * d, m.white);
        Prim(PrimitiveType.Cylinder, "Node Ring", t, Vector3.zero, Quaternion.identity, new Vector3(d * 1.05f, 0.08f, d * 1.05f), m.grey);
        Prim(PrimitiveType.Cylinder, "Hatch", t, new Vector3(0f, d * 0.5f, 0f), Quaternion.identity, new Vector3(d * 0.4f, 0.15f, d * 0.4f), m.grey);
    }

    // A solar wing grows along local +Y from `root`, cells face local +Z / -Z.
    static void SolarWing(Transform parent, Mats m, Vector3 rootPos, Quaternion rot, float width, float length)
    {
        var t = new GameObject("Solar Wing").transform;
        t.SetParent(parent, false);
        t.localPosition = rootPos;
        t.localRotation = rot;
        Prim(PrimitiveType.Cube, "Boom", t, new Vector3(0f, length / 2f, 0f), Quaternion.identity, new Vector3(0.12f, length, 0.12f), m.grey);
        float colW = width / 2f - 0.08f;
        foreach (float s in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Cells", t, new Vector3(s * (colW / 2f + 0.08f), length / 2f + 0.3f, 0f), Quaternion.identity,
                 new Vector3(colW, length - 0.6f, 0.03f), m.solar);
        Prim(PrimitiveType.Cube, "Tip", t, new Vector3(0f, length, 0f), Quaternion.identity, new Vector3(width, 0.08f, 0.08f), m.grey);
        Prim(PrimitiveType.Cube, "Hinge", t, Vector3.zero, Quaternion.identity, new Vector3(0.5f, 0.3f, 0.3f), m.dark);
    }

    // A square lattice beam between two points.
    static void Truss(Transform parent, Mats m, Vector3 a, Vector3 b, float size)
    {
        var t = new GameObject("Truss").transform;
        t.SetParent(parent, false);
        Vector3 dir = b - a;
        float len = dir.magnitude;
        t.localPosition = (a + b) / 2f;
        t.localRotation = Quaternion.LookRotation(dir.normalized, Mathf.Abs(dir.normalized.y) > 0.9f ? Vector3.forward : Vector3.up);
        float h = size / 2f;
        foreach (Vector2 c in new[] { new Vector2(-h, -h), new Vector2(h, -h), new Vector2(-h, h), new Vector2(h, h) })
            Prim(PrimitiveType.Cube, "Longeron", t, new Vector3(c.x, c.y, 0f), Quaternion.identity, new Vector3(0.06f, 0.06f, len), m.grey);
        int bays = Mathf.Max(1, Mathf.RoundToInt(len / (size * 1.6f)));
        for (int i = 0; i <= bays; i++)
        {
            float z = -len / 2f + len * i / bays;
            Prim(PrimitiveType.Cube, "Frame", t, new Vector3(0f, -h, z), Quaternion.identity, new Vector3(size, 0.05f, 0.05f), m.grey);
            Prim(PrimitiveType.Cube, "Frame", t, new Vector3(0f, h, z), Quaternion.identity, new Vector3(size, 0.05f, 0.05f), m.grey);
            Prim(PrimitiveType.Cube, "Frame", t, new Vector3(-h, 0f, z), Quaternion.identity, new Vector3(0.05f, size, 0.05f), m.grey);
            Prim(PrimitiveType.Cube, "Frame", t, new Vector3(h, 0f, z), Quaternion.identity, new Vector3(0.05f, size, 0.05f), m.grey);
        }
    }

    // A small docked spacecraft: body, nose, two little solar wings.
    static void Capsule(Transform parent, Mats m, Vector3 pos, Quaternion rot, Vector3 wingAxis)
    {
        var t = new GameObject("Docked Capsule").transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localRotation = rot;
        Prim(PrimitiveType.Cylinder, "Service Module", t, new Vector3(0f, -1.2f, 0f), Quaternion.identity, new Vector3(2.0f, 1.1f, 2.0f), m.white);
        Prim(PrimitiveType.Cylinder, "Band", t, new Vector3(0f, -0.4f, 0f), Quaternion.identity, new Vector3(2.08f, 0.08f, 2.08f), m.grey);
        Prim(PrimitiveType.Sphere, "Descent Module", t, new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(1.9f, 1.6f, 1.9f), m.white);
        Prim(PrimitiveType.Cylinder, "Docking Probe", t, new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(0.5f, 0.3f, 0.5f), m.grey);
        Vector3 axis = rot * wingAxis;
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 dirLocal = Quaternion.Inverse(rot) * (axis * s);
            Quaternion wingRot = Quaternion.LookRotation(Vector3.Cross(dirLocal, Vector3.up).normalized, dirLocal);
            SolarWing(t, m, new Vector3(0f, -1.2f, 0f) + dirLocal * 1.0f, wingRot, 1.0f, 3.2f);
        }
    }

    // =================================================================================
    //  The deck: dress the 8 x 8 platform with the free "3D Scifi Kit Starter Kit"
    //  (Creepy Cat). Every piece is measured and fitted, so the kit's own sizes don't matter.
    // =================================================================================

    const string KitFolder = "Assets/Creepy_Cat";
    const float Half = 4f;                 // the platform is 8 x 8, top at y = 0

    static void BuildDeck(List<string> notes)
    {
        if (!AssetDatabase.IsValidFolder(KitFolder))
        {
            notes.Add("Sci-fi kit not found in Assets/Creepy_Cat: kept the plain platform.");
            return;
        }
        var root = new GameObject(Prefix + "Deck").transform;
        int converted = 0;

        // floor: 2 x 2 tiles, alternating patterns, top flush with the walkable platform
        GameObject floorA = Kit("Floor_Squared_01_6x6"), floorB = Kit("Floor_Squared_02_6x6");
        if (floorA != null)
        {
            for (int ix = 0; ix < 2; ix++)
                for (int iz = 0; iz < 2; iz++)
                {
                    GameObject tile = ((ix + iz) % 2 == 0 || floorB == null) ? floorA : floorB;
                    GameObject t = Place(tile, root, new Vector3(-2f + 4f * ix, 0f, -2f + 4f * iz), 0f, null, 4f);
                    AlignTop(t, 0.005f);
                }
            HidePlatformLook(notes);
            AddDeckBase(root);
        }

        // railings round the edge (two pieces per side), kept low so they don't block the view
        GameObject fence = Kit("Fence_Long_01");
        if (fence != null)
        {
            float e = Half - 0.1f;
            var corners = new[] { new Vector3(-e, 0, -e), new Vector3(e, 0, -e), new Vector3(e, 0, e), new Vector3(-e, 0, e) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % 4], mid = (a + b) / 2f;
                FitBetween(fence, root, a, mid, 0f, 1.1f);
                FitBetween(fence, root, mid, b, 0f, 1.1f);
            }
        }

        // Only the floor and the railings are kept: no columns, beams, consoles or props,
        // so the back is uncluttered and nothing blocks the view of the Earth.

        // the kit ships with Built-in materials (pink in URP): convert all of them, screens included
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { KitFolder }))
            if (ConvertToUrp(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)))) converted++;

        Undo.RegisterCreatedObjectUndo(root.gameObject, "Deck");
        notes.Add("Deck: sci-fi floor and railings from the Sci-fi Kit" +
                  (converted > 0 ? "; converted " + converted + " kit materials to URP." : "."));
    }

    internal static GameObject Kit(string prefabName)
    {
        foreach (string guid in AssetDatabase.FindAssets(prefabName + " t:Prefab", new[] { KitFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == prefabName) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    internal static Bounds WorldBounds(GameObject go)
    {
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // Put a prefab with its footprint centred on (pos.x, pos.z) and its bottom at pos.y,
    // scaled uniformly to a target height or a target footprint (largest of width/depth).
    internal static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw, float? height, float? footprint)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
        Bounds b = WorldBounds(go);
        float k = 1f;
        if (height.HasValue && b.size.y > 1e-4f) k = height.Value / b.size.y;
        else if (footprint.HasValue) k = footprint.Value / Mathf.Max(1e-4f, Mathf.Max(b.size.x, b.size.z));
        go.transform.localScale *= k;
        b = WorldBounds(go);
        go.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        return go;
    }

    // Stretch a long piece (railing, beam, pipes) from a to b along its own long axis,
    // bottom at `bottom`, and squash it if it's taller than maxHeight.
    internal static GameObject FitBetween(GameObject prefab, Transform parent, Vector3 a, Vector3 b, float bottom, float maxHeight)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Bounds b0 = WorldBounds(go);
        bool longIsX = b0.size.x >= b0.size.z;
        Vector3 d = b - a; d.y = 0f;
        float ang = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;     // angle of the segment from +Z
        go.transform.rotation = Quaternion.Euler(0f, longIsX ? ang - 90f : ang, 0f) * go.transform.rotation;

        float len = longIsX ? b0.size.x : b0.size.z;
        Vector3 s = go.transform.localScale;
        float k = d.magnitude / Mathf.Max(1e-4f, len);
        // scale along the piece's own long axis (local x or z of the root)
        if (longIsX) s.x *= k; else s.z *= k;
        if (b0.size.y > maxHeight) s.y *= maxHeight / b0.size.y;
        go.transform.localScale = s;

        Bounds bb = WorldBounds(go);
        Vector3 mid = (a + b) / 2f;
        go.transform.position += new Vector3(mid.x - bb.center.x, bottom - bb.min.y, mid.z - bb.center.z);
        return go;
    }

    internal static void AlignTop(GameObject go, float y)
    {
        Bounds b = WorldBounds(go);
        go.transform.position += new Vector3(0f, y - b.max.y, 0f);
    }

    internal static void AlignBottomOn(GameObject go, float y)
    {
        Bounds b = WorldBounds(go);
        go.transform.position += new Vector3(0f, y - b.min.y, 0f);
    }

    /// <summary>A solid block under the deck, 3 m deep, so the platform looks like a real structure from
    /// any angle and nothing can slip underneath its floor.</summary>
    public static void AddDeckBase(Transform parent)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatFolder + "/StationDark.mat");
        GameObject b = Prim(PrimitiveType.Cube, "Deck Base", parent, new Vector3(0f, -1.53f, 0f), Quaternion.identity,
                            new Vector3(2f * Half + 0.06f, 3f, 2f * Half + 0.06f), mat, true);
        Undo.RegisterCreatedObjectUndo(b, "Deck base");
    }

    // Keep the platform's colliders (you walk on them and the low walls stop you) but hide its plain look.
    static void HidePlatformLook(List<string> notes)
    {
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude))
        {
            if (go.name != "Platform") continue;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Undo.RecordObject(r, "Hide platform look");
                r.enabled = false;
            }
            notes.Add("Platform: kept its colliders, hid its grey boxes under the new floor.");
        }
    }

    // Built-in Standard -> URP Lit, keeping textures, colours, normal/metallic/emission/occlusion maps.
    internal static bool ConvertToUrp(Material m)
    {
        if (m == null || m.shader == null || !AssetDatabase.Contains(m)) return false;
        string sn = m.shader.name;
        bool urpOk = sn.StartsWith("Universal Render Pipeline") || sn.StartsWith("Shader Graphs") ||
                     sn.StartsWith("TextMeshPro") || sn.StartsWith("Sprites") || sn.StartsWith("UI/") || sn.StartsWith("Skybox");
        if (urpOk && m.shader.isSupported) return false;
        bool builtIn = sn.StartsWith("Standard") || sn.StartsWith("Legacy Shaders") || sn.StartsWith("Unlit/") ||
                       sn.StartsWith("Mobile/") || sn.StartsWith("Particles/") || sn == "Hidden/InternalErrorShader";
        if (!builtIn && m.shader.isSupported) return false;      // a custom shader that works: leave it

        // Unlit / screen / particle materials -> URP Unlit (screens on the consoles were pink)
        bool unlit = sn.Contains("Unlit") || sn.StartsWith("Particles/") || sn.Contains("Self-Illumin");
        if (unlit) return ConvertToUrpUnlit(m, sn.Contains("Transparent") || sn.StartsWith("Particles/"));

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return false;

        Texture main = Tex(m, "_MainTex"), bump = Tex(m, "_BumpMap"), metal = Tex(m, "_MetallicGlossMap"),
                emis = Tex(m, "_EmissionMap"), occ = Tex(m, "_OcclusionMap");
        Color col = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        Color emisC = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
        float metallic = Flt(m, "_Metallic", 0f), gloss = Flt(m, "_Glossiness", 0.5f), glossScale = Flt(m, "_GlossMapScale", 1f);
        float bumpScale = Flt(m, "_BumpScale", 1f), cutoff = Flt(m, "_Cutoff", 0.5f), mode = Flt(m, "_Mode", 0f);
        Vector2 tiling = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
        Vector2 offset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
        bool emissionOn = m.IsKeywordEnabled("_EMISSION");

        Undo.RecordObject(m, "Convert material to URP");
        m.shader = lit;
        m.shaderKeywords = new string[0];
        m.SetTexture("_BaseMap", main);
        m.SetTextureScale("_BaseMap", tiling);
        m.SetTextureOffset("_BaseMap", offset);
        m.SetColor("_BaseColor", col);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", metal != null ? glossScale : gloss);
        if (bump != null) { m.SetTexture("_BumpMap", bump); m.SetFloat("_BumpScale", bumpScale); m.EnableKeyword("_NORMALMAP"); }
        if (metal != null) { m.SetTexture("_MetallicGlossMap", metal); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
        if (occ != null) { m.SetTexture("_OcclusionMap", occ); m.EnableKeyword("_OCCLUSIONMAP"); }
        if (emissionOn && (emis != null || emisC.maxColorComponent > 0.01f))
        {
            m.SetTexture("_EmissionMap", emis);
            m.SetColor("_EmissionColor", emisC);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (mode == 1f)          // cutout
        {
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", cutoff); m.EnableKeyword("_ALPHATEST_ON");
        }
        else if (mode >= 2f)     // fade / transparent
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
        return true;
    }

    static bool ConvertToUrpUnlit(Material m, bool transparent)
    {
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) return false;
        Texture main = Tex(m, "_MainTex");
        Color col = m.HasProperty("_Color") ? m.GetColor("_Color") : (m.HasProperty("_TintColor") ? m.GetColor("_TintColor") : Color.white);
        Vector2 tiling = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
        Vector2 offset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;

        Undo.RecordObject(m, "Convert material to URP Unlit");
        m.shader = unlit;
        m.shaderKeywords = new string[0];
        m.SetTexture("_BaseMap", main);
        m.SetTextureScale("_BaseMap", tiling);
        m.SetTextureOffset("_BaseMap", offset);
        m.SetColor("_BaseColor", col);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
        return true;
    }

    static Texture Tex(Material m, string p) { return m.HasProperty(p) ? m.GetTexture(p) : null; }
    static float Flt(Material m, string p, float def) { return m.HasProperty(p) ? m.GetFloat(p) : def; }

    // =================================================================================
    //  The menu console
    // =================================================================================

    static MainMenu BuildMenu(Mats m)
    {
        var root = new GameObject(Prefix + "Main Menu").transform;
        root.position = new Vector3(0f, 0f, 2.8f);       // on the platform, in front of the player
        var menu = root.gameObject.AddComponent<MainMenu>();

        // pedestal
        Prim(PrimitiveType.Cylinder, "Pedestal", root, new Vector3(0f, 0.15f, 0.15f), Quaternion.identity, new Vector3(0.7f, 0.15f, 0.5f), m.dark, true);

        // title above and behind the console
        menu.title = Text(root, "Title", new Vector3(0f, 4.4f, 1.6f), new Vector2(7.5f, 1.1f), 12f,
                          TextAlignmentOptions.Center, Color.white, true);
        menu.title.enableVertexGradient = true;
        menu.title.colorGradient = new VertexGradient(Color.white, Color.white,
                                                      new Color(0.45f, 0.85f, 1f), new Color(0.45f, 0.85f, 1f));
        menu.subtitle = Text(root, "Subtitle", new Vector3(0f, 3.8f, 1.6f), new Vector2(6f, 0.38f), 4f,
                             TextAlignmentOptions.Center, new Color(0.75f, 0.85f, 0.95f), false);

        // ---- main panel ----
        var panel = new GameObject("Menu Panel").transform;
        panel.SetParent(root, false);
        menu.menuPanel = panel.gameObject;
        Prim(PrimitiveType.Cube, "Backplate", panel, new Vector3(0f, 1.3f, 0.06f), Quaternion.identity, new Vector3(2.7f, 2.1f, 0.06f), m.console, true);
        Prim(PrimitiveType.Cube, "Glow Strip", panel, new Vector3(0f, 2.37f, 0.04f), Quaternion.identity, new Vector3(2.7f, 0.035f, 0.08f), m.glow);
        Prim(PrimitiveType.Cube, "Glow Strip", panel, new Vector3(0f, 0.23f, 0.04f), Quaternion.identity, new Vector3(2.7f, 0.035f, 0.08f), m.glow);
        menu.hint = Text(panel, "Hint", new Vector3(0f, 2.52f, 0.02f), new Vector2(3.4f, 0.2f), 1.6f,
                         TextAlignmentOptions.Center, new Color(0.6f, 0.75f, 0.9f), false);

        menu.startButton = Button(panel, m, "start", new Vector3(0f, 2.03f, 0f), new Vector2(2.2f, 0.42f),
                                  new Color(0.10f, 0.42f, 0.20f), new Color(0.20f, 0.80f, 0.40f));
        menu.sourceButton = Button(panel, m, "source", new Vector3(0f, 1.55f, 0f), new Vector2(2.2f, 0.34f),
                                   new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f));
        menu.tutorialButton = Button(panel, m, "tutorial", new Vector3(0f, 1.15f, 0f), new Vector2(2.2f, 0.34f),
                                     new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f));
        menu.languageButton = Button(panel, m, "language", new Vector3(0f, 0.75f, 0f), new Vector2(2.2f, 0.34f),
                                     new Color(0.30f, 0.22f, 0.50f), new Color(0.58f, 0.45f, 1f));
        menu.sourceInfo = Text(panel, "Source Info", new Vector3(0f, 0.42f, 0.02f), new Vector2(2.4f, 0.22f), 1.4f,
                               TextAlignmentOptions.Center, new Color(0.7f, 0.82f, 0.95f), false);
        MissionControlBuilder.AddMissionControlButton(menu, m);   // MISSION CONTROL VIEW, and makes room for it

        // ---- tutorial panel (placeholder) ----
        var tut = new GameObject("Tutorial Panel").transform;
        tut.SetParent(root, false);
        menu.tutorialPanel = tut.gameObject;
        Prim(PrimitiveType.Cube, "Backplate", tut, new Vector3(0f, 1.45f, 0.06f), Quaternion.identity, new Vector3(3.4f, 2.4f, 0.06f), m.console, true);
        Prim(PrimitiveType.Cube, "Glow Strip", tut, new Vector3(0f, 2.67f, 0.04f), Quaternion.identity, new Vector3(3.4f, 0.035f, 0.08f), m.glow);
        menu.tutorialTitle = Text(tut, "Tutorial Title", new Vector3(0f, 2.42f, 0.02f), new Vector2(3f, 0.32f), 3f,
                                  TextAlignmentOptions.Center, new Color(0.45f, 0.85f, 1f), true);
        menu.tutorialBody = Text(tut, "Tutorial Body", new Vector3(0f, 1.5f, 0.02f), new Vector2(3.0f, 1.45f), 1.6f,
                                 TextAlignmentOptions.TopLeft, Color.white, false);
        menu.backButton = Button(tut, m, "back", new Vector3(0f, 0.55f, 0f), new Vector2(1.2f, 0.32f),
                                 new Color(0.16f, 0.32f, 0.55f), new Color(0.30f, 0.62f, 1f));
        tut.gameObject.SetActive(false);

        menu.simulatorScene = Path.GetFileNameWithoutExtension(SimulatorScenePath);
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Main menu");

        // show the English labels in the editor right away
        menu.title.text = "EOSAT-1 SIMULATOR";
        menu.subtitle.text = "Mission visualisation  |  GNG 1103";
        menu.hint.text = "Left stick: walk   Right stick: turn   Trigger: select";
        menu.startButton.label.text = "START";
        menu.sourceButton.label.text = "DATA: RECORDED FILE";
        menu.tutorialButton.label.text = "TUTORIAL";
        menu.missionControlButton.label.text = "MISSION CONTROL VIEW";
        menu.languageButton.label.text = "LANGUAGE: ENGLISH";
        menu.backButton.label.text = "BACK";
        menu.sourceInfo.text = "Plays the recorded mission: pause, speed and breakpoints.";
        menu.tutorialTitle.text = "TUTORIAL";
        menu.tutorialBody.text = "Full tutorial coming soon.";
        return menu;
    }

    internal static MenuButton Button(Transform parent, Mats m, string id, Vector3 pos, Vector2 size, Color baseC, Color hoverC)
    {
        var go = new GameObject("Button " + id);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(size.x, size.y, 0.06f);

        GameObject body = Prim(PrimitiveType.Cube, "Body", go.transform, Vector3.zero, Quaternion.identity,
                               new Vector3(size.x, size.y, 0.06f), m.button);
        var b = go.AddComponent<MenuButton>();
        b.id = id;
        b.body = body.GetComponent<Renderer>();
        b.baseColor = baseC;
        b.hoverColor = hoverC;
        b.label = Text(go.transform, "Label", new Vector3(0f, 0f, -0.035f), new Vector2(size.x - 0.2f, size.y - 0.08f), 3f,
                       TextAlignmentOptions.Center, Color.white, true);
        return b;
    }

    internal static TextMeshPro Text(Transform parent, string name, Vector3 pos, Vector2 size, float maxFont,
                            TextAlignmentOptions align, Color color, bool bold)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;           // fits the text inside its box
        t.fontSizeMin = 0.1f;
        t.fontSizeMax = maxFont;
        t.alignment = align;
        t.color = color;
        if (bold) t.fontStyle = FontStyles.Bold;
        t.text = name;
        return t;
    }

    // =================================================================================
    //  Player and build settings
    // =================================================================================

    static void SetUpPlayer(List<string> notes)
    {
        XROrigin origin = Object.FindAnyObjectByType<XROrigin>();
        if (origin == null) { notes.Add("No XR Origin found: add one, then run this again for walking and pointing."); return; }

        Undo.RecordObject(origin.transform, "Place player");
        origin.transform.SetPositionAndRotation(new Vector3(0f, 0f, -2.0f), Quaternion.identity);   // backed up from the console

        Camera cam = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>();
        if (cam != null)
        {
            Undo.RecordObject(cam, "Camera range");
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 5000f;                    // the Earth is ~600 units away
        }

        var loco = origin.GetComponent<PlatformLocomotion>();
        if (loco == null) loco = Undo.AddComponent<PlatformLocomotion>(origin.gameObject);
        loco.viewCamera = cam;
        loco.body = origin.GetComponent<CharacterController>();

        var ptr = origin.GetComponent<MenuPointer>();
        if (ptr == null) ptr = Undo.AddComponent<MenuPointer>(origin.gameObject);
        ptr.viewCamera = cam;
        notes.Add("Player: walking (PlatformLocomotion) and pointing (MenuPointer) added to '" + origin.name + "'.");
    }

    static void AddScenesToBuild(Scene intro, List<string> notes)
    {
        var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(intro.path, true) };
        bool hasSim = false;
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.path == intro.path) continue;
            if (s.path == SimulatorScenePath) hasSim = true;
            list.Add(s);
        }
        if (!hasSim && File.Exists(SimulatorScenePath)) list.Add(new EditorBuildSettingsScene(SimulatorScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        notes.Add("Build Settings: " + intro.name + " first, then the simulator scene.");
    }
}
#endif
