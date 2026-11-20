#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// One-click scene setup for the EOSAT-1 VR project.
//
//   Tools > EOSAT-1 > Set Up VR Link In Open Scene
//       VRLink object + VRLinkClient, wired to your Satellite / Earth / Sun (from CsvPlayback).
//
//   Tools > EOSAT-1 > Set Up VR Views In Open Scene
//       Everything above, plus:
//       * "VR Rig" (VRViewRig): one headset camera with an ONBOARD view (fixed to the satellite,
//         180 degrees) and an ORBIT view (10 units away, 360 degrees)
//       * "Satellite Info Panel": the link readout floating on the satellite
//       * "Sun-Earth Indicators": toggleable dotted lines to the Sun and Earth
//       * turns off your old cameras and CameraManager (SwitchCamera) so they don't fight the rig
//
// Both are undoable (Ctrl+Z) and mark the scene as changed; press Ctrl+S to save.
public static class VRLinkSetup
{
    const string MaterialFolder = "Assets/EOSAT/Materials";

    [MenuItem("Tools/EOSAT-1/Set Up VR Link In Open Scene")]
    public static void SetUp()
    {
        VRLinkClient link = SetUpLink();
        string report = LinkReport(link);
        Debug.Log(report);
        EditorUtility.DisplayDialog("EOSAT-1 VR Link", report, "OK");
    }

    [MenuItem("Tools/EOSAT-1/Set Up VR Views In Open Scene")]
    public static void SetUpVRViews()
    {
        Undo.SetCurrentGroupName("Set up EOSAT-1 VR views");
        int group = Undo.GetCurrentGroup();

        VRLinkClient link = SetUpLink();
        if (link.satellite == null || link.earth == null || link.sun == null)
        {
            EditorUtility.DisplayDialog("EOSAT-1 VR Views",
                "Satellite, Earth or Sun is not set on VRLinkClient. Assign them in the Inspector and run this again.\n\n" +
                LinkReport(link), "OK");
            return;
        }

        Material lineMat = GetOrCreateMaterial("IndicatorLine.mat", Color.white);
        Material blinderMat = GetOrCreateMaterial("OnboardBlinder.mat", Color.white);

        // ---- the rig ------------------------------------------------------------
        VRViewRig rig = Object.FindAnyObjectByType<VRViewRig>(FindObjectsInactive.Include);
        Camera oldCam = FindExistingCamera(rig);
        if (rig == null) rig = CreateRig(oldCam);
        else Undo.RecordObject(rig, "Set up VR Rig");
        rig.satellite = link.satellite;
        rig.blinderMaterial = blinderMat;
        EditorUtility.SetDirty(rig);

        // ---- old cameras off ----------------------------------------------------
        var turnedOff = new List<string>();
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude))
        {
            if (c == rig.viewCamera) continue;
            Transform t = c.transform;
            if (t == link.satellite || t == link.earth || t == link.sun)
            {
                Undo.RecordObject(c, "Disable camera");
                c.enabled = false;
                var al = c.GetComponent<AudioListener>();
                if (al != null) { Undo.RecordObject(al, "Disable listener"); al.enabled = false; }
            }
            else
            {
                Undo.RecordObject(c.gameObject, "Deactivate camera");
                c.gameObject.SetActive(false);
            }
            turnedOff.Add(c.name);
        }
        foreach (SwitchCamera sw in Object.FindObjectsByType<SwitchCamera>(FindObjectsInactive.Include))
        {
            Undo.RecordObject(sw, "Disable SwitchCamera");
            sw.enabled = false;
            turnedOff.Add(sw.name + " (SwitchCamera)");
        }

        // ---- info panel ---------------------------------------------------------
        SatelliteInfoPanel panel = Object.FindAnyObjectByType<SatelliteInfoPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            var go = new GameObject("Satellite Info Panel");
            Undo.RegisterCreatedObjectUndo(go, "Create info panel");
            panel = Undo.AddComponent<SatelliteInfoPanel>(go);
        }
        else Undo.RecordObject(panel, "Set up info panel");
        panel.link = link;
        panel.satellite = link.satellite;
        panel.rig = rig;
        EditorUtility.SetDirty(panel);

        // ---- dotted lines -------------------------------------------------------
        SunEarthIndicators ind = Object.FindAnyObjectByType<SunEarthIndicators>(FindObjectsInactive.Include);
        if (ind == null)
        {
            var go = new GameObject("Sun-Earth Indicators");
            Undo.RegisterCreatedObjectUndo(go, "Create indicators");
            ind = Undo.AddComponent<SunEarthIndicators>(go);
        }
        else Undo.RecordObject(ind, "Set up indicators");
        ind.satellite = link.satellite;
        ind.earth = link.earth;
        ind.sun = link.sun;
        ind.link = link;
        ind.rig = rig;
        ind.lineMaterial = lineMat;
        EditorUtility.SetDirty(ind);

        // ---- playback controls (time, breakpoints, language) --------------------
        PlaybackController pc = link.GetComponent<PlaybackController>();
        if (pc == null) pc = Undo.AddComponent<PlaybackController>(link.gameObject);
        else Undo.RecordObject(pc, "Set up playback");
        pc.link = link;
        EditorUtility.SetDirty(pc);

        // ---- tumble comfort (blur + flashing warning) ---------------------------
        Material cardMat = GetOrCreateMaterial("WarningCard.mat", Color.white, "Universal Render Pipeline/Unlit");
        TumbleWarning tw = Object.FindAnyObjectByType<TumbleWarning>(FindObjectsInactive.Include);
        if (tw == null)
        {
            var go = new GameObject("Tumble Comfort Warning");
            Undo.RegisterCreatedObjectUndo(go, "Create tumble warning");
            tw = Undo.AddComponent<TumbleWarning>(go);
        }
        else Undo.RecordObject(tw, "Set up tumble warning");
        tw.link = link;
        tw.rig = rig;
        tw.cardMaterial = cardMat;
        EditorUtility.SetDirty(tw);

        // The blur and red vignette are post-processing: make sure the VR camera renders it.
        if (rig.viewCamera != null)
        {
            var camData = rig.viewCamera.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = Undo.AddComponent<UniversalAdditionalCameraData>(rig.viewCamera.gameObject);
            Undo.RecordObject(camData, "Enable post-processing");
            camData.renderPostProcessing = true;
            EditorUtility.SetDirty(camData);
        }


        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
        Selection.activeGameObject = rig.gameObject;

        string report =
            "VR views are set up in scene '" + rig.gameObject.scene.name + "'.\n\n" +
            "Created / updated: VR Rig, Satellite Info Panel, Sun-Earth Indicators, Playback Controller, Tumble Comfort Warning\n" +
            "Turned off: " + (turnedOff.Count > 0 ? string.Join(", ", turnedOff) : "nothing") + "\n\n" +
            "Controls (headset / keyboard):\n" +
            "  camera wheel                hold B + point right laser / hold E\n" +
            "  orbit or look around        left stick / right-mouse drag or WASD\n" +
            "  zoom in / out               left grip / right grip / mouse wheel or Q,Z\n" +
            "  camera home position        click a thumbstick / C\n" +
            "  Sun/Earth lines (velocity)  Y (hold Y) / L (V)\n" +
            "  info panel (home)           X (hold X) / I (H)\n" +
            "  move a panel                point + hold trigger / left-click drag\n" +
            "  pause / play, accept        A / Space\n" +
            "  faster / slower             right stick right / left / = and -\n" +
            "  next / previous event       right stick up / down / N and P\n" +
            "  skip +60 s / -60 s          right / left trigger / Right and Left arrows\n" +
            "  English <-> French          left menu button / F\n\n" +
            "Speed, skips and events need VRLink Source = NdjsonFile.\n" +
            "Press Ctrl+S to save the scene.";
        Debug.Log(report);
        EditorUtility.DisplayDialog("EOSAT-1 VR Views", report, "OK");
    }

    // =================================================================================

    static VRLinkClient SetUpLink()
    {
        VRLinkClient link = Object.FindAnyObjectByType<VRLinkClient>(FindObjectsInactive.Include);
        if (link == null)
        {
            var go = new GameObject("VRLink");
            Undo.RegisterCreatedObjectUndo(go, "Create VRLink");
            link = Undo.AddComponent<VRLinkClient>(go);
        }
        else
        {
            Undo.RecordObject(link, "Set up VRLinkClient");
        }

        CsvPlayback csv = Object.FindAnyObjectByType<CsvPlayback>(FindObjectsInactive.Include);
        if (csv != null)
        {
            if (link.satellite == null) link.satellite = csv.satellite;
            if (link.earth == null) link.earth = csv.earth;
            if (link.sun == null) link.sun = csv.sun;
            link.kmPerUnit = csv.kmPerUnit;
            link.resizeEarthToScale = csv.resizeEarthToScale;
            link.sunDistanceUnits = csv.sunDistanceUnits;
            link.earthTextureOffsetDeg = csv.earthTextureOffsetDeg;
            link.csvPlaybackToDisable = csv;
        }

        if (link.satellite == null) link.satellite = FindByName("Satellite", "EOSAT-1", "EOSAT");
        if (link.earth == null) link.earth = FindByName("Earth");
        if (link.sun == null) link.sun = FindByName("Sun");

        if (link.sunLight == null)
        {
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l.type == LightType.Directional) { link.sunLight = l; break; }
        }
        if (link.ndjsonFile == null)
            link.ndjsonFile = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/sample_vr_frames.json");

        EditorUtility.SetDirty(link);
        EditorSceneManager.MarkSceneDirty(link.gameObject.scene);
        Selection.activeGameObject = link.gameObject;
        return link;
    }

    static string LinkReport(VRLinkClient link)
    {
        string report =
            "VRLink is set up in scene '" + link.gameObject.scene.name + "'.\n\n" +
            "Satellite: " + Name(link.satellite) + "\n" +
            "Earth: " + Name(link.earth) + "\n" +
            "Sun: " + Name(link.sun) + "\n" +
            "Sun Light: " + Name(link.sunLight) + "\n" +
            "CsvPlayback disabled at Play: " + (link.csvPlaybackToDisable != null ? "yes" : "no CsvPlayback found") + "\n" +
            "Offline file: " + (link.ndjsonFile != null ? link.ndjsonFile.name : "not found") + "\n\n" +
            "Source = " + link.source + ", Host = " + link.host + ":" + link.port + "\n" +
            "Start the stub (python vr_stub.py), then press Play. Save the scene with Ctrl+S.";
        if (link.satellite == null || link.earth == null || link.sun == null)
            report += "\n\nSomething is missing: drag it into the VRLinkClient slots in the Inspector.";
        return report;
    }

    // The camera the scene currently renders with, to copy its background/post-processing.
    static Camera FindExistingCamera(VRViewRig rig)
    {
        Camera best = null;
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude))
        {
            if (rig != null && c == rig.viewCamera) continue;
            if (best == null || c.CompareTag("MainCamera")) best = c;
        }
        return best;
    }

    static VRViewRig CreateRig(Camera copyFrom)
    {
        var rigGo = new GameObject("VR Rig");
        Undo.RegisterCreatedObjectUndo(rigGo, "Create VR Rig");
        var pivot = new GameObject("Look Pivot");
        pivot.transform.SetParent(rigGo.transform, false);
        var camGo = new GameObject("VR Camera");
        camGo.transform.SetParent(pivot.transform, false);
        camGo.tag = "MainCamera";

        var cam = camGo.AddComponent<Camera>();
        if (copyFrom != null)
        {
            cam.clearFlags = copyFrom.clearFlags;
            cam.backgroundColor = copyFrom.backgroundColor;
            cam.cullingMask = copyFrom.cullingMask;
        }
        cam.nearClipPlane = 0.05f;      // the onboard blinder is 0.6 units from the eye
        cam.farClipPlane = 20000f;      // the Sun sits ~2000 units away
        cam.stereoTargetEye = StereoTargetEyeMask.Both;

        var urp = camGo.GetComponent<UniversalAdditionalCameraData>();   // URP may have added it already
        if (urp == null) urp = camGo.AddComponent<UniversalAdditionalCameraData>();
        var oldUrp = copyFrom != null ? copyFrom.GetComponent<UniversalAdditionalCameraData>() : null;
        if (oldUrp != null)
        {
            urp.renderPostProcessing = oldUrp.renderPostProcessing;
            urp.antialiasing = oldUrp.antialiasing;
        }
        camGo.AddComponent<AudioListener>();

        // Head tracking from the headset (Input System TrackedPoseDriver).
        var tpd = camGo.AddComponent<TrackedPoseDriver>();
        tpd.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        var pos = new InputAction("Position", InputActionType.Value, expectedControlType: "Vector3");
        pos.AddBinding("<XRHMD>/centerEyePosition");
        var rot = new InputAction("Rotation", InputActionType.Value, expectedControlType: "Quaternion");
        rot.AddBinding("<XRHMD>/centerEyeRotation");
        var state = new InputAction("Tracking State", InputActionType.Value, expectedControlType: "Integer");
        state.AddBinding("<XRHMD>/trackingState");
        tpd.positionInput = new InputActionProperty(pos);
        tpd.rotationInput = new InputActionProperty(rot);
        tpd.trackingStateInput = new InputActionProperty(state);

        var rig = rigGo.AddComponent<VRViewRig>();
        rig.lookPivot = pivot.transform;
        rig.viewCamera = cam;
        return rig;
    }

    static Material GetOrCreateMaterial(string fileName, Color color, string shaderName = "Sprites/Default")
    {
        string path = MaterialFolder + "/" + fileName;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        if (!AssetDatabase.IsValidFolder("Assets/EOSAT")) AssetDatabase.CreateFolder("Assets", "EOSAT");
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/EOSAT", "Materials");
        Shader shader = Shader.Find(shaderName);
        if (shader == null) shader = Shader.Find("Sprites/Default");
        mat = new Material(shader) { color = color };
        AssetDatabase.CreateAsset(mat, path);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static Transform FindByName(params string[] names)
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            foreach (string n in names)
                if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    static string Name(Object o) { return o != null ? o.name : "(not set)"; }
}
#endif
