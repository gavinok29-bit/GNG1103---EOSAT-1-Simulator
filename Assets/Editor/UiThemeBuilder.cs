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
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();

        int missing = 0;
        foreach (Object o in new Object[] { theme.panel, theme.outline, theme.shadow, theme.pill, theme.pillOutline, theme.alert, theme.click, theme.back })
            if (o == null) missing++;
        return (created ? "Created " : "Updated ") + AssetPath + " from Lean GUI" +
               (missing > 0 ? " (" + missing + " sprites/sounds not found)." : ": all sprites and sounds found.");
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
