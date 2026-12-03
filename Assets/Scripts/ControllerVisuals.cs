using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

// =====================================================================================
//  ControllerVisuals — shows your two controllers in the simulator (the intro screen and
//  mission control have their own on the XR Origin).
//
//  Uses the Meta Quest Touch Plus models (MetaControllerModel, the same as the intro screen and
//  mission control), or Assets/EOSAT/Resources/ControllerModel.prefab if they aren't there.
//  Each model follows its controller while the headset is on and that controller is tracked,
//  and hides otherwise (desktop, controller asleep, mission control).
//  The controllers live in the same tracking space as the head camera (VRViewRig's Look Pivot),
//  so they line up with your hands in every camera. On board the camera ignores head movement,
//  so there the hands are placed relative to your head instead.
//
//  Pointer lasers: each controller always shows a faint laser, so you can see where you are
//  pointing before anything is highlighted. While a panel, the MISSION CONTROL button or the
//  camera wheel draws its own (brighter) laser for that hand, this one steps aside.
//
//  Button labels: look down at a controller (bring it into the middle of your view) and small
//  labels fade in next to its buttons saying what each one does (English / French).
//
//  VRViewRig adds this component to itself; nothing needs setting up.
// =====================================================================================

[DefaultExecutionOrder(120)]   // after VRViewRig (100), the panels and the MISSION CONTROL button (115)
public class ControllerVisuals : MonoBehaviour
{
    public const string ModelResource = "ControllerModel";

    [Header("Pointer laser")]
    public bool alwaysShowLaser = true;
    public float laserLength = 3f;
    public float laserWidth = 0.004f;
    public Color laserColor = new Color(0.35f, 0.85f, 1f, 0.55f);

    [Header("Button labels (look at a controller)")]
    public bool showButtonLabels = false;      // off: no text by the wrists (the pause menu's KEYBINDS page lists the controls)
    [Tooltip("The labels show while the controller is within this many degrees of the middle of your view.")]
    public float labelViewAngle = 32f;
    public float labelFadeSpeed = 6f;
    public Color labelColor = new Color(1f, 0.85f, 0.35f, 1f);
    public Color leaderColor = new Color(1f, 0.85f, 0.35f, 0.6f);

    class Label
    {
        public string key;
        public Vector3 anchor;          // the button, in the controller model's local space
        public Vector3 offset;          // where the text sits, in the controller model's local space
        public TextMeshPro text;
        public LineRenderer leader;
    }

    class Hand
    {
        public bool right;
        public InputAction pos, rot, aimPos, aimRot;
        public Transform model;
        public LineRenderer laser;
        public Transform labelRoot;
        public readonly List<Label> labels = new List<Label>();
        public float labelAlpha;
    }

    VRViewRig rig;
    Hand left, right;
    InputAction headPos;
    Material lineMat;

    void Awake()
    {
        rig = GetComponent<VRViewRig>();
        left = MakeHand("LeftHand", false);
        right = MakeHand("RightHand", true);
        headPos = new InputAction("Controller Visuals Head", InputActionType.Value, "<XRHMD>/centerEyePosition",
                                  expectedControlType: "Vector3");
    }

    static Hand MakeHand(string h, bool right)
    {
        return new Hand
        {
            right = right,
            pos = new InputAction("Controller Visual Pos " + h, InputActionType.Value, "<XRController>{" + h + "}/devicePosition",
                                  expectedControlType: "Vector3"),
            rot = new InputAction("Controller Visual Rot " + h, InputActionType.Value, "<XRController>{" + h + "}/deviceRotation",
                                  expectedControlType: "Quaternion"),
            aimPos = new InputAction("Controller Visual Aim Pos " + h, InputActionType.Value, "<XRController>{" + h + "}/pointerPosition",
                                     expectedControlType: "Vector3"),
            aimRot = new InputAction("Controller Visual Aim Rot " + h, InputActionType.Value, "<XRController>{" + h + "}/pointerRotation",
                                     expectedControlType: "Quaternion"),
        };
    }

    IEnumerable<InputAction> Actions()
    {
        foreach (Hand h in new[] { left, right }) { yield return h.pos; yield return h.rot; yield return h.aimPos; yield return h.aimRot; }
        yield return headPos;
    }

    void OnEnable()
    {
        foreach (InputAction a in Actions()) a.Enable();
        Loc.Changed += RefreshLabelText;
        Application.onBeforeRender += Follow;     // last-moment update, so the hands don't lag
    }

    void OnDisable()
    {
        Application.onBeforeRender -= Follow;
        Loc.Changed -= RefreshLabelText;
        foreach (InputAction a in Actions()) a.Disable();
        Show(left, false); Show(right, false);
    }

    void OnDestroy()
    {
        foreach (InputAction a in Actions()) a.Dispose();
        foreach (Hand h in new[] { left, right })
        {
            if (h.model != null) Destroy(h.model.gameObject);
            if (h.laser != null) Destroy(h.laser.gameObject);
            if (h.labelRoot != null) Destroy(h.labelRoot.gameObject);
        }
        if (lineMat != null) Destroy(lineMat);
    }

    void Start()
    {
        var prefab = Resources.Load<GameObject>(ModelResource);
        bool quest = MetaControllerModel.Available;
        if ((prefab == null && !quest) || rig == null || rig.lookPivot == null)
        {
            Debug.LogWarning("ControllerVisuals: controller model or VRViewRig look pivot missing; controllers won't be shown.");
            enabled = false;
            return;
        }
        lineMat = new Material(Shader.Find("Sprites/Default"));
        foreach (Hand h in new[] { left, right })
        {
            // the Meta Quest Touch Plus model (MetaControllerModel), or the old generic one without it
            h.model = quest ? MetaControllerModel.Create(h.right, rig.lookPivot)
                            : Instantiate(prefab, rig.lookPivot, false).transform;
            h.model.name = (h.right ? "Right" : "Left") + " Controller (visual)";
            h.laser = NewLine((h.right ? "Right" : "Left") + " Controller Laser", rig.lookPivot, laserWidth);
            BuildLabels(h);
        }
        Show(left, false); Show(right, false);
    }

    void LateUpdate() { Follow(); }

    void Follow()
    {
        if (left.model == null) return;
        bool on = XRSettings.isDeviceActive && !LaunchSettings.MissionControlMode;
        Vector3 head = Vector3.zero;
        if (rig.CurrentView == VRViewRig.View.Onboard && headPos.activeControl != null)
            head = headPos.ReadValue<Vector3>();      // the onboard camera stays at the eye point
        Place(left, on, head);
        Place(right, on, head);
    }

    void Place(Hand h, bool on, Vector3 headOffset)
    {
        bool tracked = on && h.pos.activeControl != null && h.rot.activeControl != null;
        Show(h, tracked);
        if (!tracked) return;
        h.model.localPosition = h.pos.ReadValue<Vector3>() - headOffset;
        h.model.localRotation = h.rot.ReadValue<Quaternion>();
        UpdateLaser(h, headOffset);
        UpdateLabels(h);
    }

    void Show(Hand h, bool on)
    {
        if (h.model != null && h.model.gameObject.activeSelf != on) h.model.gameObject.SetActive(on);
        if (!on)
        {
            if (h.laser != null) h.laser.enabled = false;
            if (h.labelRoot != null && h.labelRoot.gameObject.activeSelf) h.labelRoot.gameObject.SetActive(false);
            h.labelAlpha = 0f;
        }
    }

    // ---- laser -------------------------------------------------------------------------

    void UpdateLaser(Hand h, Vector3 headOffset)
    {
        if (h.laser == null) return;
        // Something else is drawing a laser for this hand right now (it ends on what it points at).
        bool taken = SatelliteInfoPanel.HandOnPanel(h.right) || MissionControlButton.HandOnButton(h.right)
                     || (h.right && CameraWheel.IsOpen);
        bool show = alwaysShowLaser && !taken && !(PauseMenu.Instance != null && PauseMenu.Instance.IsOpen);
        h.laser.enabled = show;
        if (!show) return;

        Transform space = rig.lookPivot;
        Vector3 p = h.pos.ReadValue<Vector3>() - headOffset;
        Quaternion r = h.rot.ReadValue<Quaternion>();
        if (h.aimPos.activeControl != null && h.aimRot.activeControl != null)
        {
            p = h.aimPos.ReadValue<Vector3>() - headOffset;
            r = h.aimRot.ReadValue<Quaternion>();
        }
        Vector3 start = space.TransformPoint(p);
        Vector3 dir = space.rotation * r * Vector3.forward;
        float s = space.lossyScale.x > 1e-6f ? space.lossyScale.x : 1f;
        h.laser.widthMultiplier = laserWidth * s;
        h.laser.SetPosition(0, start);
        h.laser.SetPosition(1, start + dir * laserLength * s);
        h.laser.startColor = laserColor;
        h.laser.endColor = new Color(laserColor.r, laserColor.g, laserColor.b, 0f);   // fades out
    }

    LineRenderer NewLine(string name, Transform parent, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = lineMat;
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.widthMultiplier = width;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.enabled = false;
        return lr;
    }

    // ---- button labels -----------------------------------------------------------------

    // Which part of the controller model each label points at. Each row lists the part in the Meta
    // Quest Touch Plus model first, then in the XR Interaction Toolkit's universal controller
    // (Button_A = lower face button = A / X, Button_B = B / Y).
    void BuildLabels(Hand h)
    {
        h.labelRoot = new GameObject((h.right ? "Right" : "Left") + " Controller Labels").transform;
        h.labelRoot.SetParent(h.model, false);

        string side = h.right ? "r" : "l";
        // key, model parts, row (0 = top). The text column sits beside the controller, away from the other hand.
        var rows = h.right
            ? new[] { new[] { "ctl_r_b", "b_button_b", "Button_B" }, new[] { "ctl_r_a", "b_button_a", "Button_A" },
                      new[] { "ctl_r_stick", "right_b_thumbstick", "ThumbStick" },
                      new[] { "ctl_r_trigger", "right_b_trigger_front", "Trigger" }, new[] { "ctl_r_grip", "right_b_trigger_grip", "Bumper" } }
            : new[] { new[] { "ctl_l_y", "b_button_y", "Button_B" }, new[] { "ctl_l_x", "b_button_x", "Button_A" },
                      new[] { "ctl_l_stick", "left_b_thumbstick", "ThumbStick" }, new[] { "ctl_l_menu", "left_b_button_oculus", "Button_Home" },
                      new[] { "ctl_l_trigger", "left_b_trigger_front", "Trigger" }, new[] { "ctl_l_grip", "left_b_trigger_grip", "Bumper" } };

        float sideX = h.right ? 0.075f : -0.075f;
        for (int i = 0; i < rows.Length; i++)
        {
            var l = new Label { key = rows[i][0] };
            l.anchor = PartCentre(h.model, rows[i][1], rows[i][2]);
            l.offset = new Vector3(sideX, 0.065f - i * 0.022f, l.anchor.z * 0.3f);

            var go = new GameObject("Label " + rows[i][0]);
            go.transform.SetParent(h.labelRoot, false);
            go.transform.localPosition = l.offset;
            l.text = go.AddComponent<TextMeshPro>();
            l.text.rectTransform.sizeDelta = new Vector2(0.15f, 0.02f);
            l.text.rectTransform.pivot = new Vector2(h.right ? 0f : 1f, 0.5f);   // grows away from the controller
            l.text.enableAutoSizing = true;
            l.text.fontSizeMin = 0.02f;
            l.text.fontSizeMax = 0.12f;
            l.text.alignment = h.right ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
            l.text.textWrappingMode = TextWrappingModes.NoWrap;
            l.text.color = labelColor;
            l.text.outlineWidth = 0.2f;
            l.text.outlineColor = new Color32(0, 0, 0, 200);
            l.text.sortingOrder = 30;

            l.leader = NewLine("Leader " + side + i, h.labelRoot, 0.0012f);
            l.leader.useWorldSpace = false;
            h.labels.Add(l);
        }
        RefreshLabelText();
        h.labelRoot.gameObject.SetActive(false);
    }

    static Vector3 PartCentre(Transform model, params string[] parts)
    {
        foreach (string part in parts)
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != part) continue;
                Renderer r = t.GetComponent<Renderer>();
                Vector3 world = r != null && !(r is SkinnedMeshRenderer) ? r.bounds.center : t.position;
                return model.InverseTransformPoint(world);
            }
        return Vector3.zero;
    }

    void RefreshLabelText()
    {
        foreach (Hand h in new[] { left, right })
            foreach (Label l in h.labels)
                if (l.text != null) l.text.text = Loc.T(l.key);
    }

    void UpdateLabels(Hand h)
    {
        if (h.labelRoot == null) return;
        Camera cam = rig.viewCamera;
        bool want = false;
        if (showButtonLabels && cam != null && !(PauseMenu.Instance != null && PauseMenu.Instance.IsOpen))
        {
            Vector3 toHand = h.model.position - cam.transform.position;
            want = toHand.sqrMagnitude > 1e-6f && Vector3.Angle(cam.transform.forward, toHand) < labelViewAngle;
        }
        h.labelAlpha = Mathf.MoveTowards(h.labelAlpha, want ? 1f : 0f, Time.unscaledDeltaTime * labelFadeSpeed);
        bool active = h.labelAlpha > 0.01f;
        if (h.labelRoot.gameObject.activeSelf != active) h.labelRoot.gameObject.SetActive(active);
        if (!active) return;

        // Keep the text upright and facing you whichever way the controller is turned.
        Vector3 up = rig.lookPivot.up;
        foreach (Label l in h.labels)
        {
            Transform t = l.text.transform;
            Vector3 away = t.position - cam.transform.position;
            if (away.sqrMagnitude > 1e-8f) t.rotation = Quaternion.LookRotation(away, up);
            Color c = labelColor; c.a *= h.labelAlpha;
            l.text.color = c;
            Color lc = leaderColor; lc.a *= h.labelAlpha;
            l.leader.startColor = lc; l.leader.endColor = lc;
            l.leader.SetPosition(0, l.anchor);
            l.leader.SetPosition(1, l.offset);
            l.leader.widthMultiplier = 0.0012f * h.model.lossyScale.x;
        }
    }
}
