using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

// =====================================================================================
//  CameraWheel — pick a camera from a wheel instead of flipping through them, and a small
//  label at the top of the view that says which camera you are in.
//
//                     Headset                                  Desktop
//    open the wheel   hold A (right controller)                hold E
//    choose           tilt the right thumbstick toward one     move the mouse toward one
//    switch           let go of A                              let go of E
//  The wheel opens in the bottom-right corner of the view.
//  Letting go with nothing highlighted (stick / mouse in the middle) keeps the camera you had.
//  While the wheel is open the stick and mouse don't move the camera.
//
//  Cameras (VRViewRig): FREE CAMERA, ONBOARD CAMERA, SATELLITE FIXED, SUN FIXED, PANELS FIXED.
//  VRViewRig adds this component to itself; nothing needs setting up.
// =====================================================================================

[DefaultExecutionOrder(95)]   // before VRViewRig (100) reads the sticks this frame
// The wheel and the camera name are children of the head camera, so they stay in front of your eyes.
public class CameraWheel : MonoBehaviour
{
    [Header("Wheel")]
    public float wheelDistance = 1.0f;          // in front of your eyes (units)
    public float wheelSize = 0.45f;             // across (units)
    [Tooltip("Headset: how far right / down the wheel sits, in degrees from straight ahead.")]
    public Vector2 headsetCornerDegrees = new Vector2(18f, -15f);
    public float mouseRadiusPixels = 120f;      // mouse movement that reaches the edge of the wheel
    [Range(0.1f, 0.9f)] public float deadZone = 0.35f;
    public Color tileColor = new Color(0.02f, 0.05f, 0.10f, 0.88f);
    public Color tileHighlight = new Color(0.20f, 0.55f, 0.95f, 0.95f);
    public Color currentColor = new Color(0.45f, 1.00f, 0.55f, 1f);   // text of the camera you are in
    public Color textColor = new Color(0.88f, 0.95f, 1f, 1f);

    [Header("Camera name at the top of the view")]
    public bool showIndicator = true;
    public float indicatorDistance = 1.2f;
    [Range(0.3f, 1f)] public float desktopIndicatorHeight = 0.82f;   // fraction of the way to the top edge
    public float headsetIndicatorAngle = 22f;                        // degrees above straight ahead

    const int UiLayer = 5;
    const float CanvasPixels = 600f;

    VRViewRig rig;
    InputAction openAction, stickAction;
    bool open;
    Vector2 pointer;
    int highlighted = -1;

    Transform wheel;
    Image[] tiles, tileOutlines;
    TextMeshProUGUI[] labels;
    RectTransform dot;
    TextMeshProUGUI wheelTitle, wheelHint;

    Transform indicator;
    TextMeshProUGUI indicatorText;
    Image indicatorBg;
    VRViewRig.View shownView;
    string shownName;
    float flashUntil;

    void Awake()
    {
        rig = GetComponent<VRViewRig>();
        openAction = new InputAction("Camera Wheel", InputActionType.Button);
        openAction.AddBinding("<Keyboard>/e");
        openAction.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
        stickAction = new InputAction("Camera Wheel Pick", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}",
                                      expectedControlType: "Vector2");
    }

    void OnEnable() { openAction.Enable(); stickAction.Enable(); }

    void OnDisable()
    {
        openAction.Disable(); stickAction.Disable();
        Close(false);
    }

    void OnDestroy()
    {
        openAction.Dispose(); stickAction.Dispose();
        if (wheel != null) Destroy(wheel.gameObject);
        if (indicator != null) Destroy(indicator.gameObject);
    }

    void Start()
    {
        if (rig == null || rig.viewCamera == null) { enabled = false; return; }
        BuildWheel();
        BuildIndicator();
        wheel.gameObject.SetActive(false);
        shownView = rig.CurrentView;
        rig.ViewChanged += v => flashUntil = Time.unscaledTime + 1.5f;
    }

    void Update()
    {
        if (wheel == null) return;
        bool paused = PauseMenu.Instance != null && PauseMenu.Instance.IsOpen;

        // the guided tour uses A / E for its own buttons, so the wheel stays shut during it
        bool tour = TutorialController.Instance != null;
        if (!open && openAction.WasPressedThisFrame() && !paused && !tour) Open();
        if (open)
        {
            if (paused) Close(false);
            else
            {
                UpdatePointer();
                if (openAction.WasReleasedThisFrame() || !openAction.IsPressed()) Close(true);
            }
        }
        UpdateIndicator();
    }


    // ---- open / choose / close -------------------------------------------------------

    void Open()
    {
        open = true;
        pointer = Vector2.zero;
        highlighted = -1;
        rig.InputBlocked = true;
        RefreshWheel();
        Vector2 c = WheelCorner();
        Place(wheel, wheelDistance, c.y, c.x);
        wheel.gameObject.SetActive(true);
    }

    void Close(bool choose)
    {
        if (!open) return;
        open = false;
        if (rig != null) rig.InputBlocked = false;
        if (wheel != null) wheel.gameObject.SetActive(false);
        if (choose && highlighted >= 0)
        {
            VRViewRig.View v = VRViewRig.AllViews[highlighted];
            if (v != rig.CurrentView) rig.SetView(v);
            LeanSkin.Click(rig.viewCamera.transform.position);
        }
        highlighted = -1;
    }

    void UpdatePointer()
    {
        if (XRSettings.isDeviceActive)
        {
            pointer = stickAction.ReadValue<Vector2>();
        }
        else if (Mouse.current != null)
        {
            pointer += Mouse.current.delta.ReadValue() / Mathf.Max(1f, mouseRadiusPixels);
            if (pointer.magnitude > 1f) pointer = pointer.normalized;
        }

        int n = VRViewRig.AllViews.Length;
        int pick = -1;
        if (pointer.magnitude >= deadZone)
        {
            // Item 0 at the top, then clockwise.
            float angle = Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg;   // 0 = up, 90 = right
            pick = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / (360f / n)) % n;
        }
        if (pick != highlighted) { highlighted = pick; RefreshWheel(); }

        float r = CanvasPixels * 0.5f * 0.62f;
        dot.anchoredPosition = Vector2.ClampMagnitude(pointer, 1f) * r;
    }

    void RefreshWheel()
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            VRViewRig.View v = VRViewRig.AllViews[i];
            bool current = v == rig.CurrentView;
            bool hi = i == highlighted;
            if (wheel.gameObject.activeInHierarchy)
            {
                LeanSkin.Fade(tiles[i], hi ? tileHighlight : tileColor, 0.1f);   // LeanTransition
                LeanSkin.Fade(tileOutlines[i], OutlineColor(hi), 0.1f);
                LeanSkin.Pop(tiles[i].transform, hi ? 1.08f : 1f, 0.15f);
            }
            else
            {
                tiles[i].color = hi ? tileHighlight : tileColor;
                if (tileOutlines[i] != null) tileOutlines[i].color = OutlineColor(hi);
                tiles[i].transform.localScale = Vector3.one;
            }
            labels[i].color = current ? currentColor : textColor;
            labels[i].text = VRViewRig.ViewName(v) + (current ? "\n<size=60%>" + Loc.T("cam_current") + "</size>" : "");
        }
        wheelTitle.text = Loc.T("cam_wheel_title");
        wheelHint.text = Loc.T(XRSettings.isDeviceActive ? "cam_wheel_hint_vr" : "cam_wheel_hint_keys");
    }

    // ---- indicator -------------------------------------------------------------------

    void UpdateIndicator()
    {
        if (indicator == null) return;
        bool on = showIndicator && !open && TutorialController.Instance == null;   // the tour has its own screen
        if (indicator.gameObject.activeSelf != on) indicator.gameObject.SetActive(on);
        if (!on) return;
        Place(indicator, indicatorDistance, IndicatorHeight());

        string name = VRViewRig.ViewName(rig.CurrentView);
        if (name != shownName || rig.CurrentView != shownView)
        {
            shownName = name;
            shownView = rig.CurrentView;
            indicatorText.text = name;
        }
        bool flash = Time.unscaledTime < flashUntil;
        indicatorText.color = flash ? currentColor : textColor;
        indicatorBg.color = flash ? new Color(0.05f, 0.25f, 0.10f, 0.85f) : new Color(0.02f, 0.05f, 0.10f, 0.6f);
    }

    float IndicatorHeight()
    {
        Camera cam = rig.viewCamera;
        if (XRSettings.isDeviceActive || cam == null)
            return indicatorDistance * Mathf.Tan(headsetIndicatorAngle * Mathf.Deg2Rad);
        return indicatorDistance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * desktopIndicatorHeight;
    }

    // The canvases are children of the camera: `distance` straight ahead, `up` above the centre.
    // Bottom-right corner of the view (desktop: just inside the screen edge; headset: off to the
    // lower right, where it's easy to glance at without blocking the view).
    Vector2 WheelCorner()
    {
        Camera cam = rig.viewCamera;
        float d = wheelDistance;
        if (XRSettings.isDeviceActive || cam == null)
            return new Vector2(d * Mathf.Tan(headsetCornerDegrees.x * Mathf.Deg2Rad), d * Mathf.Tan(headsetCornerDegrees.y * Mathf.Deg2Rad));
        float halfH = d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float halfW = halfH * cam.aspect;
        float half = wheelSize * 0.5f, margin = 0.03f * d;
        return new Vector2(halfW - half - margin, -(halfH - half - margin));
    }

    static void Place(Transform t, float distance, float up, float right)
    {
        t.localPosition = new Vector3(right, up, distance);
        t.localRotation = Quaternion.identity;
    }

    static void Place(Transform t, float distance, float up)
    {
        t.localPosition = new Vector3(0f, up, distance);
        t.localRotation = Quaternion.identity;
    }

    // ---- building --------------------------------------------------------------------

    void BuildWheel()
    {
        wheel = NewCanvas("Camera Wheel", new Vector2(CanvasPixels, CanvasPixels), wheelSize / CanvasPixels);
        int n = VRViewRig.AllViews.Length;
        tiles = new Image[n];
        tileOutlines = new Image[n];
        labels = new TextMeshProUGUI[n];
        float radius = CanvasPixels * 0.5f * 0.62f;
        for (int i = 0; i < n; i++)
        {
            float a = i * (360f / n) * Mathf.Deg2Rad;                           // 0 = top, clockwise
            Vector2 pos = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius;
            tiles[i] = NewImage(wheel, "Tile " + i, pos, new Vector2(190f, 78f), tileColor);
            LeanSkin.MakeRounded(tiles[i], 18f);                          // Lean GUI look
            tileOutlines[i] = LeanSkin.Decorate(tiles[i], OutlineColor(false), 18f);
            LeanSkin.Backing(tiles[i].rectTransform, tileColor, new Vector2(190f, 78f), 9f);   // stays sharp while tumbling
            labels[i] = NewText(tiles[i].transform, "Label", Vector2.zero, new Vector2(180f, 72f), 26f, TextAlignmentOptions.Center);
        }

        Image centre = NewImage(wheel, "Centre", Vector2.zero, new Vector2(150f, 150f), new Color(0.02f, 0.05f, 0.10f, 0.7f));
        Pill(centre, 75f);
        LeanSkin.Backing(centre.rectTransform, new Color(0.02f, 0.05f, 0.10f, 1f), new Vector2(150f, 150f), 22f);
        Image ring = LeanSkin.Decorate(centre, new Color(0.35f, 0.75f, 1f, 0.8f), 75f);
        if (ring != null && UiTheme.Get().pillOutline != null) { ring.sprite = UiTheme.Get().pillOutline; ring.pixelsPerUnitMultiplier = 52f / 75f; }
        wheelTitle = NewText(wheel, "Title", Vector2.zero, new Vector2(140f, 60f), 24f, TextAlignmentOptions.Center);
        wheelTitle.color = textColor;
        wheelTitle.fontStyle = FontStyles.Bold;
        wheelHint = NewText(wheel, "Hint", new Vector2(0f, -CanvasPixels * 0.5f + 8f), new Vector2(CanvasPixels, 40f), 18f,
                            TextAlignmentOptions.Center);
        wheelHint.color = new Color(0.6f, 0.75f, 0.9f);
        Image dotImage = NewImage(wheel, "Pointer", Vector2.zero, new Vector2(18f, 18f), currentColor);
        Pill(dotImage, 9f);
        dot = (RectTransform)dotImage.transform;
    }

    void BuildIndicator()
    {
        indicator = NewCanvas("Camera Name", new Vector2(420f, 52f), 0.0009f);
        indicatorBg = NewImage(indicator, "Background", Vector2.zero, new Vector2(420f, 52f), new Color(0.02f, 0.05f, 0.10f, 0.6f));
        Pill(indicatorBg, 26f);                                           // Lean GUI pill
        LeanSkin.Backing(indicatorBg.rectTransform, new Color(0.02f, 0.05f, 0.10f, 1f), new Vector2(420f, 52f), 13f);
        indicatorText = NewText(indicator, "Text", Vector2.zero, new Vector2(400f, 48f), 30f, TextAlignmentOptions.Center);
        indicatorText.fontStyle = FontStyles.Bold;
        indicatorText.color = textColor;
    }

    Transform NewCanvas(string name, Vector2 pixels, float unitsPerPixel)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = UiLayer;
        Transform head = rig.viewCamera.transform;
        go.transform.SetParent(head, false);
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        c.sortingOrder = 100;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = pixels;
        // Same size whatever the rig's scale.
        float s = head.lossyScale.x;
        rt.localScale = Vector3.one * unitsPerPixel / (s > 1e-6f ? s : 1f);
        return go.transform;
    }

    static Color OutlineColor(bool highlighted) { return highlighted ? Color.white : new Color(0.35f, 0.75f, 1f, 0.7f); }

    // Fully rounded (Lean GUI's Round50 sprite).
    static void Pill(Image img, float radiusPx)
    {
        UiTheme theme = UiTheme.Get();
        if (img == null || theme == null || theme.pill == null) return;
        img.sprite = theme.pill;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 52f / Mathf.Max(1f, radiusPx);
    }

    static Image NewImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = UiLayer;
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static TextMeshProUGUI NewText(Transform parent, string name, Vector2 pos, Vector2 size, float maxFont, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = UiLayer;
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.enableAutoSizing = true;
        t.fontSizeMin = 8f;
        t.fontSizeMax = maxFont;
        t.alignment = align;
        t.richText = true;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }
}
