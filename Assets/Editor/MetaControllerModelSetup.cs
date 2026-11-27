using System.IO;
using UnityEditor;
using UnityEngine;

// =====================================================================================
//  MetaControllerModelSetup — copies the Meta XR SDK's Quest Touch Plus controller models into
//  Resources (as prefabs), so MetaControllerModel can load them at run time.
//
//  Runs by itself whenever the scripts reload and a prefab is missing; also
//  Tools > EOSAT-1 > Rebuild Meta Controller Models to make them again.
// =====================================================================================

[InitializeOnLoad]
static class MetaControllerModelSetup
{
    const string Folder = "Packages/com.meta.xr.sdk.core/Meshes/MetaQuestTouchPlus/";
    const string OutFolder = "Assets/EOSAT/Resources";

    static MetaControllerModelSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (!Exists(false) || !Exists(true)) Build();
        };
    }

    static string OutPath(bool right) { return OutFolder + "/" + MetaControllerModel.ResourceName(right) + ".prefab"; }
    static bool Exists(bool right) { return File.Exists(OutPath(right)); }

    [MenuItem("Tools/EOSAT-1/Rebuild Meta Controller Models")]
    static void Build()
    {
        foreach (bool right in new[] { false, true })
        {
            string side = right ? "Right" : "Left";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "MetaQuestTouchPlus_" + side + ".fbx");
            var anim = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                Folder + "Animation/MetaQuestTouchPlus" + side + "Animation.controller");
            if (fbx == null)
            {
                Debug.LogWarning("MetaControllerModelSetup: the Meta XR Core SDK's Quest Touch Plus model wasn't found; " +
                                 "the controllers keep the old model.");
                return;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = MetaControllerModel.ResourceName(right);
            Animator a = go.GetComponent<Animator>();
            if (a == null) a = go.AddComponent<Animator>();
            a.runtimeAnimatorController = anim;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.name.Contains("batteryIndicator")) r.enabled = false;   // nothing drives it
            }

            Directory.CreateDirectory(OutFolder);
            PrefabUtility.SaveAsPrefabAsset(go, OutPath(right));
            Object.DestroyImmediate(go);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("MetaControllerModelSetup: Quest Touch Plus controller models saved in " + OutFolder + ".");
    }
}
