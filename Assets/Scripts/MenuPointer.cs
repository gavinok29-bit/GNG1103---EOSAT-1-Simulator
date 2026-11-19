using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  MenuPointer — point at the intro-screen buttons and click them.
//
//  Headset: a laser comes out of each controller; pull that controller's trigger to click.
//  Desktop (no headset): the mouse pointer; left click to press.
//  It uses ordinary physics raycasts against the buttons' box colliders, so it doesn't
//  need an EventSystem or XR interactors.
//  Put this on the XR Origin (the setup menu does that).
// =====================================================================================

public class MenuPointer : MonoBehaviour
{
    public Camera viewCamera;                 // the head camera
    public Transform leftController;          // found automatically if empty
    public Transform rightController;
    public float maxDistance = 15f;
    public Color laserColor = new Color(0.35f, 0.85f, 1f, 0.9f);
    public Color laserHoverColor = new Color(1f, 0.85f, 0.25f, 1f);
    public float laserWidth = 0.006f;
    [Tooltip("Tilt the laser down from the controller's grip direction (degrees).")]
    public float laserPitch = 0f;
    [Tooltip("Layers the pointer can hit (mission control limits it to its own room).")]
    public LayerMask raycastMask = ~0;

    class Hand
    {
        public Transform t;
        public InputAction trigger;
        public InputAction aimPos, aimRot;     // OpenXR "pointer" (aim) pose, if the controller has one
        public LineRenderer line;
        public Transform dot;
        public MenuButton hover;
    }

    Hand left, right;
    MenuButton mouseHover;
    Material laserMat;

    void Awake()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (leftController == null || rightController == null) FindControllers();

        laserMat = new Material(Shader.Find("Sprites/Default"));
        left = MakeHand(leftController, "LeftHand");
        right = MakeHand(rightController, "RightHand");
    }

    void FindControllers()
    {
        // Controllers are the tracked objects that follow a hand (TrackedPoseDriver bound to LeftHand/RightHand).
        foreach (TrackedPoseDriver tpd in GetComponentsInChildren<TrackedPoseDriver>(true))
        {
            InputAction a = tpd.positionInput.action;
            if (a == null) continue;
            string paths = "";
            foreach (InputBinding b in a.bindings) paths += b.path;
            if (leftController == null && paths.Contains("LeftHand")) leftController = tpd.transform;
            if (rightController == null && paths.Contains("RightHand")) rightController = tpd.transform;
        }
        if (leftController == null) leftController = FindByName(transform, "Left");
        if (rightController == null) rightController = FindByName(transform, "Right");
    }

    static Transform FindByName(Transform root, string part)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Controller") && t.name.Contains(part)) return t;
        return null;
    }

    Hand MakeHand(Transform t, string hand)
    {
        var h = new Hand { t = t };
        h.trigger = new InputAction("Menu Select", InputActionType.Button, "<XRController>{" + hand + "}/{TriggerButton}");
        h.aimPos = new InputAction("Aim Position", InputActionType.Value, "<XRController>{" + hand + "}/pointerPosition",
                                   expectedControlType: "Vector3");
        h.aimRot = new InputAction("Aim Rotation", InputActionType.Value, "<XRController>{" + hand + "}/pointerRotation",
                                   expectedControlType: "Quaternion");
        h.trigger.Enable(); h.aimPos.Enable(); h.aimRot.Enable();
        if (t == null) return h;

        var go = new GameObject("Menu Laser");
        go.layer = gameObject.layer;          // seen by a camera that only draws this rig's layer
        go.transform.SetParent(transform, false);
        h.line = go.AddComponent<LineRenderer>();
        h.line.sharedMaterial = laserMat;
        h.line.positionCount = 2;
        h.line.useWorldSpace = true;
        h.line.widthMultiplier = laserWidth;
        h.line.numCapVertices = 2;
        h.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dot.name = "Laser Dot";
        dot.layer = gameObject.layer;
        Destroy(dot.GetComponent<Collider>());
        dot.transform.SetParent(go.transform, false);
        dot.transform.localScale = Vector3.one * 0.03f;
        var mr = dot.GetComponent<MeshRenderer>();
        mr.sharedMaterial = laserMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        h.dot = dot.transform;
        return h;
    }

    void OnDestroy()
    {
        foreach (Hand h in new[] { left, right })
            if (h != null) { h.trigger.Dispose(); h.aimPos.Dispose(); h.aimRot.Dispose(); }
        if (laserMat != null) Destroy(laserMat);
    }

    void Update()
    {
        bool xr = XRSettings.isDeviceActive;
        UpdateHand(left, xr);
        UpdateHand(right, xr);
        UpdateMouse(!xr);
    }

    void UpdateHand(Hand h, bool active)
    {
        if (h.line == null) return;
        h.line.enabled = active;
        h.dot.gameObject.SetActive(false);
        if (!active) { SetHover(ref h.hover, null); return; }

        // Prefer the controller's aim pose (made for pointing); fall back to the grip pose.
        Vector3 pos = h.t.position;
        Quaternion rot = h.t.rotation;
        Transform space = h.t.parent;          // tracking space (Camera Offset)
        if (space != null && h.aimRot.activeControl != null && h.aimPos.activeControl != null)
        {
            pos = space.TransformPoint(h.aimPos.ReadValue<Vector3>());
            rot = space.rotation * h.aimRot.ReadValue<Quaternion>();
        }
        rot *= Quaternion.Euler(laserPitch, 0f, 0f);
        Ray ray = new Ray(pos, rot * Vector3.forward);
        MenuButton hit = null;
        Vector3 end = ray.origin + ray.direction * maxDistance;
        RaycastHit info;
        if (Physics.Raycast(ray, out info, maxDistance, raycastMask, QueryTriggerInteraction.Collide))
        {
            end = info.point;
            hit = info.collider.GetComponentInParent<MenuButton>();
            h.dot.gameObject.SetActive(true);
            h.dot.position = end;
        }
        SetHover(ref h.hover, hit);

        Color c = hit != null ? laserHoverColor : laserColor;
        h.line.startColor = c;
        h.line.endColor = new Color(c.r, c.g, c.b, hit != null ? c.a : 0.1f);
        h.line.SetPosition(0, ray.origin);
        h.line.SetPosition(1, end);

        if (hit != null && h.trigger.WasPressedThisFrame()) hit.Click();
    }

    void UpdateMouse(bool active)
    {
        Mouse m = Mouse.current;
        if (!active || m == null || viewCamera == null) { SetHover(ref mouseHover, null); return; }
        // Hold right mouse to look around (PlatformLocomotion); don't click while looking.
        Ray ray = viewCamera.ScreenPointToRay(m.position.ReadValue());
        MenuButton hit = null;
        RaycastHit info;
        if (Physics.Raycast(ray, out info, 100f, raycastMask, QueryTriggerInteraction.Collide))
            hit = info.collider.GetComponentInParent<MenuButton>();
        SetHover(ref mouseHover, hit);
        if (hit != null && m.leftButton.wasPressedThisFrame) hit.Click();
    }

    static void SetHover(ref MenuButton current, MenuButton next)
    {
        if (current == next) return;
        if (current != null) current.SetHover(false);
        current = next;
        if (current != null) current.SetHover(true);
    }
}
