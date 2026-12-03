using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// =====================================================================================
//  MetaControllerModel — the Meta Quest Touch Plus controllers (from the Meta XR SDK) in place of
//  the XR Interaction Toolkit's generic controller model, everywhere:
//    * the simulator's hands (ControllerVisuals) and the avatar's gloves (PlayerAvatar) use Create()
//    * in the intro screen and the mission control room, the XR Origin's own controller models
//      ("UniversalController") are hidden and the Quest model is put in their place on scene load
//
//  The buttons, trigger, grip and stick on the model move with yours (the SDK's own animations,
//  driven from the Input System here, so OVRInput isn't needed).
//
//  The models are prefabs in Assets/EOSAT/Resources, made from the SDK by MetaControllerModelSetup
//  (an editor script). If they're missing, everything keeps the old model.
// =====================================================================================

public class MetaControllerModel : MonoBehaviour
{
    public static string ResourceName(bool right) { return right ? "MetaQuestTouchPlus_Right" : "MetaQuestTouchPlus_Left"; }

    // The SDK's model is authored at the controller's grip pose: Meta's own OVRControllerPrefab
    // places it with no offset or rotation, so neither do we.
    static readonly Vector3 GripOffset = Vector3.zero;
    static readonly Quaternion GripTilt = Quaternion.identity;

    /// <summary>True when the Quest models are in the project.</summary>
    public static bool Available { get { return Resources.Load<GameObject>(ResourceName(false)) != null; } }

    /// <summary>
    /// A Quest controller for that hand under parent, whose origin is the controller's grip pose
    /// (like the old model). Null if the models aren't in the project.
    /// </summary>
    public static Transform Create(bool right, Transform parent)
    {
        var prefab = Resources.Load<GameObject>(ResourceName(right));
        if (prefab == null) return null;
        var root = new GameObject((right ? "Right" : "Left") + " Quest Controller").transform;
        root.SetParent(parent, false);
        root.gameObject.layer = parent != null ? parent.gameObject.layer : 0;
        Transform model = Instantiate(prefab, root, false).transform;
        model.localPosition = GripOffset;
        model.localRotation = GripTilt;
        SetLayer(model, root.gameObject.layer);
        var m = root.gameObject.AddComponent<MetaControllerModel>();
        m.right = right;
        m.animator = model.GetComponentInChildren<Animator>();
        return root;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    // ---------------------------------------------------------------------------------
    //  Button animation
    // ---------------------------------------------------------------------------------

    bool right;
    Animator animator;
    InputAction primary, secondary, menu, trigger, grip, stick;

    void Start()
    {
        string h = "<XRController>{" + (right ? "RightHand" : "LeftHand") + "}/";
        primary = new InputAction(null, InputActionType.Button, h + "primaryButton");
        secondary = new InputAction(null, InputActionType.Button, h + "secondaryButton");
        menu = new InputAction(null, InputActionType.Button, h + "menuButton");
        trigger = new InputAction(null, InputActionType.Value, h + "trigger", expectedControlType: "Axis");
        grip = new InputAction(null, InputActionType.Value, h + "grip", expectedControlType: "Axis");
        stick = new InputAction(null, InputActionType.Value, h + "thumbstick", expectedControlType: "Vector2");
        foreach (InputAction a in Actions()) a.Enable();
    }

    InputAction[] Actions() { return new[] { primary, secondary, menu, trigger, grip, stick }; }

    void OnDestroy()
    {
        if (primary == null) return;
        foreach (InputAction a in Actions()) a.Dispose();
    }

    void Update()
    {
        if (animator == null || primary == null || animator.runtimeAnimatorController == null) return;
        animator.SetFloat("Button 1", primary.IsPressed() ? 1f : 0f);
        animator.SetFloat("Button 2", secondary.IsPressed() ? 1f : 0f);
        animator.SetFloat("Button 3", menu.IsPressed() ? 1f : 0f);
        animator.SetFloat("Trigger", trigger.ReadValue<float>());
        animator.SetFloat("Grip", grip.ReadValue<float>());
        Vector2 s = stick.ReadValue<Vector2>();
        animator.SetFloat("Joy X", s.x);
        animator.SetFloat("Joy Y", s.y);
    }

    // ---------------------------------------------------------------------------------
    //  Scenes with their own XR Origin (intro screen, mission control): swap the model there
    // ---------------------------------------------------------------------------------

    const string XriModelName = "UniversalController";   // the XR Interaction Toolkit's controller model

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => ReskinScene();
        ReskinScene();
    }

    static void ReskinScene()
    {
        if (!Available) return;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != XriModelName) continue;   // (a swapped one is renamed, so it's done once)
            bool? right = Handedness(t);
            if (right == null) continue;
            Reskin(t, right.Value);
        }
    }

    /// <summary>Hide an old controller model and put the Quest one where it was. False if not available.</summary>
    public static bool Reskin(Transform oldModel, bool right)
    {
        Transform q = Create(right, oldModel.parent);
        if (q == null) return false;
        // The parent is the tracked controller (grip pose), which is where the Quest model belongs.
        // Don't copy the old model's rotation: the lobby turns the generic model 180 degrees, which
        // left the Quest model facing backwards.
        q.localPosition = Vector3.zero;
        q.localRotation = Quaternion.identity;
        q.localScale = Vector3.one;
        SetLayer(q, oldModel.gameObject.layer);
        // hide, don't deactivate: the XR rig may switch the old model on again
        foreach (Renderer r in oldModel.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        oldModel.name = XriModelName + " (replaced by Quest model)";
        return true;
    }

    // Left or right from the names above it ("XR Controller Left", "Left Controller", "LeftHand" ...).
    static bool? Handedness(Transform t)
    {
        for (Transform p = t; p != null; p = p.parent)
        {
            string n = p.name.ToLowerInvariant();
            if (n.Contains("left")) return false;
            if (n.Contains("right")) return true;
        }
        return null;
    }
}
