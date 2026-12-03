using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

// =====================================================================================
//  MenuPointer — point at the intro-screen buttons and click them.
//
//  Headset: a laser comes out of each controller; pull that controller's trigger to click
//  (or press A on the right controller).
//  Desktop (no headset): the mouse pointer; left click to press.
//  It uses ordinary physics raycasts against the buttons' box colliders, so it doesn't
//  need an EventSystem or XR interactors.
//  While a menu that is drawn over everything is open (exclusiveRoot, the pause menu), the
//  laser only tests that menu's own colliders, stops on its panel, and is drawn over it too,
//  on its layer (so the AR view's camera sees it).
//  Put this on the XR Origin (the setup menu does that).
// =====================================================================================

public class MenuPointer : MonoBehaviour
{
    const int OnTopOrder = 30;                // over the pause menu's cards (18), buttons (19) and text (20)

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
    [Tooltip("While set (the pause menu is open), the laser only hits things inside this object and stops on it.")]
    public Transform exclusiveRoot;
    [Tooltip("The controllers are in VRViewRig's tracking space (the pause menu's pointer). In the onboard view the " +
             "camera ignores head movement, so the head's position comes off the controllers too, like the other lasers.")]
    public bool followViewRig;

    class Hand
    {
        public Transform t;
        public InputAction trigger;
        public InputAction aimPos, aimRot;     // OpenXR "pointer" (aim) pose, if the controller has one
        public LineRenderer line;
        public Transform dot;
        public MeshRenderer dotRenderer;
        public MenuButton hover;
    }

    const int LaserSortingOrder = 25;          // pause menu: card 18, buttons 19, text 20

    Hand left, right;
    MenuButton mouseHover;
    Material laserMat, laserOnTopMat;

    void Awake()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (leftController == null || rightController == null) FindControllers();

        laserMat = new Material(Shader.Find("Sprites/Default"));
        // Same trick as the pause menu itself: a UI material that ignores depth, so nothing hides the beam.
        laserOnTopMat = new Material(UnityEngine.UI.Graphic.defaultGraphicMaterial) { name = "Menu Laser (on top)" };
        laserOnTopMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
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
        if (hand == "RightHand") h.trigger.AddBinding("<XRController>{RightHand}/{PrimaryButton}");   // A accepts too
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
        h.line.sortingOrder = LaserSortingOrder;   // over the pause menu's always-on-top card, so the end shows on it

        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dot.name = "Laser Dot";
        dot.layer = gameObject.layer;
        Destroy(dot.GetComponent<Collider>());
        dot.transform.SetParent(go.transform, false);
        dot.transform.localScale = Vector3.one * 0.03f;
        var mr = dot.GetComponent<MeshRenderer>();
        mr.sharedMaterial = laserMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.sortingOrder = LaserSortingOrder;
        h.dot = dot.transform;
        h.dotRenderer = mr;
        return h;
    }

    void OnDestroy()
    {
        foreach (Hand h in new[] { left, right })
            if (h != null) { h.trigger.Dispose(); h.aimPos.Dispose(); h.aimRot.Dispose(); }
        if (laserMat != null) Destroy(laserMat);
        if (laserOnTopMat != null) Destroy(laserOnTopMat);
    }

    void Update()
    {
        bool xr = XRSettings.isDeviceActive;
        Physics.SyncTransforms();              // menus that follow your head moved since the last physics step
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
        Style(h);

        // Prefer the controller's aim pose (made for pointing); fall back to the grip pose.
        Vector3 pos = h.t.position;
        Quaternion rot = h.t.rotation;
        Transform space = h.t.parent;          // tracking space (Camera Offset)
        if (space != null)
        {
            bool aim = h.aimRot.activeControl != null && h.aimPos.activeControl != null;
            Vector3 local = aim ? h.aimPos.ReadValue<Vector3>() : h.t.localPosition;
            if (followViewRig) local = VRViewRig.HandPoint(local);
            pos = space.TransformPoint(local);
            rot = space.rotation * (aim ? h.aimRot.ReadValue<Quaternion>() : h.t.localRotation);
        }
        rot *= Quaternion.Euler(laserPitch, 0f, 0f);
        Ray ray = new Ray(pos, rot * Vector3.forward);
        MenuButton hit = null;
        Vector3 end = ray.origin + ray.direction * MissLength(ray);
        RaycastHit info;
        if (FirstHit(ray, maxDistance, out info, out hit))
        {
            end = info.point;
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

    // With an always-on-top menu open (exclusiveRoot) the beam and its dot are drawn over it, on its layer;
    // drawn normally, the menu covers the end of the beam and the dot, so the beam seems to go through it.
    void Style(Hand h)
    {
        bool onTop = exclusiveRoot != null;
        Material m = onTop ? laserOnTopMat : laserMat;
        if (h.line.sharedMaterial != m)
        {
            h.line.sharedMaterial = m;
            h.dotRenderer.sharedMaterial = m;
            h.line.sortingOrder = h.dotRenderer.sortingOrder = onTop ? OnTopOrder : 0;
        }
        int layer = onTop ? exclusiveRoot.gameObject.layer : gameObject.layer;
        if (h.line.gameObject.layer != layer) h.line.gameObject.layer = h.dot.gameObject.layer = layer;
    }

    // How far the beam reaches when it hits nothing. With an always-on-top menu open it stops at the
    // menu's plane: past that it would be behind the menu, yet still drawn over it.
    float MissLength(Ray ray)
    {
        if (exclusiveRoot == null) return maxDistance;
        float d;
        var plane = new Plane(exclusiveRoot.forward, exclusiveRoot.position);
        if (plane.Raycast(ray, out d) && d > 0f) return Mathf.Min(d, maxDistance);
        return Mathf.Min(1f, maxDistance);
    }

    void UpdateMouse(bool active)
    {
        Mouse m = Mouse.current;
        if (!active || m == null || viewCamera == null) { SetHover(ref mouseHover, null); return; }
        // Hold right mouse to look around (PlatformLocomotion); don't click while looking.
        Ray ray = viewCamera.ScreenPointToRay(m.position.ReadValue());
        MenuButton hit = null;
        RaycastHit info;
        FirstHit(ray, 100f, out info, out hit);
        SetHover(ref mouseHover, hit);
        if (hit != null && m.leftButton.wasPressedThisFrame) hit.Click();
    }

    // The nearest button along the ray. Solid room parts (walls, monitor frames) don't block it,
    // since the buttons sit on them; with no button, the nearest surface (for the laser's end).
    // A menu panel (MenuBlocker, e.g. the pause menu's card) is different: it is drawn on top of
    // everything, so the laser stops on it even when a wall is nearer, and buttons behind it can't be hit.
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly List<Collider> menuColliders = new List<Collider>();

    bool FirstHit(Ray ray, float distance, out RaycastHit info, out MenuButton button)
    {
        if (exclusiveRoot != null) return FirstMenuHit(ray, distance, out info, out button);
        info = default(RaycastHit);
        button = null;
        int n = Physics.RaycastNonAlloc(ray, hits, distance, raycastMask, QueryTriggerInteraction.Collide);
        float bestButton = float.MaxValue, bestAny = float.MaxValue, bestPanel = float.MaxValue;
        bool any = false;
        RaycastHit nearest = default(RaycastHit), panel = default(RaycastHit);
        for (int i = 0; i < n; i++)
        {
            if (hits[i].distance < bestAny) { bestAny = hits[i].distance; nearest = hits[i]; any = true; }
            if (hits[i].collider.GetComponent<MenuBlocker>() != null && hits[i].distance < bestPanel)
            { bestPanel = hits[i].distance; panel = hits[i]; }
            MenuButton b = hits[i].collider.GetComponentInParent<MenuButton>();
            if (b != null && hits[i].distance < bestButton) { bestButton = hits[i].distance; button = b; info = hits[i]; }
        }
        if (button != null && bestButton > bestPanel) button = null;     // hidden behind a menu panel
        if (button == null && any) info = bestPanel < float.MaxValue ? panel : nearest;
        return any;
    }

    // Only the open menu: test its own colliders (buttons and the panel's Laser Stop) one by one. A scene
    // raycast returns at most 32 hits in no particular order, so the satellite, the info panels or the
    // room along the ray could push the menu out of the list; this way nothing else counts, whatever
    // layer the menu is on (the AR view moves it to its own).
    bool FirstMenuHit(Ray ray, float distance, out RaycastHit info, out MenuButton button)
    {
        info = default(RaycastHit);
        button = null;
        exclusiveRoot.GetComponentsInChildren(false, menuColliders);
        float bestButton = float.MaxValue, bestAny = float.MaxValue;
        bool any = false;
        RaycastHit nearest = default(RaycastHit), hit;
        foreach (Collider c in menuColliders)
        {
            if (!c.enabled || !c.Raycast(ray, out hit, distance)) continue;
            if (hit.distance < bestAny) { bestAny = hit.distance; nearest = hit; any = true; }
            MenuButton b = c.GetComponentInParent<MenuButton>();
            if (b != null && hit.distance < bestButton) { bestButton = hit.distance; button = b; info = hit; }
        }
        if (button == null && any) info = nearest;
        return any;
    }

    static void SetHover(ref MenuButton current, MenuButton next)
    {
        if (current == next) return;
        if (current != null) current.SetHover(false);
        current = next;
        if (current != null) current.SetHover(true);
    }
}
