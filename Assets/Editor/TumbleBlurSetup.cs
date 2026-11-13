#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// =====================================================================================
//  Tools > EOSAT-1 > Add Tumble Blur To Renderers
//  Adds TumbleBlurFeature (the strong tumbling-mode blur) to every URP renderer in
//  Assets/Settings (PC_Renderer, Mobile_Renderer) if it isn't there yet.
// =====================================================================================

public static class TumbleBlurSetup
{
    [MenuItem("Tools/EOSAT-1/Add Tumble Blur To Renderers")]
    public static void MenuItem() { Debug.Log(Apply()); }

    public static string Apply()
    {
        string report = "";
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (data == null) continue;
            bool has = false;
            foreach (ScriptableRendererFeature f in data.rendererFeatures) if (f is TumbleBlurFeature) has = true;
            if (has) { report += path + ": already there. "; continue; }

            var feature = ScriptableObject.CreateInstance<TumbleBlurFeature>();
            feature.name = "Tumble Blur";
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

            var so = new SerializedObject(data);
            SerializedProperty list = so.FindProperty("m_RendererFeatures");
            SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedProperties();
            data.SetDirty();
            EditorUtility.SetDirty(data);
            report += path + ": added. ";
        }
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report : "No URP renderers found in Assets/Settings.";
    }
}
#endif
