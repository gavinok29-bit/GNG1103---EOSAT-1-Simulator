#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// =====================================================================================
//  Tools > EOSAT-1 > Create UI Theme (Lean GUI)
//
//  Makes (or refreshes) Assets/EOSAT/Resources/UiTheme.asset from the Lean GUI asset's
//  sprites and sounds, which every menu, panel and card then uses (see UiTheme / LeanSkin).
//  Run it again after moving or re-importing Lean GUI.
// =====================================================================================

public static class UiThemeBuilder
{
    const string AssetPath = "Assets/EOSAT/Resources/UiTheme.asset";
    const string LeanFolder = "Assets/Plugins/CW/LeanGUI";

    [MenuItem("Tools/EOSAT-1/Create UI Theme (Lean GUI)")]
    public static void BuildMenuItem()
    {
        string r = Build();
        Debug.Log(r);
        EditorUtility.DisplayDialog("EOSAT-1 UI Theme", r, "OK");
    }

    public static string Build()
    {
        if (!AssetDatabase.IsValidFolder(LeanFolder)) return "Lean GUI not found in " + LeanFolder + ".";
        var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(AssetPath);
        bool created = theme == null;
        if (created)
        {
            if (!AssetDatabase.IsValidFolder("Assets/EOSAT/Resources")) AssetDatabase.CreateFolder("Assets/EOSAT", "Resources");
            theme = ScriptableObject.CreateInstance<UiTheme>();
            AssetDatabase.CreateAsset(theme, AssetPath);
        }
        theme.panel = FindSprite("Round10");
        theme.outline = FindSprite("Round10_Thickness5");
        theme.shadow = FindSprite("Round10_Blur10");
        theme.pill = FindSprite("Round50");
        theme.pillOutline = FindSprite("Round50_Thickness5");
        theme.alert = FindSprite("AlertA");
        theme.click = FindClip("Click");
        theme.back = FindClip("Back");
        string packs = AddPacks(theme);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();

        int missing = 0;
        foreach (Object o in new Object[] { theme.panel, theme.outline, theme.shadow, theme.pill, theme.pillOutline, theme.alert, theme.click, theme.back })
            if (o == null) missing++;
        return (created ? "Created " : "Updated ") + AssetPath + " from Lean GUI" +
               (missing > 0 ? " (" + missing + " sprites/sounds not found)." : ": all sprites and sounds found.") +
               "\n" + packs;
    }

    // ---- the two GUI packs: SCI FI UI Elements (panels) and Layer Lab GUI-BasicButtonPack (buttons) ----

    const string SciFiFrame = "Assets/SCI FI UI Elements/Panel-1.png";
    // the GROUND TRACK panel's cut-corner look: made from the pack's Panel-4 (outline) and Panel-5 (shape,
    // made solid), with slice borders for the cut corner
    const string SciFiCutFrame = "Assets/EOSAT/UI/SciFiFrame.png";
    const string SciFiCutFill = "Assets/EOSAT/UI/SciFiFill.png";
    const string ButtonFolder = "Assets/Layer Lab/GUI-BasicButtonPack/PNG/Square";

    // Each square button's main colour (sampled from the images), used to pick the closest one for a button.
    static readonly (string file, Color color)[] ButtonColours =
    {
        ("Button_Square_Black", new Color(0.11f, 0.12f, 0.17f)), ("Button_Square_Navy", new Color(0.21f, 0.30f, 0.66f)),
        ("Button_Square_Blue", new Color(0.27f, 0.39f, 1.00f)), ("Button_Square_Sky", new Color(0.05f, 0.77f, 0.97f)),
        ("Button_Square_Teal", new Color(0.01f, 0.87f, 0.71f)), ("Button_Square_Green", new Color(0.19f, 0.93f, 0.17f)),
        ("Button_Square_Yellow", new Color(1.00f, 0.85f, 0.14f)), ("Button_Square_Orange", new Color(1.00f, 0.50f, 0.14f)),
        ("Button_Square_Red", new Color(1.00f, 0.28f, 0.29f)), ("Button_Square_Rose", new Color(1.00f, 0.35f, 0.61f)),
        ("Button_Square_Pink", new Color(1.00f, 0.36f, 0.89f)), ("btn_Plum", new Color(0.77f, 0.27f, 1.00f)),
        ("Button_Square_Purple", new Color(0.53f, 0.27f, 1.00f)), ("Button_Square_DarkGray", new Color(0.32f, 0.31f, 0.31f)),
        ("Button_Square_Gray", new Color(0.35f, 0.35f, 0.46f)), ("Button_Square_LightGray", new Color(0.56f, 0.56f, 0.56f)),
        ("Button_Square_OffWhite", new Color(0.94f, 0.94f, 0.94f)),
    };

    static string AddPacks(UiTheme theme)
    {
        theme.sciFiFrame = AssetDatabase.LoadAssetAtPath<Sprite>(SciFiFrame);
        theme.sciFiCutFrame = AssetDatabase.LoadAssetAtPath<Sprite>(SciFiCutFrame);
        theme.sciFiCutFill = AssetDatabase.LoadAssetAtPath<Sprite>(SciFiCutFill);
        theme.labelFrame = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/SCI FI UI Elements/Button-1.png");
        var list = new System.Collections.Generic.List<UiTheme.ButtonSkin>();
        foreach (var (file, color) in ButtonColours)
        {
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonFolder + "/" + file + ".png");
            if (s != null) list.Add(new UiTheme.ButtonSkin { name = file.Replace("Button_Square_", "").Replace("btn_", ""), sprite = s, color = color });
        }
        theme.buttons = list.ToArray();
        return (theme.sciFiFrame != null ? "Panels: SCI FI UI Elements frame found." : "Panels: " + SciFiFrame + " not found (Lean GUI look).") +
               "\nButtons: " + list.Count + " GUI-BasicButtonPack buttons found.";
    }

    static Sprite FindSprite(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:Sprite", new[] { LeanFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == name) return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        return null;
    }

    static AudioClip FindClip(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:AudioClip", new[] { LeanFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == name) return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
        return null;
    }
}
#endif
