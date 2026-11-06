using UnityEngine;
using UnityEngine.InputSystem;

// Desktop test camera: hold the right mouse button and drag to orbit, scroll to zoom, C to reset.
// Put this on your Main Camera. The camera must NOT be a child of the satellite or the target.
public class OrbitCamera : MonoBehaviour
{
    [Header("Target")]
    public Transform target;                 // the object to circle (your satellite or its parent)
    public Vector3 targetOffset = Vector3.zero;

    [Header("Mouse")]
    public float rotateSpeed = 0.2f;         // degrees per pixel of mouse movement
    public float zoomStep = 0.1f;            // fraction of the distance per scroll notch
    public bool invertY = false;

    [Header("Limits")]
    public float minDistance = 0.5f;
    public float maxDistance = 1500f;        // far enough to see the whole Earth
    public float minPitch = -89f;
    public float maxPitch = 89f;

    [Header("Feel")]
    public float smoothing = 12f;            // higher is snappier, 0 turns smoothing off

    float yaw, pitch, distance;
    float smoothYaw, smoothPitch, smoothDistance;
    float startYaw, startPitch, startDistance;

    void Start()
    {
        if (target == null)
        {
            Debug.LogError("OrbitCamera: assign a target in the Inspector.");
            enabled = false;
            return;
        }

        // Start from wherever you placed the camera in the scene.
        Vector3 offset = transform.position - (target.position + targetOffset);
        if (offset.sqrMagnitude < 0.0001f) offset = new Vector3(0f, 2f, -8f);

        distance = Mathf.Clamp(offset.magnitude, minDistance, maxDistance);

        Vector3 e = Quaternion.LookRotation(-offset).eulerAngles;
        yaw = e.y;
        pitch = Mathf.Clamp(e.x > 180f ? e.x - 360f : e.x, minPitch, maxPitch);

        startYaw = yaw;
        startPitch = pitch;
        startDistance = distance;

        smoothYaw = yaw;
        smoothPitch = pitch;
        smoothDistance = distance;
    }

    void LateUpdate()
    {
        ReadInput();

        // Frame-rate independent smoothing; unscaled time so it still works if you pause the game.
        float k = smoothing > 0f ? 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime) : 1f;
        smoothYaw = Mathf.LerpAngle(smoothYaw, yaw, k);
        smoothPitch = Mathf.Lerp(smoothPitch, pitch, k);
        smoothDistance = Mathf.Lerp(smoothDistance, distance, k);

        Quaternion rot = Quaternion.Euler(smoothPitch, smoothYaw, 0f);
        Vector3 focus = target.position + targetOffset;

        transform.position = focus + rot * new Vector3(0f, 0f, -smoothDistance);
        transform.rotation = rot;
    }

    void ReadInput()
    {
        Mouse m = Mouse.current;
        if (m != null)
        {
            if (m.rightButton.isPressed)
            {
                Vector2 d = m.delta.ReadValue();
                yaw += d.x * rotateSpeed;
                pitch += (invertY ? d.y : -d.y) * rotateSpeed;
                pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            }

            // Scroll values differ between platforms, so only the direction is used.
            float scroll = m.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance *= 1f - Mathf.Sign(scroll) * zoomStep;
                distance = Mathf.Clamp(distance, minDistance, maxDistance);
            }
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.cKey.wasPressedThisFrame)
        {
            yaw = startYaw;
            pitch = startPitch;
            distance = startDistance;
        }
    }
}
