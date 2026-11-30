using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

// =====================================================================================
//  PlatformLocomotion — walk around the intro-screen platform.
//
//  Headset:  left stick = walk (where you look),  right stick left/right = snap turn 45°.
//  Desktop:  WASD / arrow keys = walk,  hold right mouse + drag = look around.
//  Uses the XR Origin's CharacterController, so the platform's border walls stop you
//  and gravity keeps you on the floor. Put this on the XR Origin (the setup menu does).
//  In a headset the body follows your head, so walking or leaning into a wall in your real
//  room would put you inside it: the whole rig is pushed back out instead.
// =====================================================================================

public class PlatformLocomotion : MonoBehaviour
{
    public Camera viewCamera;
    public CharacterController body;
    public float walkSpeed = 1.6f;            // m/s
    public float snapTurnDegrees = 45f;
    public float mouseSensitivity = 0.15f;
    public float desktopEyeHeight = 1.6f;     // camera height when there is no headset

    InputAction move, turn, keys;
    bool turnArmed = true;
    float verticalSpeed;
    float pitch;

    // The guided tour's settings while the sticks and mouse drive the simulation on its screen:
    [HideInInspector] public bool lookOnly;          // no walking or snap turning, but you can still look around
    [HideInInspector] public bool mouseLook = true;  // desktop: right-drag turns your view (off when it flies the camera)
    [HideInInspector] public bool easeToFace;        // desktop, with mouseLook off: turn gently back to faceForward
    [HideInInspector] public Vector3 faceForward = Vector3.forward;

    void Awake()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (body == null) body = GetComponent<CharacterController>();

        move = new InputAction("Walk", InputActionType.Value, expectedControlType: "Vector2");
        move.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
        turn = new InputAction("Snap Turn", InputActionType.Value, expectedControlType: "Vector2");
        turn.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
        keys = new InputAction("Walk Keys", InputActionType.Value, expectedControlType: "Vector2");
        keys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        keys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
    }

    void OnEnable() { move.Enable(); turn.Enable(); keys.Enable(); }
    void OnDisable() { move.Disable(); turn.Disable(); keys.Disable(); }
    void OnDestroy() { move.Dispose(); turn.Dispose(); keys.Dispose(); }

    void Start()
    {
        // Without a headset the camera isn't tracked: put it at standing eye height.
        if (!XRSettings.isDeviceActive && viewCamera != null && viewCamera.transform.parent != null)
        {
            Transform offset = viewCamera.transform.parent;
            offset.localPosition = new Vector3(0f, desktopEyeHeight, 0f);
            viewCamera.transform.localPosition = Vector3.zero;
            viewCamera.transform.localRotation = Quaternion.identity;
            if (body != null)
            {
                body.height = desktopEyeHeight + 0.1f;
                body.center = new Vector3(0f, body.height * 0.5f + body.skinWidth, 0f);
            }
        }
    }

    // In the headset the body (CharacterController) follows the head: as tall as your eyes and
    // standing on the floor under them. Without this its capsule was centred on your feet, half of
    // it started inside the floor, and the physics pushed you out underneath the platform.
    void FitBodyToHead()
    {
        Vector3 head = transform.InverseTransformPoint(viewCamera.transform.position);
        float h = Mathf.Clamp(head.y, 1.0f, 2.3f);
        body.height = h;
        body.center = new Vector3(head.x, h * 0.5f + body.skinWidth, head.z);
        PushOutOfWalls();
    }

    // Moving the capsule's centre doesn't collide, so check for overlaps and slide the rig back out
    // (sideways only: the floor is gravity's job).
    readonly Collider[] overlaps = new Collider[16];

    void PushOutOfWalls()
    {
        float scale = transform.lossyScale.x;
        Vector3 c = transform.TransformPoint(body.center);
        float r = body.radius * scale;
        float half = Mathf.Max(0f, body.height * 0.5f * scale - r);
        Vector3 up = transform.up * half;
        int mask = 0;                                                  // the layers this body collides with
        for (int l = 0; l < 32; l++) if (!Physics.GetIgnoreLayerCollision(gameObject.layer, l)) mask |= 1 << l;
        int n = Physics.OverlapCapsuleNonAlloc(c + up, c - up, r, overlaps, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider other = overlaps[i];
            if (other == body || other.transform.IsChildOf(transform)) continue;
            Vector3 dir; float dist;
            if (!Physics.ComputePenetration(body, transform.position, transform.rotation,
                                            other, other.transform.position, other.transform.rotation, out dir, out dist))
                continue;
            if (Mathf.Abs(dir.y) > 0.7f) continue;            // floor / ceiling
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) continue;
            transform.position += dir.normalized * dist;
        }
    }

    void Update()
    {
        if (viewCamera == null) return;
        bool xr = XRSettings.isDeviceActive;
        float dt = Time.deltaTime;

        Vector2 stick = move.ReadValue<Vector2>();
        if (stick.magnitude < 0.15f) stick = Vector2.zero;
        Vector2 k = keys.ReadValue<Vector2>();
        Vector2 input = lookOnly ? Vector2.zero : Vector2.ClampMagnitude(stick + k, 1f);

        // walk relative to where the head is facing, flattened onto the floor
        Vector3 fwd = viewCamera.transform.forward; fwd.y = 0f;
        Vector3 right = viewCamera.transform.right; right.y = 0f;
        Vector3 dir = fwd.normalized * input.y + right.normalized * input.x;
        Vector3 motion = dir * walkSpeed * dt;

        if (body != null && body.enabled)
        {
            if (xr) FitBodyToHead();
            verticalSpeed = body.isGrounded ? -0.5f : verticalSpeed - 9.81f * dt;
            motion.y = verticalSpeed * dt;
            body.Move(motion);
        }
        else
        {
            transform.position += motion;
        }

        // snap turn (headset) around the head so you don't swing sideways
        Vector2 t = lookOnly ? Vector2.zero : turn.ReadValue<Vector2>();
        if (turnArmed && Mathf.Abs(t.x) > 0.7f)
        {
            turnArmed = false;
            transform.RotateAround(viewCamera.transform.position, Vector3.up, Mathf.Sign(t.x) * snapTurnDegrees);
        }
        else if (!turnArmed && Mathf.Abs(t.x) < 0.3f)
        {
            turnArmed = true;
        }

        // mouse look (desktop only; in a headset you turn your head)
        Mouse m = Mouse.current;
        if (!xr && !mouseLook && easeToFace)
        {
            // the right mouse button is flying the simulation's camera: bring the view back to the screen
            Vector3 f = faceForward; f.y = 0f;
            if (f.sqrMagnitude > 1e-4f)
            {
                float yaw = viewCamera.transform.eulerAngles.y;
                float want = Quaternion.LookRotation(f.normalized).eulerAngles.y;
                float step = Mathf.MoveTowardsAngle(yaw, want, 180f * dt) - yaw;
                if (Mathf.Abs(step) > 1e-3f) transform.RotateAround(viewCamera.transform.position, Vector3.up, step);
                pitch = Mathf.MoveTowards(pitch, 0f, 120f * dt);
                viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }
        if (!xr && mouseLook && m != null && m.rightButton.isPressed)
        {
            Vector2 d = m.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, d.x, 0f, Space.World);
            pitch = Mathf.Clamp(pitch - d.y, -80f, 80f);
            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }
}
