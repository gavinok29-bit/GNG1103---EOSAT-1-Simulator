using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;

// =====================================================================================
//  XRRenderModeFix — keeps the PC (Quest Link) OpenXR render mode on Multi-pass.
//
//  The project's custom shaders (Earth, menus, panels) don't support Single Pass Instanced:
//  in that mode they only draw into the LEFT eye. The Meta Project Setup Tool suggests
//  switching to Single Pass Instanced, so this checks it every time the scripts reload and
//  sets it back. Tools > EOSAT-1 > Fix VR Render Mode does it by hand.
// =====================================================================================

[InitializeOnLoad]
static class XRRenderModeFix
{
    static XRRenderModeFix()
    {
        EditorApplication.delayCall += () => Apply(false);
    }

    [MenuItem("Tools/EOSAT-1/Fix VR Render Mode (Multi-pass)")]
    static void ApplyMenu() { Apply(true); }

    static void Apply(bool log)
    {
        OpenXRSettings s = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
        if (s == null) return;
        if (s.renderMode == OpenXRSettings.RenderMode.MultiPass)
        {
            if (log) Debug.Log("XRRenderModeFix: the VR render mode is already Multi-pass.");
            return;
        }
        s.renderMode = OpenXRSettings.RenderMode.MultiPass;
        EditorUtility.SetDirty(s);
        AssetDatabase.SaveAssets();
        Debug.Log("XRRenderModeFix: set the PC VR render mode to Multi-pass (Single Pass Instanced " +
                  "only drew the custom shaders in the left eye).");
    }
}
