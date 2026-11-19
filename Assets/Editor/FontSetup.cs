#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

// =====================================================================================
//  Tools > EOSAT-1 > Use Conthrax For All Text
//
//  Makes a TextMesh Pro font asset from Assets/EOSAT/Fonts/Conthrax-SemiBold.otf and uses it
//  everywhere:
//    * sets it as TextMesh Pro's default font, so every text the scripts create at runtime
//      (info panels, menus, labels, tutorial, warnings...) uses it
//    * swaps it into every text already saved in the intro, simulator and mission control scenes
//    * keeps the old default (LiberationSans SDF) as a fallback for any character Conthrax lacks
//  The font asset is dynamic: characters are added as they're needed (French accents included).
//  To go back, set TMP Settings > Default Font Asset to LiberationSans SDF and run this
//  again after pointing FontPath at another font.
// =====================================================================================

public static class FontSetup
{
    const string FontPath = "Assets/EOSAT/Fonts/Conthrax-SemiBold.otf";
    const string AssetPath = "Assets/EOSAT/Fonts/Conthrax-SemiBold SDF.asset";
    static readonly string[] Scenes =
    {
        "Assets/StartingScreen.unity", "Assets/Scenes/SampleScene.unity", "Assets/MissionControl.unity"
    };

    [MenuItem("Tools/EOSAT-1/Use Conthrax For All Text")]
    public static void MenuItem()
    {
        string r = Apply();
        Debug.Log(r);
        EditorUtility.DisplayDialog("EOSAT-1 Font", r, "OK");
    }

    public static string Apply()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) return "Save your open scene first, then run this again.";
        var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (font == null) return "Can't find " + FontPath + ".";

        TMP_FontAsset fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
        TMP_FontAsset oldDefault = TMP_Settings.defaultFontAsset;
        if (fa == null)
        {
            fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                                               AtlasPopulationMode.Dynamic, true);
            fa.name = "Conthrax-SemiBold SDF";
            AssetDatabase.CreateAsset(fa, AssetPath);
            fa.atlasTextures[0].name = "Conthrax-SemiBold Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = "Conthrax-SemiBold Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
        }
        // Everything the project shows: ASCII, French accents, and the symbols the readouts use.
        string chars = "";
        for (int c = 32; c < 127; c++) chars += (char)c;
        chars += "ÀÂÄÇÉÈÊËÎÏÔÖÙÛÜŸàâäçéèêëîïôöùûüÿœŒ«»°±×·…–—’‘“”•→←↑↓";
        string missing;
        fa.TryAddCharacters(chars, out missing);

        // Fall back to the old default for anything Conthrax doesn't have.
        if (oldDefault != null && oldDefault != fa)
        {
            if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMP_FontAsset>();
            if (!fa.fallbackFontAssetTable.Contains(oldDefault)) fa.fallbackFontAssetTable.Add(oldDefault);
        }
        EditorUtility.SetDirty(fa);

        // TMP default font
        var settings = Resources.Load<TMP_Settings>("TMP Settings");
        if (settings != null)
        {
            var so = new SerializedObject(settings);
            so.FindProperty("m_defaultFontAsset").objectReferenceValue = fa;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
        }
        AssetDatabase.SaveAssets();

        // Texts already saved in the scenes
        SceneSetup[] before = EditorSceneManager.GetSceneManagerSetup();
        int changed = 0;
        foreach (string path in Scenes)
        {
            if (!System.IO.File.Exists(path)) continue;
            Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int n = 0;
            foreach (GameObject root in s.GetRootGameObjects())
                foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t.font == fa) continue;
                    t.font = fa;
                    t.fontSharedMaterial = fa.material;
                    EditorUtility.SetDirty(t);
                    n++;
                }
            if (n > 0) { EditorSceneManager.MarkSceneDirty(s); EditorSceneManager.SaveScene(s); }
            changed += n;
        }
        if (before.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(before);

        return "Conthrax-SemiBold is now the default TextMesh Pro font (" + AssetPath + "), and " + changed +
               " saved texts in the scenes use it." +
               (string.IsNullOrEmpty(missing) ? "" : "\nNot in Conthrax (shown with the fallback font): " + missing);
    }
}
#endif
