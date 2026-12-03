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
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

// =====================================================================================
//  PassthroughView — the pause menu's "AR" look. While the menu is open the simulation
//  disappears and you see the real world around you, with the menu (and your lasers)
//  floating in it.
//
//    Headset   The view camera stops drawing the scene and clears to transparent, and the
//              headset's own cameras (passthrough) fill everything the menu doesn't cover.
//              With the Unity OpenXR Meta package (com.unity.xr.meta-openxr) and its
//              "Meta Quest: Camera (Passthrough)" feature on (Tools > EOSAT-1 > Set Up Passthrough),
//              an AR Session and an AR Camera Manager are added at runtime and the manager is
//              switched on while the menu is open: that is Meta's passthrough switch.
//              Without it, the OpenXR runtime is asked for its ALPHA_BLEND mode instead.
//              Quest over Link: in the Meta Horizon Link app, Settings > Developer, enable
//              "Developer runtime features" and "Pass-through over Meta Horizon Link".
//              If passthrough isn't available you see the menu on black.
//              Passthrough isn't drawn in the Game view, only in the headset.
//    Desktop   The computer's webcam is shown behind the menu instead. With no webcam the
//              scene stays as it was.
//
//  Only things on the "Pause AR" layer (23) are drawn while it is on. PauseMenu moves the
//  menu and the lasers there and calls Enter / Tick / Exit; nothing needs setting up.
// =====================================================================================

public class PassthroughView
{
    public const int Layer = 23;               // "Pause AR" in Tags and Layers
    public bool desktopWebcam = true;
    public float webcamDistance = 6f;          // metres behind the eyes' focus, well behind the menu

    public bool Active { get; private set; }
    public bool Passthrough { get; private set; }   // the runtime accepted alpha blending

    Camera cam;
    CameraClearFlags savedClear;
    Color savedBackground;
    int savedMask;
    bool savedPost, hadData, savedHdr;
    Behaviour cameraManager;                    // AR Foundation's ARCameraManager on the view camera (Meta passthrough)
    bool usingMeta;                             // this time passthrough came from cameraManager, not the blend mode
    readonly List<Camera> savedStack = new List<Camera>();
    readonly List<Camera> disabledOverlays = new List<Camera>();

    WebCamTexture webcam;
    GameObject webcamQuad;
    Material webcamMat;

    // ---------------------------------------------------------------------------------

    public void Enter(Camera viewCamera)
    {
        if (Active || viewCamera == null) return;
        bool xr = XRSettings.isDeviceActive;
        if (!xr && !(desktopWebcam && StartWebcam())) return;   // desktop without a webcam: keep the scene

        cam = viewCamera;
        Active = true;
        savedClear = cam.clearFlags;
        savedBackground = cam.backgroundColor;
        savedMask = cam.cullingMask;

        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);          // alpha 0: let the real world through
        cam.cullingMask = 1 << Layer;
        // the HDR buffer (R11G11B10) has no alpha channel, so the "see-through" would be lost
        savedHdr = cam.allowHDR;
        cam.allowHDR = false;
        TumbleBlurFeature.Suspended = true;       // its blur pass would also write over the alpha

        // Post-processing can write alpha = 1 over the whole frame, and overlay cameras would draw the
        // scene back on top: switch both off while the menu is open.
        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        hadData = data != null;
        if (hadData)
        {
            savedPost = data.renderPostProcessing;
            data.renderPostProcessing = false;
            savedStack.Clear();
            if (data.renderType == CameraRenderType.Base && data.cameraStack != null)
            {
                savedStack.AddRange(data.cameraStack);
                foreach (Camera c in savedStack)
                    if (c != null && c.enabled) { c.enabled = false; disabledOverlays.Add(c); }
            }
        }

        if (xr)
        {
            usingMeta = StartMetaPassthrough();
            Passthrough = usingMeta || SetBlendMode(true);
        }
        else ShowWebcam();
    }

    /// <summary>Run every frame while open: keeps the camera on the AR layer and the webcam picture in view.</summary>
    public void Tick()
    {
        if (!Active || cam == null) return;
        if (cam.cullingMask != 1 << Layer) cam.cullingMask = 1 << Layer;   // a camera switch may have reset it
        if (webcamQuad != null) PlaceWebcamQuad();
    }

    public void Exit()
    {
        if (!Active) return;
        Active = false;
        if (usingMeta) { if (cameraManager != null) cameraManager.enabled = false; }    // Meta passthrough off
        else if (Passthrough) SetBlendMode(false);
        usingMeta = false;
        Passthrough = false;
        TumbleBlurFeature.Suspended = false;
        StopWebcam();

        if (cam == null) return;
        cam.clearFlags = savedClear;
        cam.backgroundColor = savedBackground;
        cam.cullingMask = savedMask;
        cam.allowHDR = savedHdr;
        if (hadData)
        {
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = savedPost;
        }
        foreach (Camera c in disabledOverlays) if (c != null) c.enabled = true;
        disabledOverlays.Clear();
        cam = null;
    }

    public void Dispose()
    {
        Exit();
        if (webcam != null) { webcam.Stop(); UnityEngine.Object.Destroy(webcam); webcam = null; }
        if (webcamMat != null) UnityEngine.Object.Destroy(webcamMat);
    }

    // ---------------------------------------------------------------------------------
    //  Headset passthrough: Unity OpenXR Meta (AR Foundation's ARCameraManager)
    // ---------------------------------------------------------------------------------

    // Looked up by name so the project still compiles (and falls back to the blend mode) without the package.
    static readonly Type ArCameraManagerType = Type.GetType("UnityEngine.XR.ARFoundation.ARCameraManager, Unity.XR.ARFoundation");
    static readonly Type ArSessionType = Type.GetType("UnityEngine.XR.ARFoundation.ARSession, Unity.XR.ARFoundation");
    static readonly Type MetaCameraFeatureType = Type.GetType("UnityEngine.XR.OpenXR.Features.Meta.ARCameraFeature, Unity.XR.MetaOpenXR");

    static bool MetaPassthroughAvailable()
    {
        if (ArCameraManagerType == null || ArSessionType == null || MetaCameraFeatureType == null) return false;
        UnityEngine.XR.OpenXR.OpenXRSettings settings = UnityEngine.XR.OpenXR.OpenXRSettings.Instance;
        if (settings == null) return false;
        UnityEngine.XR.OpenXR.Features.OpenXRFeature f = settings.GetFeature(MetaCameraFeatureType);
        // the feature switches itself off at startup if the runtime has no passthrough (e.g. Link without it enabled)
        return f != null && f.enabled;
    }

    // Meta's passthrough is on while an enabled ARCameraManager is on the camera (and an ARSession runs).
    bool StartMetaPassthrough()
    {
        if (!MetaPassthroughAvailable()) return false;
        try
        {
            if (UnityEngine.Object.FindAnyObjectByType(ArSessionType) == null)
            {
                var go = new GameObject("AR Session (pause menu passthrough)");
                Component session = go.AddComponent(ArSessionType);
                // don't let AR Foundation change the app's frame rate
                PropertyInfo match = ArSessionType.GetProperty("matchFrameRateRequested");
                if (match != null && match.CanWrite) match.SetValue(session, false, null);
            }
            if (cameraManager == null || cameraManager.gameObject != cam.gameObject)
            {
                cameraManager = cam.GetComponent(ArCameraManagerType) as Behaviour;
                if (cameraManager == null)
                {
                    cameraManager = cam.gameObject.AddComponent(ArCameraManagerType) as Behaviour;
                    if (cameraManager == null) return false;
                }
            }
            cameraManager.enabled = true;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("PassthroughView: couldn't start Meta passthrough, trying the OpenXR blend mode: " + e.Message);
            cameraManager = null;
            return false;
        }
    }

    // ---------------------------------------------------------------------------------
    //  Headset passthrough fallback: OpenXR environment blend mode
    // ---------------------------------------------------------------------------------

    // OpenXRFeature.SetEnvironmentBlendMode is protected static; it is reached by reflection so this
    // compiles (and does nothing) whatever the OpenXR package version.
    const int BlendOpaque = 1, BlendAlpha = 3;    // XrEnvironmentBlendMode values
    static MethodInfo setBlend, getBlend;
    static bool looked;

    static bool SetBlendMode(bool alpha)
    {
        if (!looked)
        {
            looked = true;
            Type f = Type.GetType("UnityEngine.XR.OpenXR.Features.OpenXRFeature, Unity.XR.OpenXR");
            if (f != null)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                setBlend = f.GetMethod("SetEnvironmentBlendMode", flags);
                getBlend = f.GetMethod("GetEnvironmentBlendMode", flags);
            }
            if (setBlend == null) Debug.LogWarning("PassthroughView: this OpenXR package can't change the blend mode; no passthrough.");
        }
        if (setBlend == null) return false;
        try
        {
            Type mode = setBlend.GetParameters()[0].ParameterType;
            setBlend.Invoke(null, new[] { Enum.ToObject(mode, alpha ? BlendAlpha : BlendOpaque) });
            if (alpha && getBlend != null && Convert.ToInt32(getBlend.Invoke(null, null)) != BlendAlpha)
                Debug.Log("PassthroughView: the headset runtime didn't switch to alpha blending (no passthrough available).");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("PassthroughView: couldn't set the blend mode: " + e.Message);
            return false;
        }
    }

    // ---------------------------------------------------------------------------------
    //  Desktop: the webcam behind the menu
    // ---------------------------------------------------------------------------------

    bool StartWebcam()
    {
        if (webcam == null)
        {
            WebCamDevice[] devices;
            try { devices = WebCamTexture.devices; } catch { return false; }
            if (devices == null || devices.Length == 0) return false;
            webcam = new WebCamTexture(devices[0].name, 1280, 720, 30);
        }
        if (!webcam.isPlaying) webcam.Play();
        return true;
    }

    void StopWebcam()
    {
        if (webcam != null && webcam.isPlaying) webcam.Stop();
        if (webcamQuad != null) UnityEngine.Object.Destroy(webcamQuad);
        webcamQuad = null;
    }

    void ShowWebcam()
    {
        if (webcam == null) return;
        if (webcamMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            webcamMat = new Material(sh) { name = "Pause AR Webcam" };
        }
        webcamMat.mainTexture = webcam;
        if (webcamMat.HasProperty("_BaseMap")) webcamMat.SetTexture("_BaseMap", webcam);

        webcamQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        webcamQuad.name = "Pause AR Webcam";
        UnityEngine.Object.Destroy(webcamQuad.GetComponent<Collider>());
        webcamQuad.layer = Layer;
        var r = webcamQuad.GetComponent<MeshRenderer>();
        r.sharedMaterial = webcamMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        PlaceWebcamQuad();
    }

    // Fill the whole view, keeping the webcam's shape, mirrored like a mirror (it faces you).
    void PlaceWebcamQuad()
    {
        Transform h = cam.transform;
        float d = Mathf.Min(webcamDistance, cam.farClipPlane * 0.9f);
        float viewH = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float viewW = viewH * cam.aspect;
        float camAspect = webcam != null && webcam.height > 16 ? (float)webcam.width / webcam.height : 16f / 9f;
        float w = viewW, hgt = viewW / camAspect;
        if (hgt < viewH) { hgt = viewH; w = viewH * camAspect; }
        bool flipped = webcam != null && webcam.videoVerticallyMirrored;
        webcamQuad.transform.SetPositionAndRotation(h.position + h.forward * d,
            h.rotation * Quaternion.Euler(0f, 0f, -(webcam != null ? webcam.videoRotationAngle : 0)));
        webcamQuad.transform.localScale = new Vector3(-w, flipped ? -hgt : hgt, 1f);
    }
}
