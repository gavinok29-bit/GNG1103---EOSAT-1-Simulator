#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

// Turns on what the pause menu's AR view needs from the Unity OpenXR Meta package
// (com.unity.xr.meta-openxr) for real headset passthrough:
//
//   Tools > EOSAT-1 > Set Up Passthrough (Meta OpenXR)
//       In Project Settings > XR Plug-in Management > OpenXR, enables
//         * Meta Quest: Session
//         * Meta Quest: Camera (Passthrough)
//         * Composition Layers Support (if this OpenXR version has it; passthrough is a composition layer)
//       on the Windows, Mac, Linux tab (Quest Link, Play mode) and, if the project already targets
//       Meta Quest on Android, on the Android tab too.
//
// It runs by itself once per computer when the package is first imported. The scene needs nothing:
// PassthroughView adds the AR Session and AR Camera Manager at runtime.
// Also needed for Link: in the Meta Horizon Link app, Settings > Developer: enable
// "Developer runtime features", then "Pass-through over Meta Horizon Link".
[InitializeOnLoad]
public static class PassthroughSetup
{
    const string SessionFeature = "UnityEngine.XR.OpenXR.Features.Meta.ARSessionFeature";
    const string CameraFeature = "UnityEngine.XR.OpenXR.Features.Meta.ARCameraFeature";
    const string MetaQuestSupport = "UnityEngine.XR.OpenXR.Features.MetaQuestSupport.MetaQuestFeature";

    static string DoneKey { get { return "EOSAT.PassthroughSetupDone." + Application.dataPath; } }

    static PassthroughSetup()
    {
        if (EditorPrefs.GetBool(DoneKey, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (FindFeature(BuildTargetGroup.Standalone, CameraFeature) == null) return;   // package not imported yet
            Debug.Log(Apply());
            EditorPrefs.SetBool(DoneKey, true);
        };
    }

    [MenuItem("Tools/EOSAT-1/Set Up Passthrough (Meta OpenXR)")]
    public static void MenuItem()
    {
        string report = Apply();
        Debug.Log(report);
        EditorUtility.DisplayDialog("Passthrough setup", report, "OK");
    }

    public static string Apply()
    {
        var sb = new StringBuilder("Passthrough setup (Meta OpenXR):\n");
        if (FindFeature(BuildTargetGroup.Standalone, CameraFeature) == null)
        {
            sb.Append("  The Unity OpenXR Meta package (com.unity.xr.meta-openxr) isn't installed or hasn't finished importing.\n" +
                      "  It is listed in Packages/manifest.json; let the Package Manager resolve it, then run this again.");
            return sb.ToString();
        }

        var targets = new List<BuildTargetGroup> { BuildTargetGroup.Standalone };
        OpenXRFeature quest = FindFeature(BuildTargetGroup.Android, MetaQuestSupport);
        if (quest != null && quest.enabled) targets.Add(BuildTargetGroup.Android);

        foreach (BuildTargetGroup g in targets)
        {
            sb.Append("  ").Append(g == BuildTargetGroup.Standalone ? "Windows, Mac, Linux" : "Android").Append(":\n");
            Enable(g, SessionFeature, sb);
            Enable(g, CameraFeature, sb);
            // XR Composition Layers draws the passthrough layer; newer OpenXR plug-ins gate it behind this feature
            OpenXRSettings s = OpenXRSettings.GetSettingsForBuildTargetGroup(g);
            if (s != null)
                foreach (OpenXRFeature f in s.GetFeatures())
                    if (f != null && f.GetType().Name.Contains("CompositionLayers")) Enable(f, sb);
        }
        AssetDatabase.SaveAssets();
        if (!targets.Contains(BuildTargetGroup.Android))
            sb.Append("  Android: skipped (Meta Quest Support isn't on). For a Quest build, enable it and run this again.\n");
        sb.Append("  For Quest Link: Meta Horizon Link app > Settings > Developer > Developer runtime features, then Pass-through over Meta Horizon Link.");
        return sb.ToString();
    }

    static OpenXRFeature FindFeature(BuildTargetGroup group, string typeName)
    {
        OpenXRSettings s = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (s == null) return null;
        foreach (OpenXRFeature f in s.GetFeatures())
            if (f != null && f.GetType().FullName == typeName) return f;
        return null;
    }

    static void Enable(BuildTargetGroup group, string typeName, StringBuilder sb)
    {
        OpenXRFeature f = FindFeature(group, typeName);
        if (f == null) { sb.Append("    ").Append(typeName).Append(": not found\n"); return; }
        Enable(f, sb);
    }

    static void Enable(OpenXRFeature f, StringBuilder sb)
    {
        sb.Append("    ").Append(f.GetType().Name).Append(f.enabled ? ": already on\n" : ": turned on\n");
        if (f.enabled) return;
        f.enabled = true;
        EditorUtility.SetDirty(f);
    }
}
#endif
