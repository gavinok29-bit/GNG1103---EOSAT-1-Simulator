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
//    open the wheel   hold B (right controller)                hold E
//    choose           point the right controller's laser at    move the mouse toward one
//                     a slice of the wheel
//    switch           let go of B (or press A)                 let go of E
//  In the headset the wheel opens big, straight in front of you, and stays put while it is open.
//  Each camera owns a whole pie slice, all the way out past the edge of the wheel, so you only
//  need to point roughly toward it. On desktop the wheel opens in the bottom-right corner.
//  Letting go with nothing highlighted (pointing at the middle) keeps the camera you had.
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
    public float wheelSize = 0.45f;             // across (units), desktop
    public float headsetWheelSize = 0.75f;      // across (units), headset: big, easy to point at
    [Tooltip("Headset: how far below straight ahead the wheel's centre sits, in degrees.")]
    public float headsetDropDegrees = 8f;
    public float laserWidth = 0.006f;
    public Color laserColor = new Color(0.35f, 0.85f, 1f, 0.9f);
    public float mouseRadiusPixels = 120f;      // mouse movement that reaches the edge of the wheel
    [Range(0.1f, 0.9f)] public float deadZone = 0.25f;   // fraction of the wheel radius: the middle = no change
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

    /// <summary>True while the wheel is open (A then picks the camera instead of pausing).</summary>
    public static bool IsOpen { get; private set; }
    /// <summary>The trailer recorder drives the wheel (VideoOpen / VideoPoint / VideoClose).</summary>
    public static bool VideoDriven;
    public static CameraWheel Instance { get; private set; }

    public void VideoOpen()
    {
        if (wheel == null || open) return;
        open = IsOpen = true;
        pointer = Vector2.zero;
        highlighted = -1;
        rig.InputBlocked = true;
        RefreshWheel();
        Transform head = rig.viewCamera.transform;
        wheel.SetParent(head, false);
        Place(wheel, wheelDistance, -wheelDistance * Mathf.Tan(headsetDropDegrees * Mathf.Deg2Rad), 0f);
        SetWheelSize(headsetWheelSize * 0.8f);
        wheel.gameObject.SetActive(true);
    }

    /// <summary>Where the pointer is on the wheel (-1..1); returns the wheel's world centre.</summary>
    public Vector3 VideoPoint(Vector2 p)
    {
        if (!open || wheel == null) return Vector3.zero;
        pointer = Vector2.ClampMagnitude(p, 1f);
        int n = VRViewRig.AllViews.Length, pick = -1;
        if (pointer.magnitude >= deadZone)
            pick = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg, 360f) / (360f / n)) % n;
        if (pick != highlighted) { highlighted = pick; RefreshWheel(); }
        dot.anchoredPosition = pointer * CanvasPixels * 0.5f;
        return wheel.TransformPoint(new Vector3(pointer.x, pointer.y, 0f) * CanvasPixels * 0.5f);
    }

    public void VideoClose(bool choose) { Close(choose); }

    VRViewRig rig;
    InputAction openAction, acceptAction, aimPos, aimRot, handPos, handRot;
    bool open;
    Image[] wedges;
    LineRenderer laser;
    Material laserMat;
    Sprite ringSprite;
    Texture2D ringTexture;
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
        openAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");   // B
        acceptAction = new InputAction("Camera Wheel Accept", InputActionType.Button, "<XRController>{RightHand}/{PrimaryButton}");   // A
        // Right controller pose, to point at the wheel (aim pose if the controller has one, else grip).
        aimPos = new InputAction("Wheel Aim Position", InputActionType.Value, "<XRController>{RightHand}/pointerPosition", expectedControlType: "Vector3");
        aimRot = new InputAction("Wheel Aim Rotation", InputActionType.Value, "<XRController>{RightHand}/pointerRotation", expectedControlType: "Quaternion");
        handPos = new InputAction("Wheel Hand Position", InputActionType.Value, "<XRController>{RightHand}/devicePosition", expectedControlType: "Vector3");
        handRot = new InputAction("Wheel Hand Rotation", InputActionType.Value, "<XRController>{RightHand}/deviceRotation", expectedControlType: "Quaternion");
    }

    InputAction[] Actions { get { return new[] { openAction, acceptAction, aimPos, aimRot, handPos, handRot }; } }

    void OnEnable() { foreach (InputAction a in Actions) a.Enable(); }

    void OnDisable()
    {
        foreach (InputAction a in Actions) a.Disable();
        Close(false);
    }

    void OnDestroy()
    {
        foreach (InputAction a in Actions) a.Dispose();
        IsOpen = false;
        if (wheel != null) Destroy(wheel.gameObject);
        if (indicator != null) Destroy(indicator.gameObject);
        if (laser != null) Destroy(laser.gameObject);
        if (laserMat != null) Destroy(laserMat);
        if (ringSprite != null) Destroy(ringSprite);
        if (ringTexture != null) Destroy(ringTexture);
    }

    void Start()
    {
        Instance = this;
        if (rig == null || rig.viewCamera == null) { enabled = false; return; }
        BuildWheel();
        BuildIndicator();
        BuildLaser();
        wheel.gameObject.SetActive(false);
        shownView = rig.CurrentView;
        rig.ViewChanged += v => flashUntil = Time.unscaledTime + 1.5f;
    }

    void Update()
    {
        if (wheel == null) return;
        if (VideoDriven) { UpdateIndicator(); return; }
        bool paused = PauseMenu.Instance != null && PauseMenu.Instance.IsOpen;

        // the guided tour has its own buttons, so the wheel stays shut during it
        bool tour = TutorialController.Instance != null;
        if (!open && openAction.WasPressedThisFrame() && !paused && !tour) Open();
        if (open)
        {
            if (paused) Close(false);
            else
            {
                UpdatePointer();
                if (acceptAction.WasPressedThisFrame() || openAction.WasReleasedThisFrame() || !openAction.IsPressed())
                    Close(true);
            }
        }
        UpdateIndicator();
    }


    // ---- open / choose / close -------------------------------------------------------

    void Open()
    {
        open = IsOpen = true;
        pointer = Vector2.zero;
        highlighted = -1;
        rig.InputBlocked = true;
        RefreshWheel();
        Transform head = rig.viewCamera.transform;
        wheel.SetParent(head, false);
        if (XRSettings.isDeviceActive)
        {
            // Big and straight ahead, then left in place (in the rig's tracking space, like the
            // controllers) so turning your head or moving your hand doesn't drag it around.
            Place(wheel, wheelDistance, -wheelDistance * Mathf.Tan(headsetDropDegrees * Mathf.Deg2Rad), 0f);
            SetWheelSize(headsetWheelSize);
            Transform space = head.parent;
            if (space != null)
            {
                Vector3 toWheel = wheel.position - head.position;
                if (toWheel.sqrMagnitude > 1e-6f) wheel.rotation = Quaternion.LookRotation(toWheel, space.up);   // no head roll
                wheel.SetParent(space, true);
            }
        }
        else
        {
            SetWheelSize(wheelSize);
            Vector2 c = WheelCorner();
            Place(wheel, wheelDistance, c.y, c.x);
        }
        wheel.gameObject.SetActive(true);
    }

    void SetWheelSize(float size)
    {
        float s = wheel.parent != null ? wheel.parent.lossyScale.x : 1f;
        wheel.localScale = Vector3.one * (size / CanvasPixels) / (s > 1e-6f ? s : 1f);
    }

    void Close(bool choose)
    {
        if (!open) return;
        open = IsOpen = false;
        if (rig != null) rig.InputBlocked = false;
        if (laser != null) laser.enabled = false;
        if (wheel != null)
        {
            wheel.gameObject.SetActive(false);
            if (rig != null && rig.viewCamera != null) wheel.SetParent(rig.viewCamera.transform, false);
        }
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
        if (laser != null) laser.enabled = false;
        if (XRSettings.isDeviceActive)
        {
            pointer = Vector2.zero;
            Ray ray;
            if (RightHandRay(out ray))
            {
                // Where the laser crosses the wheel's plane, as a fraction of the wheel's radius.
                var plane = new Plane(-wheel.forward, wheel.position);
                float d;
                Vector3 end = ray.GetPoint(3f);
                if (plane.Raycast(ray, out d) && d < 20f)
                {
                    end = ray.GetPoint(d);
                    Vector3 local = wheel.InverseTransformPoint(end);
                    pointer = new Vector2(local.x, local.y) / (CanvasPixels * 0.5f);
                }
                if (laser != null)
                {
                    laser.enabled = true;
                    laser.widthMultiplier = laserWidth;
                    laser.SetPosition(0, ray.origin);
                    laser.SetPosition(1, end);
                }
            }
        }
        else if (Mouse.current != null)
        {
            pointer += Mouse.current.delta.ReadValue() / Mathf.Max(1f, mouseRadiusPixels);
            if (pointer.magnitude > 1f) pointer = pointer.normalized;
        }

        int n = VRViewRig.AllViews.Length;
        int pick = -1;
        // Outside the middle the whole slice counts, even well past the wheel's edge.
        if (pointer.magnitude >= deadZone)
        {
            // Item 0 at the top, then clockwise.
            float angle = Mathf.Atan2(pointer.x, pointer.y) * Mathf.Rad2Deg;   // 0 = up, 90 = right
            pick = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / (360f / n)) % n;
        }
        if (pick != highlighted) { highlighted = pick; RefreshWheel(); }

        dot.anchoredPosition = Vector2.ClampMagnitude(pointer, 1f) * CanvasPixels * 0.5f;
    }

    // The right controller's laser in world space. Controllers share the head camera's tracking
    // space (the camera's parent).
    bool RightHandRay(out Ray ray)
    {
        ray = default(Ray);
        Transform space = rig.viewCamera.transform.parent;
        if (space == null) return false;
        Vector3 p; Quaternion r;
        if (aimPos.activeControl != null && aimRot.activeControl != null)
        {
            p = aimPos.ReadValue<Vector3>(); r = aimRot.ReadValue<Quaternion>();
        }
        else if (handPos.activeControl != null && handRot.activeControl != null)
        {
            p = handPos.ReadValue<Vector3>(); r = handRot.ReadValue<Quaternion>();
        }
        else return false;
        ray = new Ray(space.TransformPoint(VRViewRig.HandPoint(p)), (space.rotation * r) * Vector3.forward);
        return true;
    }

    void RefreshWheel()
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            VRViewRig.View v = VRViewRig.AllViews[i];
            bool current = v == rig.CurrentView;
            bool hi = i == highlighted;
            if (wedges[i] != null) wedges[i].color = hi ? WedgeHighlight : WedgeColor;
            if (LeanSkin.PackButtons)
            {
                // GUI-BasicButtonPack: swap to the button colour nearest the highlight / normal colour
                Sprite s = LeanSkin.ButtonSprite(hi ? tileHighlight : tileColor);
                if (s != null) tiles[i].sprite = s;
                if (wheel.gameObject.activeInHierarchy) LeanSkin.Pop(tiles[i].transform, hi ? 1.08f : 1f, 0.15f);
                else tiles[i].transform.localScale = Vector3.one;
            }
            else if (wheel.gameObject.activeInHierarchy)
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
            return new Vector2(0f, -d * Mathf.Tan(headsetDropDegrees * Mathf.Deg2Rad));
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
        wedges = new Image[n];
        float step = 360f / n;

        // A pie slice behind each camera: the area you point at to choose it.
        ringSprite = BuildRingSprite(256, 0.24f);
        for (int i = 0; i < n; i++)
        {
            Image w = NewImage(wheel, "Slice " + i, Vector2.zero, new Vector2(CanvasPixels, CanvasPixels), WedgeColor);
            w.sprite = ringSprite;
            w.type = Image.Type.Filled;
            w.fillMethod = Image.FillMethod.Radial360;
            w.fillOrigin = (int)Image.Origin360.Top;
            w.fillClockwise = true;
            w.fillAmount = 1f / n - 0.006f;                                     // thin gap between slices
            // starts half a slice before the camera's direction (clockwise from the top)
            w.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -(i * step - step * 0.5f + 0.003f * 360f));
            wedges[i] = w;
        }

        float radius = CanvasPixels * 0.5f * 0.62f;
        Vector2 tileSize = new Vector2(210f, 92f);
        for (int i = 0; i < n; i++)
        {
            float a = i * step * Mathf.Deg2Rad;                                 // 0 = top, clockwise
            Vector2 pos = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius;
            tiles[i] = NewImage(wheel, "Tile " + i, pos, tileSize, tileColor);
            if (LeanSkin.PackButtons)
            {
                LeanSkin.MakeButton(tiles[i], tileColor, tileSize.y);     // GUI-BasicButtonPack button
                // stays sharp while tumbling; inset so it hides behind the button's rounded ends
                LeanSkin.Backing(tiles[i].rectTransform, tileColor, tileSize, tileSize.y * 0.3f);
            }
            else
            {
                LeanSkin.MakeRounded(tiles[i], 18f);                      // Lean GUI look
                tileOutlines[i] = LeanSkin.Decorate(tiles[i], OutlineColor(false), 18f);
                LeanSkin.Backing(tiles[i].rectTransform, tileColor, tileSize, 9f);   // stays sharp while tumbling
            }
            // well inside the rounded corners, so even long names (ONBOARD CAMERA) stay in the tile
            labels[i] = NewText(tiles[i].transform, "Label", Vector2.zero, tileSize - new Vector2(36f, 18f), 22f, TextAlignmentOptions.Center);
            labels[i].lineSpacing = -4f;
        }

        Image centre = NewImage(wheel, "Centre", Vector2.zero, new Vector2(150f, 150f), new Color(0.02f, 0.05f, 0.10f, 0.7f));
        Pill(centre, 75f);
        LeanSkin.Backing(centre.rectTransform, new Color(0.02f, 0.05f, 0.10f, 1f), new Vector2(150f, 150f), 22f);
        Image ring = LeanSkin.Decorate(centre, new Color(0.35f, 0.75f, 1f, 0.8f), 75f);
        if (ring != null && UiTheme.Get().pillOutline != null) { ring.sprite = UiTheme.Get().pillOutline; ring.pixelsPerUnitMultiplier = 52f / 75f; }
        wheelTitle = NewText(wheel, "Title", Vector2.zero, new Vector2(140f, 60f), 24f, TextAlignmentOptions.Center);
        wheelTitle.color = textColor;
        wheelTitle.fontStyle = FontStyles.Bold;
        wheelHint = NewText(wheel, "Hint", new Vector2(0f, -CanvasPixels * 0.5f - 22f), new Vector2(CanvasPixels, 40f), 20f,
                            TextAlignmentOptions.Center);
        wheelHint.color = new Color(0.6f, 0.75f, 0.9f);
        Image dotImage = NewImage(wheel, "Pointer", Vector2.zero, new Vector2(18f, 18f), currentColor);
        Pill(dotImage, 9f);
        dot = (RectTransform)dotImage.transform;
    }

    static readonly Color WedgeColor = new Color(0.10f, 0.22f, 0.38f, 0.45f);
    static readonly Color WedgeHighlight = new Color(0.20f, 0.55f, 0.95f, 0.75f);

    // A white ring (soft edges) to fill the pie slices from; `inner` is the hole, as a fraction of the radius.
    Sprite BuildRingSprite(int px, float inner)
    {
        ringTexture = new Texture2D(px, px, TextureFormat.RGBA32, false);
        ringTexture.wrapMode = TextureWrapMode.Clamp;
        float c = (px - 1) * 0.5f, edge = 1.5f / c;
        var cols = new Color32[px * px];
        for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01((1f - r) / edge) * Mathf.Clamp01((r - inner) / edge);
                cols[y * px + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        ringTexture.SetPixels32(cols);
        ringTexture.Apply();
        return Sprite.Create(ringTexture, new Rect(0, 0, px, px), new Vector2(0.5f, 0.5f), 100f);
    }

    void BuildLaser()
    {
        laserMat = new Material(Shader.Find("Sprites/Default"));
        var go = new GameObject("Camera Wheel Laser");
        go.transform.SetParent(transform, false);
        laser = go.AddComponent<LineRenderer>();
        laser.sharedMaterial = laserMat;
        laser.positionCount = 2;
        laser.useWorldSpace = true;
        laser.widthMultiplier = laserWidth;
        laser.numCapVertices = 2;
        laser.startColor = laserColor;
        laser.endColor = laserColor;
        laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        laser.receiveShadows = false;
        laser.enabled = false;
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
