using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

// =====================================================================================
//  PassthroughView — the pause menu's AR view. While the pause menu is open in the headset (in
//  the simulator scene or the mission control room), the simulation or the room disappears and
//  you see the real room around you through the headset's cameras
//  (Meta Quest passthrough), with the menu and your lasers floating in front of you.
//
//  How: a second camera sits on your head and draws only the menu's layer (Layer) on a
//  see-through background (alpha 0). An AR Camera Manager on it switches the Quest's
//  passthrough on (Unity OpenXR: Meta, OpenXR feature "Meta Quest: Camera (Passthrough)"),
//  and the compositor shows the camera feed wherever the background is see-through. The
//  headset camera is off meanwhile and comes back when the menu closes.
//  That camera has no HDR and no post-processing: URP's HDR buffer has no alpha channel and
//  its post-processing writes alpha 1, and either would hide the passthrough.
//
//  Needs the headset (not the desktop view) and a runtime that gives us passthrough. Over
//  Quest Link: in the Meta Quest Link PC app, Settings > Beta (Developer), turn on the
//  developer runtime features and "Passthrough over Meta Quest Link". Without passthrough the
//  menu opens over the simulation as before.
//
//  PauseMenu adds this to itself; nothing needs setting up.
// =====================================================================================

public class PassthroughView : MonoBehaviour
{
    /// <summary>The layer the open menu and its lasers move to while passthrough is on; nothing else uses it.</summary>
    public const int Layer = 23;

    [Tooltip("Show the real room (passthrough) behind the pause menu when the headset can.")]
    public bool useWhenPaused = true;

    [Tooltip("Seconds to wait for the camera feed to start before going back to the simulation view.")]
    public float startTimeout = 2f;

    /// <summary>True while the AR view is showing.</summary>
    public bool IsOn { get { return on; } }

    static readonly HashSet<Camera> ourCameras = new HashSet<Camera>();

    /// <summary>One of our see-through cameras (ColourBlindFilter leaves these alone: post-processing would make them opaque).</summary>
    public static bool IsPassthroughCamera(Camera c) { return c != null && ourCameras.Contains(c); }

    /// <summary>Passthrough can run now: the headset is on and the OpenXR runtime gave us the Quest's camera feed.</summary>
    public static bool Available
    {
        get
        {
            if (!XRSettings.isDeviceActive) return false;
            XRManagerSettings manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            XRLoader loader = manager != null ? manager.activeLoader : null;
            return loader != null && loader.GetLoadedSubsystem<XRCameraSubsystem>() != null;
        }
    }

    Camera head;            // the headset camera we stand in for
    Camera cam;             // ours: draws only Layer, on a see-through background
    ARCameraManager feed;   // starts / stops the Quest's passthrough with this camera
    bool on, headWasEnabled;
    float since;

    /// <summary>Switch to the AR view in front of `headCamera`. False (and nothing changes) when passthrough isn't available.</summary>
    public bool Begin(Camera headCamera)
    {
        if (on) return true;
        if (!useWhenPaused || headCamera == null) return false;
        if (!Available) { ExplainUnavailable(); return false; }
        if (cam == null || head != headCamera) Build(headCamera);

        headWasEnabled = head.enabled;
        cam.gameObject.SetActive(true);      // the AR Camera Manager starts the camera feed as it enables
        head.enabled = false;
        on = true;
        since = Time.unscaledTime;
        return true;
    }

    /// <summary>Back to the simulation view.</summary>
    public void End()
    {
        if (!on) return;
        on = false;
        if (cam != null) cam.gameObject.SetActive(false);   // stops the camera feed
        if (head != null) head.enabled = headWasEnabled;
    }

    void LateUpdate()
    {
        if (!on) return;
        if (head == null || cam == null) { End(); return; }
        // The feed didn't start (the runtime refused it): don't leave you looking at black.
        if (Time.unscaledTime - since > startTimeout && (feed == null || feed.subsystem == null || !feed.subsystem.running))
        {
            Debug.LogWarning("PassthroughView: the passthrough camera feed didn't start, showing the simulation behind the menu instead.");
            useWhenPaused = false;           // don't try again this session
            End();
        }
    }

    // In the headset without passthrough, say why once (the OpenXR feature turns itself off silently).
    static bool explained;
    static void ExplainUnavailable()
    {
        if (explained || !XRSettings.isDeviceActive) return;
        explained = true;
        if (!UnityEngine.XR.OpenXR.OpenXRRuntime.IsExtensionEnabled("XR_FB_passthrough"))
            Debug.LogWarning("PassthroughView: the OpenXR runtime (" + UnityEngine.XR.OpenXR.OpenXRRuntime.name + ") doesn't offer passthrough " +
                             "(XR_FB_passthrough), so the pause menu opens over the simulation. Over Quest Link: in the Meta Quest Link PC app, " +
                             "Settings > Beta (or Developer), turn on 'Developer runtime features' and 'Passthrough over Meta Quest Link', " +
                             "then stop and start Play mode (or restart the game).");
        else
            Debug.LogWarning("PassthroughView: passthrough is offered by the runtime but no camera subsystem was created. Check that " +
                             "'Meta Quest: Camera (Passthrough)' and 'Meta Quest: Session' are on under Project Settings > XR Plug-in Management > OpenXR (Windows tab).");
    }

    void OnDisable() { End(); }

    void OnDestroy()
    {
        End();
        if (cam != null) { ourCameras.Remove(cam); Destroy(cam.gameObject); }
    }

    void Build(Camera headCamera)
    {
        if (cam != null) { ourCameras.Remove(cam); Destroy(cam.gameObject); }
        head = headCamera;

        var go = new GameObject("Passthrough Camera (pause menu)");
        go.SetActive(false);
        go.transform.SetParent(head.transform, false);     // rides on the head: same pose, every frame
        go.tag = head.tag;                                  // Camera.main still finds the view while the head camera is off

        cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);    // see-through (black, so nothing tints the feed)
        cam.cullingMask = 1 << Layer;
        cam.nearClipPlane = head.nearClipPlane;
        cam.farClipPlane = head.farClipPlane;
        cam.depth = head.depth;
        cam.allowHDR = false;
        cam.allowMSAA = head.allowMSAA;      // renders to both eyes by default (setting stereoTargetEye under URP only logs a warning)

        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        data.antialiasing = AntialiasingMode.None;
        data.requiresColorTexture = false;
        data.requiresDepthTexture = false;
        data.volumeLayerMask = 0;

        feed = go.AddComponent<ARCameraManager>();
        ourCameras.Add(cam);
    }
}
