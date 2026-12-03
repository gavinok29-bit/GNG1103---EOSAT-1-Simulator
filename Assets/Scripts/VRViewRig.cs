using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  VRViewRig — two viewpoints for the EOSAT-1 VR view, one headset camera.
// =====================================================================================
//
//  ONBOARD view  — the camera is fixed to the satellite (it moves and turns with it) and
//                  looks out of the imager face (body +Z, toward Earth when nadir pointing).
//                  You can look around 180 degrees: a dark hemisphere behind you (the inside
//                  of the spacecraft) blocks the back half, and turning with the stick or
//                  mouse is limited to +/-90 degrees. Head movement is ignored, only head
//                  rotation, so the eye stays exactly at the camera point.
//
//  ORBIT view    — the camera sits ~10 units from the satellite and can go all the way
//                  around it (360 degrees), up and over, and zoom in/out.
//
//  SATELLITE FIXED — above the satellite (away from the Earth), looking straight down at it and
//                  the Earth below, whatever the satellite is doing. Flight direction is up.
//  SUN FIXED     — follows the satellite from the side away from the Sun, always looking toward
//                  the Sun past the satellite.
//  PANELS FIXED  — the opposite of SATELLITE FIXED, fixed to the satellite body: it looks the
//                  way the solar panels face (body -Z, away from the imager), from below the
//                  satellite, and turns with the satellite. Set Panel Normal Local if that's wrong.
//  The three fixed views can zoom (grips / mouse wheel / Q Z) but not orbit.
//
//  Names on screen: Orbit = FREE CAMERA, Onboard = ONBOARD CAMERA, then SATELLITE FIXED,
//  SUN FIXED, PANELS FIXED. The camera in use is shown at the top of the view (CameraWheel).
//
//  Controls                     Headset (Quest controllers)     Desktop (no headset)
//    pick a camera (wheel)      hold B, point the right         hold E, move the mouse,
//                               laser, let go of B              let go of E   (see CameraWheel)
//    revolve around satellite   left thumbstick left / right    hold right mouse + drag, or A / D
//    look up / down             left thumbstick up / down       hold right mouse + drag, or W / S
//    zoom in / out              left grip / right grip          mouse wheel, or Q / Z
//    camera home position       click either thumbstick         C
//  (Sun/Earth lines: Y / L key — see SunEarthIndicators. Info panel: X / I key — see SatelliteInfoPanel.
//   Time controls are on the right controller — see PlaybackController.)
//  The home position is where this camera started: the start yaw / pitch / distance below.
//
//  The rig is one camera that moves between the two viewpoints. In VR there is only ever
//  one head, so "two cameras" means two places the head can be.
//  Hierarchy:  VR Rig (this) > Look Pivot > VR Camera (Camera + TrackedPoseDriver)
//  Tools > EOSAT-1 > Set Up VR Views In Open Scene builds this for you.
// =====================================================================================

[DefaultExecutionOrder(100)]   // after VRLinkClient (50) has moved the satellite this frame
public class VRViewRig : MonoBehaviour
{
    public enum View { Onboard, Orbit, SatelliteFixed, SunFixed, PanelsFixed }

    /// <summary>The order the camera wheel shows them in.</summary>
    public static readonly View[] AllViews = { View.Orbit, View.Onboard, View.SatelliteFixed, View.SunFixed, View.PanelsFixed };

    /// <summary>Name shown on screen (English / French).</summary>
    public static string ViewName(View v)
    {
        switch (v)
        {
            case View.Onboard: return Loc.T("cam_onboard");
            case View.SatelliteFixed: return Loc.T("cam_satfixed");
            case View.SunFixed: return Loc.T("cam_sunfixed");
            case View.PanelsFixed: return Loc.T("cam_panelsfixed");
            default: return Loc.T("cam_free");
        }
    }

    public static VRViewRig Instance { get; private set; }

    // In the onboard view the headset's position is ignored (the eye stays at the camera point), so
    // a controller's tracked position has to lose the head's position too, or its laser starts a
    // head-height away from the controller. Every laser runs its tracked positions through this.
    static InputAction eyePos;
    public static Vector3 HandPoint(Vector3 tracked)
    {
        if (Instance == null || Instance.CurrentView != View.Onboard) return tracked;
        if (eyePos == null)
        {
            eyePos = new InputAction("Onboard Eye Position", InputActionType.Value, "<XRHMD>/centerEyePosition",
                                     expectedControlType: "Vector3");
            eyePos.Enable();
        }
        return eyePos.activeControl != null ? tracked - eyePos.ReadValue<Vector3>() : tracked;
    }

    [Header("References")]
    public Transform satellite;
    public Transform lookPivot;            // child of this; we turn it for stick/mouse look
    public Camera viewCamera;              // child of lookPivot, has the TrackedPoseDriver
    public View startView = View.Orbit;

    [Header("Onboard camera (fixed, 180 degree view)")]
    public Vector3 onboardLocalPosition = Vector3.zero;   // eye position in satellite local space
    public Vector3 onboardLookAxisLocal = Vector3.up;     // local +Y = body +Z = imager, faces Earth
    public Vector3 onboardUpAxisLocal = Vector3.right;    // local +X = body +X = direction of flight
    [Range(10f, 90f)] public float onboardMaxAngle = 90f; // +/-90 = a 180 degree view
    public float onboardTurnSpeed = 60f;                  // deg/s with the thumbstick
    public bool hideSatelliteInOnboard = true;            // don't see the inside of the box
    public bool showBlinder = true;                       // dark hemisphere behind the viewer
    public Material blinderMaterial;
    public Color blinderColor = new Color(0.05f, 0.06f, 0.08f, 1f);
    public float blinderRadius = 0.6f;

    [Header("Orbit camera (360 degrees around the satellite)")]
    public float orbitDistance = 10f;
    public float minDistance = 3f, maxDistance = 40f;
    [Tooltip("Starting / home angle around the satellite (degrees).")]
    public float orbitYaw = 0f;
    [Tooltip("Starting / home angle above the satellite (degrees).")]
    public float orbitPitch = 15f;
    public float orbitSpeed = 60f;                        // deg/s with the thumbstick
    public float zoomSpeed = 8f;                          // units/s with the thumbstick
    [Tooltip("Headset: tilt the view with the orbit, so the satellite stays straight ahead even over the top. " +
             "Off = keep the horizon level (the satellite can then be above / below you).")]
    public bool tiltViewInVR = true;

    // Free camera: a trackball. Any direction, all the way round (over the top and underneath too),
    // always looking straight at the satellite.
    Quaternion orbitRotation = Quaternion.Euler(15f, 0f, 0f);

    [Header("Fixed cameras (satellite fixed / sun fixed / panels fixed)")]
    public Transform earth;                               // found from VRLinkClient if empty
    public Transform sun;
    public float fixedDistance = 12f;                     // units from the satellite (zoomable)
    [Tooltip("The way the solar panels' cells face, in the satellite's local frame. Local -Y = body -Z (away from the imager).")]
    public Vector3 panelNormalLocal = Vector3.down;

    [Header("Desktop (no headset)")]
    public float mouseSensitivity = 0.15f;                // degrees per pixel
    public float scrollZoomPerNotch = 1f;

    public View CurrentView { get { return view; } }
    public Camera ActiveCamera { get { return viewCamera; } }
    public bool HeadsetActive { get { return XRSettings.isDeviceActive; } }
    public event System.Action<View> ViewChanged;

    View view;
    float lookYaw, lookPitch;
    bool recenteredInOrbit;
    TrackedPoseDriver poseDriver;
    GameObject blinder;
    readonly List<Renderer> satelliteRenderers = new List<Renderer>();
    bool started;
    InputAction stickAction, zoomAction, zoomInGrip, zoomOutGrip, recenterAction;
    float homeYaw, homePitch, homeOrbitDistance, homeFixedDistance;
    VRLinkClient link;
    Vector3 lastEarthPos, lastFlightDir = Vector3.forward;
    bool haveLastEarth;

    /// <summary>While true the sticks / mouse don't move the camera (the camera wheel is open).</summary>
    public bool InputBlocked { get; set; }

    // =================================================================================

    void Awake()
    {
        Instance = this;
        if (lookPivot == null) lookPivot = transform.childCount > 0 ? transform.GetChild(0) : transform;
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>(true);
        if (viewCamera != null) poseDriver = viewCamera.GetComponent<TrackedPoseDriver>();

        // Switching views (E / B) is done by the camera wheel.
        if (GetComponent<CameraWheel>() == null) gameObject.AddComponent<CameraWheel>();
        // Your controllers, shown in the headset.
        if (GetComponent<ControllerVisuals>() == null) gameObject.AddComponent<ControllerVisuals>();

        stickAction = new InputAction("Orbit / Look", InputActionType.Value, expectedControlType: "Vector2");
        stickAction.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
        stickAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");

        // Zoom: keyboard Q / Z here; the grips (left = in, right = out) are read as analog values.
        zoomAction = new InputAction("Zoom", InputActionType.Value, expectedControlType: "Vector2");
        zoomAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/q").With("Down", "<Keyboard>/z");
        zoomInGrip = new InputAction("Zoom In (left grip)", InputActionType.Value, "<XRController>{LeftHand}/{Grip}",
                                     expectedControlType: "Axis");
        zoomOutGrip = new InputAction("Zoom Out (right grip)", InputActionType.Value, "<XRController>{RightHand}/{Grip}",
                                      expectedControlType: "Axis");

        // Click either thumbstick: back to the home position. Bound by usage and by the
        // controller's own control names, so it works whichever controller profile is active.
        recenterAction = new InputAction("Camera Home", InputActionType.Button);
        recenterAction.AddBinding("<Keyboard>/c");
        foreach (string h in new[] { "LeftHand", "RightHand" })
        {
            recenterAction.AddBinding("<XRController>{" + h + "}/{Primary2DAxisClick}");
            recenterAction.AddBinding("<XRController>{" + h + "}/thumbstickClicked");
            recenterAction.AddBinding("<XRController>{" + h + "}/thumbstickClick");
        }
    }

    void OnEnable()
    {
        stickAction.Enable(); zoomAction.Enable(); zoomInGrip.Enable(); zoomOutGrip.Enable(); recenterAction.Enable();
    }

    void OnDisable()
    {
        stickAction.Disable(); zoomAction.Disable(); zoomInGrip.Disable(); zoomOutGrip.Disable(); recenterAction.Disable();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        stickAction.Dispose(); zoomAction.Dispose(); zoomInGrip.Dispose(); zoomOutGrip.Dispose(); recenterAction.Dispose();
    }

    void Start()
    {
        if (satellite == null || viewCamera == null)
        {
            Debug.LogError("VRViewRig: assign Satellite and View Camera (or run Tools > EOSAT-1 > Set Up VR Views).");
            enabled = false;
            return;
        }
        foreach (Renderer r in satellite.GetComponentsInChildren<Renderer>(true))
            if (r.enabled && !r.transform.IsChildOf(transform)) satelliteRenderers.Add(r);   // skips a hidden placeholder
        link = FindAnyObjectByType<VRLinkClient>();
        if (link != null)
        {
            if (earth == null) earth = link.earth;
            if (sun == null) sun = link.sun;
        }

        // Home position = how the camera starts.
        homeYaw = orbitYaw; homePitch = orbitPitch;
        orbitRotation = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
        homeOrbitDistance = orbitDistance; homeFixedDistance = fixedDistance;

        BuildBlinder();
        SetView(startView);
        started = true;
    }

    /// <summary>The satellite's look changed (SatelliteModel swapped the model in): hide the new renderers
    /// in the onboard view instead of the old one, and never turn the old one back on.</summary>
    public void SetSatelliteRenderers(Transform model, Renderer removed)
    {
        if (removed != null) satelliteRenderers.Remove(removed);
        if (model != null)
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                if (!satelliteRenderers.Contains(r)) satelliteRenderers.Add(r);
        if (started) SetView(view);         // before Start, Start applies it
    }

    // =================================================================================

    public void ToggleView() { SetView(view == View.Onboard ? View.Orbit : View.Onboard); }

    public void SetView(View v)
    {
        view = v;
        bool onboard = v == View.Onboard;

        // Onboard: head rotation only, so the eye stays fixed at the camera point.
        if (poseDriver != null)
            poseDriver.trackingType = onboard ? TrackedPoseDriver.TrackingType.RotationOnly
                                              : TrackedPoseDriver.TrackingType.RotationAndPosition;
        if (onboard)
        {
            viewCamera.transform.localPosition = Vector3.zero;
            lookPivot.localPosition = Vector3.zero;
            lookYaw = lookPitch = 0f;
        }
        else
        {
            recenteredInOrbit = false;
            Recenter();
        }

        if (blinder != null) blinder.SetActive(onboard && showBlinder);
        foreach (Renderer r in satelliteRenderers)
            if (r != null) r.enabled = !(onboard && hideSatelliteInOnboard);

        if (ViewChanged != null) ViewChanged(v);
    }

    /// <summary>Back to the home position: the starting angle and distance of the camera you are in,
    /// looking straight ahead, with the eye back on the camera point.</summary>
    /// <summary>One zoom step (voice "zoom in / out"): factor below 1 = closer.</summary>
    public void ZoomBy(float factor)
    {
        if (view == View.Orbit) orbitDistance = Mathf.Clamp(orbitDistance * factor, minDistance, maxDistance);
        else if (view != View.Onboard) fixedDistance = Mathf.Clamp(fixedDistance * factor, minDistance, maxDistance);
    }

    public void GoHome()
    {
        orbitRotation = Quaternion.Euler(homePitch, homeYaw, 0f);
        orbitDistance = homeOrbitDistance;
        fixedDistance = homeFixedDistance;
        lookYaw = lookPitch = 0f;
        Recenter();
    }

    public void Recenter()
    {
        if (view == View.Onboard)
        {
            lookYaw = lookPitch = 0f;
            return;
        }
        // Cancel wherever the headset happens to be in the room so the eye sits on the orbit point.
        Vector3 head = viewCamera.transform.localPosition;
        lookPivot.localRotation = Quaternion.identity;
        lookPivot.localPosition = -head;
        if (head.sqrMagnitude > 1e-6f) recenteredInOrbit = true;
    }

    // =================================================================================

    void LateUpdate()
    {
        if (satellite == null) return;

        if (recenterAction.WasPressedThisFrame() && !InputBlocked) GoHome();

        bool xr = XRSettings.isDeviceActive;
        float dt = Time.unscaledDeltaTime;

        Vector2 stick = stickAction.ReadValue<Vector2>();
        if (stick.magnitude < 0.15f) stick = Vector2.zero;
        Vector2 mouse = Vector2.zero;
        float scroll = 0f;
        Mouse m = Mouse.current;
        if (m != null)
        {
            if (m.rightButton.isPressed) mouse = m.delta.ReadValue() * mouseSensitivity;
            scroll = m.scroll.ReadValue().y;
        }
        Vector2 zoom = zoomAction.ReadValue<Vector2>();
        // Grips: left squeezes in, right squeezes out (how far you squeeze = how fast).
        float gripIn = zoomInGrip.ReadValue<float>();
        float gripOut = zoomOutGrip.ReadValue<float>();
        if (gripIn < 0.1f) gripIn = 0f;
        if (gripOut < 0.1f) gripOut = 0f;
        zoom.y = Mathf.Clamp(zoom.y + gripIn - gripOut, -1f, 1f);
        if (InputBlocked) { stick = mouse = zoom = Vector2.zero; scroll = 0f; }

        if (view == View.Onboard) UpdateOnboard(stick, mouse, dt, xr);
        else if (view == View.Orbit) UpdateOrbit(stick, mouse, zoom, scroll, dt, xr);
        else UpdateFixed(zoom, scroll, dt, xr);
    }

    // Zoom: stick up = closer, wheel notch = one step.
    float Zoomed(float distance, Vector2 zoom, float scroll, float dt)
    {
        float zoomIn = Mathf.Abs(zoom.y) > 0.15f ? zoom.y : 0f;
        distance -= zoomIn * zoomSpeed * dt;
        if (Mathf.Abs(scroll) > 0.01f) distance -= Mathf.Sign(scroll) * scrollZoomPerNotch;
        return Mathf.Clamp(distance, minDistance, maxDistance);
    }

    // The three fixed cameras. The whole rig is turned (also in a headset), so "straight ahead"
    // is the camera's fixed direction; you can still look around with your head.
    void UpdateFixed(Vector2 zoom, float scroll, float dt, bool xr)
    {
        fixedDistance = Zoomed(fixedDistance, zoom, scroll, dt);
        Vector3 pos;
        Quaternion rot;
        FixedPose(view, fixedDistance, out pos, out rot);
        transform.SetPositionAndRotation(pos, rot);
        lookPivot.localRotation = Quaternion.identity;
        if (xr && !recenteredInOrbit) Recenter();
    }

    void FixedPose(View v, float distance, out Vector3 pos, out Quaternion rot)
    {
        Vector3 sat = satellite.position;
        Vector3 flight = FlightDirection();
        Vector3 radialOut = earth != null && (sat - earth.position).sqrMagnitude > 1e-8f
            ? (sat - earth.position).normalized : Vector3.up;

        Vector3 look, upHint;
        switch (v)
        {
            case View.SunFixed:
                look = sun != null && (sun.position - sat).sqrMagnitude > 1e-8f ? (sun.position - sat).normalized : Vector3.forward;
                upHint = radialOut;
                break;
            case View.PanelsFixed:
                look = satellite.TransformDirection(panelNormalLocal).normalized;
                upHint = satellite.TransformDirection(onboardUpAxisLocal);
                break;
            default:   // SatelliteFixed: straight down at the Earth
                look = -radialOut;
                upHint = flight;
                break;
        }
        if (look.sqrMagnitude < 1e-8f) look = Vector3.forward;

        Vector3 up = Vector3.ProjectOnPlane(upHint, look);
        if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.up, look);
        if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.forward, look);

        pos = sat - look * distance;
        rot = Quaternion.LookRotation(look, up.normalized);
    }

    /// <summary>Where a camera showing view `v` would be right now (the mission control monitors use this;
    /// it doesn't move the rig). Onboard looks straight out of the imager; the free camera uses the current
    /// orbit angles and distance.</summary>
    public void GetViewPose(View v, out Vector3 pos, out Quaternion rot)
    {
        if (satellite == null) { pos = Vector3.zero; rot = Quaternion.identity; return; }
        switch (v)
        {
            case View.Onboard:
                rot = satellite.rotation * Quaternion.LookRotation(onboardLookAxisLocal, onboardUpAxisLocal);
                pos = satellite.TransformPoint(onboardLocalPosition);
                break;
            case View.Orbit:
                rot = orbitRotation;
                pos = satellite.position + rot * new Vector3(0f, 0f, -orbitDistance);
                break;
            default:
                FixedPose(v, fixedDistance, out pos, out rot);
                break;
        }
    }

    // Direction of travel: the simulator's ECI velocity (ECI x,y,z -> Unity x,z,y), or else the
    // Earth's apparent motion (it slides backwards past the satellite).
    Vector3 FlightDirection()
    {
        VRState f = link != null ? link.LatestFrame : null;
        double[] v = f != null && f.orbit != null ? f.orbit.vel_eci_km_s : null;
        if (v != null && v.Length >= 3)
        {
            var d = new Vector3((float)v[0], (float)v[2], (float)v[1]);
            if (d.sqrMagnitude > 1e-12f) lastFlightDir = d.normalized;
        }
        else if (earth != null)
        {
            if (haveLastEarth)
            {
                Vector3 d = lastEarthPos - earth.position;
                if (d.sqrMagnitude > 1e-10f) lastFlightDir = d.normalized;
            }
            lastEarthPos = earth.position;
            haveLastEarth = true;
        }
        return lastFlightDir;
    }

    void UpdateOnboard(Vector2 stick, Vector2 mouse, float dt, bool xr)
    {
        lookYaw += stick.x * onboardTurnSpeed * dt + mouse.x;
        if (!xr) lookPitch += stick.y * onboardTurnSpeed * dt + mouse.y;   // in VR you tilt with your head
        lookYaw = Mathf.Clamp(lookYaw, -onboardMaxAngle, onboardMaxAngle);
        lookPitch = Mathf.Clamp(lookPitch, -onboardMaxAngle, onboardMaxAngle);

        // Mount frame: forward = imager axis, up = flight direction, both fixed to the satellite.
        Quaternion mount = satellite.rotation * Quaternion.LookRotation(onboardLookAxisLocal, onboardUpAxisLocal);
        transform.SetPositionAndRotation(satellite.TransformPoint(onboardLocalPosition), mount);
        lookPivot.localRotation = Quaternion.Euler(-lookPitch, lookYaw, 0f);
        lookPivot.localPosition = Vector3.zero;
    }

    void UpdateOrbit(Vector2 stick, Vector2 mouse, Vector2 zoom, float scroll, float dt, bool xr)
    {
        // Trackball: left / right turns around the camera's own up axis, up / down around its own
        // right axis, so there is no limit at the top or bottom; it just keeps going round.
        float turnRight = stick.x * orbitSpeed * dt + mouse.x;
        float turnUp = stick.y * orbitSpeed * dt - mouse.y;
        orbitRotation = orbitRotation * Quaternion.AngleAxis(turnRight, Vector3.up) * Quaternion.AngleAxis(turnUp, Vector3.right);
        orbitRotation = Quaternion.Normalize(orbitRotation);   // no drift after a long session

        orbitDistance = Zoomed(orbitDistance, zoom, scroll, dt);

        // The camera sits on the far side of the orbit rotation and looks straight at the satellite.
        Quaternion orbitRot = orbitRotation;
        Vector3 pos = satellite.position + orbitRot * new Vector3(0f, 0f, -orbitDistance);
        Quaternion rot = orbitRot;
        if (xr && !tiltViewInVR)
        {
            Vector3 flat = Vector3.ProjectOnPlane(orbitRot * Vector3.forward, Vector3.up);
            rot = flat.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(flat, Vector3.up) : rot;
        }
        transform.SetPositionAndRotation(pos, rot);
        lookPivot.localRotation = Quaternion.identity;

        // First time the headset reports a position, put the eye on the orbit point.
        if (xr && !recenteredInOrbit) Recenter();
    }

    // =================================================================================
    //  The 180 degree limit in a headset: a dark hemisphere behind the viewer.
    //  You can't stop someone turning their head, so the back half is "inside the spacecraft".
    // =================================================================================

    void BuildBlinder()
    {
        blinder = new GameObject("Onboard Blinder");
        blinder.transform.SetParent(transform, false);
        blinder.AddComponent<MeshFilter>().sharedMesh = BuildBackHemisphere(blinderRadius, onboardMaxAngle, 16, 48);
        var mr = blinder.AddComponent<MeshRenderer>();
        Material mat = blinderMaterial != null ? blinderMaterial : new Material(Shader.Find("Sprites/Default"));
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        blinder.SetActive(false);
    }

    // Everything more than `openAngle` degrees away from local +Z, as a sphere cap.
    Mesh BuildBackHemisphere(float radius, float openAngle, int rings, int segments)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        for (int i = 0; i <= rings; i++)
        {
            float theta = Mathf.Deg2Rad * Mathf.Lerp(openAngle, 180f, i / (float)rings);
            for (int j = 0; j <= segments; j++)
            {
                float phi = 2f * Mathf.PI * j / segments;
                verts.Add(radius * new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi),
                                               Mathf.Sin(theta) * Mathf.Sin(phi),
                                               Mathf.Cos(theta)));
                cols.Add(blinderColor);
            }
        }
        int row = segments + 1;
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < segments; j++)
            {
                int a = i * row + j, b = a + row;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
            }
        var mesh = new Mesh { name = "Onboard Blinder" };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
