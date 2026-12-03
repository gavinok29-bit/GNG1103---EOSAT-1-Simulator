using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

// =====================================================================================
//  MissionControlButton — a small glowing button on the satellite, labelled MISSION CONTROL.
//  Press it to go to the mission control room (MissionControl scene); the recording carries
//  on from the same moment there.
//
//    Headset: point a controller at it (a laser shows) and pull the trigger (or press A, right hand).
//    Desktop: left click it.
//
//  It sits on the end of the satellite away from the imager and turns with the satellite
//  (it follows the satellite rather than being its child, since SatelliteModel rebuilds the satellite).
//  Hidden in the onboard camera, in the guided tour and while the pause menu is open.
//  Nothing needs setting up: it adds itself to the satellite when the simulator scene loads.
// =====================================================================================

[DefaultExecutionOrder(115)]   // after the satellite and the camera have moved
public class MissionControlButton : MonoBehaviour
{
    public Vector3 localOffset = new Vector3(0f, -0.85f, 0f);   // satellite local -Y = body -Z, away from the imager
    public float size = 0.22f;                                   // units across
    public Color color = new Color(0.25f, 0.75f, 1f, 1f);
    public Color hoverColor = new Color(1f, 0.85f, 0.25f, 1f);
    public float maxDistance = 80f;

    static bool leftOn, rightOn;
    /// <summary>True while that controller points at the button, so its trigger presses the button
    /// instead of changing the playback speed (PlaybackController checks this).</summary>
    public static bool HandOnButton(bool right) { return right ? rightOn : leftOn; }

    VRLinkClient link;
    VRViewRig rig;
    Transform root, label;
    BoxCollider box;
    Renderer body;
    TextMeshPro text;
    Material mat;
    LineRenderer laserL, laserR;
    Material laserMat;
    InputAction trigL, trigR;
    Hand handL, handR;
    bool leaving;

    class Hand
    {
        public InputAction pos, rot, aimPos, aimRot;
    }

    // ---- automatic install --------------------------------------------------------

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => Install();
        Install();
    }

    static void Install()
    {
        if (LaunchSettings.MissionControlMode || LaunchSettings.TutorialMode) return;
        foreach (VRLinkClient l in FindObjectsByType<VRLinkClient>(FindObjectsSortMode.None))
            if (l.satellite != null && l.satellite.GetComponent<MissionControlButton>() == null)
                l.satellite.gameObject.AddComponent<MissionControlButton>().link = l;
    }

    // ---------------------------------------------------------------------------------

    void Awake()
    {
        trigL = new InputAction("MC Button Left", InputActionType.Button, "<XRController>{LeftHand}/{TriggerButton}");
        trigR = new InputAction("MC Button Right", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
        trigR.AddBinding("<XRController>{RightHand}/{PrimaryButton}");   // A accepts too
        handL = MakeHand("LeftHand");
        handR = MakeHand("RightHand");
    }

    static Hand MakeHand(string h)
    {
        return new Hand
        {
            pos = new InputAction("MC Hand Pos " + h, InputActionType.Value, "<XRController>{" + h + "}/devicePosition", expectedControlType: "Vector3"),
            rot = new InputAction("MC Hand Rot " + h, InputActionType.Value, "<XRController>{" + h + "}/deviceRotation", expectedControlType: "Quaternion"),
            aimPos = new InputAction("MC Aim Pos " + h, InputActionType.Value, "<XRController>{" + h + "}/pointerPosition", expectedControlType: "Vector3"),
            aimRot = new InputAction("MC Aim Rot " + h, InputActionType.Value, "<XRController>{" + h + "}/pointerRotation", expectedControlType: "Quaternion"),
        };
    }

    InputAction[] Actions
    {
        get { return new[] { trigL, trigR, handL.pos, handL.rot, handL.aimPos, handL.aimRot, handR.pos, handR.rot, handR.aimPos, handR.aimRot }; }
    }

    void OnEnable() { foreach (InputAction a in Actions) a.Enable(); }
    void OnDisable() { foreach (InputAction a in Actions) a.Disable(); leftOn = rightOn = false; }

    void OnDestroy()
    {
        foreach (InputAction a in Actions) a.Dispose();
        if (mat != null) Destroy(mat);
        if (laserMat != null) Destroy(laserMat);
        if (root != null) Destroy(root.gameObject);
        if (label != null) Destroy(label.gameObject);
    }

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        rig = VRViewRig.Instance;

        BuildButton();

        var lg = new GameObject("Mission Control Button Label");
        label = lg.transform;
        label.SetParent(transform.parent, false);   // not scaled or spun by the satellite
        text = lg.AddComponent<TextMeshPro>();
        label = text.transform;               // TextMeshPro swaps the Transform for a RectTransform
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 0.8f;
        text.fontStyle = FontStyles.Bold;
        text.rectTransform.sizeDelta = new Vector2(3f, 0.6f);

        laserMat = new Material(Shader.Find("Sprites/Default"));
        laserL = MakeLaser("MC Button Laser L");
        laserR = MakeLaser("MC Button Laser R");
    }

    // Not a child of the satellite (SatelliteModel clears the satellite's children when it puts the
    // model in); it follows the satellite in LateUpdate instead.
    void BuildButton()
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = "Mission Control Button";
        root = b.transform;
        root.SetParent(transform.parent, false);
        box = b.GetComponent<BoxCollider>();
        box.isTrigger = true;                 // only for pointing at; nothing bumps into it
        body = b.GetComponent<Renderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        mat = new Material(sh);
        body.sharedMaterial = mat;
        body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        body.receiveShadows = false;
    }

    LineRenderer MakeLaser(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform.parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = laserMat;
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.widthMultiplier = 0.006f;
        lr.startColor = lr.endColor = hoverColor;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }

    void LateUpdate()
    {
        if (label == null || mat == null) return;
        if (root == null) BuildButton();
        if (rig == null) rig = VRViewRig.Instance;
        bool paused = PauseMenu.Instance != null && PauseMenu.Instance.IsOpen;
        bool onboard = rig != null && rig.CurrentView == VRViewRig.View.Onboard;
        bool visible = !onboard && !LaunchSettings.TutorialMode && !leaving;
        root.gameObject.SetActive(visible);
        label.gameObject.SetActive(visible);
        laserL.enabled = laserR.enabled = false;
        leftOn = rightOn = false;
        if (!visible) return;

        // On the satellite, in world units whatever the satellite's scale.
        root.SetPositionAndRotation(transform.position + transform.rotation * localOffset, transform.rotation);
        root.localScale = new Vector3(size, size * 0.4f, size);

        Camera cam = ViewFocus.Get(rig);
        bool hover = false, click = false;
        if (cam != null && !paused)
        {
            if (XRSettings.isDeviceActive)
            {
                hover |= Pointing(handL, trigL, laserL, cam, ref click, out leftOn);
                hover |= Pointing(handR, trigR, laserR, cam, ref click, out rightOn);
            }
            else if (Mouse.current != null)
            {
                RaycastHit hit;
                Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                if (box.Raycast(ray, out hit, maxDistance))
                {
                    hover = true;
                    if (Mouse.current.leftButton.wasPressedThisFrame) click = true;
                }
            }
        }

        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
        Color c = hover ? hoverColor : color * pulse;
        c.a = 1f;
        mat.SetColor("_BaseColor", c);
        mat.color = c;

        // label just past the button, facing the camera
        Vector3 up = rig != null ? rig.transform.up : Vector3.up;
        Vector3 outDir = (root.position - transform.position).normalized;
        label.position = root.position + outDir * 0.3f + up * 0.28f;
        if (cam != null)
        {
            Vector3 away = label.position - cam.transform.position;
            if (away.sqrMagnitude > 1e-6f) label.rotation = Quaternion.LookRotation(away, up);
        }
        text.text = Loc.T("mc_sat_button");
        text.color = hover ? hoverColor : color;

        if (click) { LeanSkin.Click(transform.position); GoToMissionControl(); }
    }

    bool Pointing(Hand h, InputAction trigger, LineRenderer laser, Camera cam, ref bool click, out bool on)
    {
        on = false;
        Transform space = cam.transform.parent;
        if (space == null || h.pos.activeControl == null) return false;
        Vector3 p = space.TransformPoint(VRViewRig.HandPoint(h.pos.ReadValue<Vector3>()));
        Quaternion r = space.rotation * h.rot.ReadValue<Quaternion>();
        if (h.aimPos.activeControl != null && h.aimRot.activeControl != null)
        {
            p = space.TransformPoint(VRViewRig.HandPoint(h.aimPos.ReadValue<Vector3>()));
            r = space.rotation * h.aimRot.ReadValue<Quaternion>();
        }
        var ray = new Ray(p, r * Vector3.forward);
        RaycastHit hit;
        if (!box.Raycast(ray, out hit, maxDistance)) return false;
        on = true;
        laser.enabled = true;
        laser.SetPosition(0, ray.origin);
        laser.SetPosition(1, hit.point);
        if (trigger.WasPressedThisFrame()) click = true;
        return true;
    }

    void GoToMissionControl()
    {
        if (leaving) return;
        if (!Application.CanStreamedLevelBeLoaded(LaunchSettings.MissionControlScene))
        {
            Debug.LogWarning("MissionControlButton: the MissionControl scene is not in the build settings " +
                             "(Tools > EOSAT-1 > Build Mission Control Scene adds it).");
            return;
        }
        leaving = true;
        LaunchSettings.RememberTime(link);
        SceneManager.LoadSceneAsync(LaunchSettings.MissionControlScene);
    }

}
