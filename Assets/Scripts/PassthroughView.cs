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
//              OpenXR runtime is asked for its ALPHA_BLEND mode: the headset's own cameras
//              (passthrough) fill everything the menu doesn't cover.
//              Quest over Link: turn on "Passthrough over Meta Quest Link" in the Meta Horizon
//              Link app (Settings > Beta). If the runtime can't blend, you see the menu on black.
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
    bool savedPost, hadData;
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

        if (xr) Passthrough = SetBlendMode(true);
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
        if (Passthrough) SetBlendMode(false);
        Passthrough = false;
        StopWebcam();

        if (cam == null) return;
        cam.clearFlags = savedClear;
        cam.backgroundColor = savedBackground;
        cam.cullingMask = savedMask;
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
    //  Headset passthrough: OpenXR environment blend mode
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
