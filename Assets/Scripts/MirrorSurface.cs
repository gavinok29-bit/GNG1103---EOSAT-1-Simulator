using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// =====================================================================================
//  MirrorSurface — a real mirror, no extra assets.
//
//  A second camera sits at your eye's reflection behind the mirror and looks out through the
//  mirror's rectangle (an off-axis "window" projection that matches the mirror's corners exactly),
//  rendering into a texture shown on the mirror. Its near plane is the mirror itself, so the wall
//  behind the mirror never gets in the way. The picture is flipped left-right like a mirror.
//  It follows the head camera every frame (in the headset: the point between your eyes).
//
//  MissionControl puts one on the room's left wall, and PlayerAvatar gives you a body to see in it.
// =====================================================================================

public class MirrorSurface : MonoBehaviour
{
    public Camera viewer;                    // the player's head camera
    public Vector2 size = new Vector2(1.2f, 2.0f);
    public int resolution = 1024;            // texture height in pixels
    public int cullingMask = ~0;
    public float farClip = 60f;

    Camera mirrorCam;
    RenderTexture rt;
    Material mat;
    Transform glass;

    /// <summary>A mirror of `size` metres centred on `pos`, its reflective side facing `facing`.</summary>
    public static MirrorSurface Create(Transform parent, Vector3 pos, Vector3 facing, Vector2 size, Camera viewer, int cullingMask, int layer)
    {
        var go = new GameObject("Mirror");
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        // Unity's quad shows its front to a camera looking along its +Z, so +Z points away from the viewer
        go.transform.rotation = Quaternion.LookRotation(-facing.normalized, Vector3.up);
        var m = go.AddComponent<MirrorSurface>();
        m.viewer = viewer;
        m.size = size;
        m.cullingMask = cullingMask;
        m.Build(layer);
        return m;
    }

    void Build(int layer)
    {
        int h = Mathf.Max(64, resolution), w = Mathf.Max(64, Mathf.RoundToInt(h * size.x / size.y));
        rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Mirror", antiAliasing = 2 };

        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Glass";
        Destroy(q.GetComponent<Collider>());
        q.layer = layer;
        glass = q.transform;
        glass.SetParent(transform, false);
        glass.localScale = new Vector3(size.x, size.y, 1f);
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        mat = new Material(sh);
        mat.SetTexture("_BaseMap", rt);
        mat.SetTexture("_MainTex", rt);
        mat.SetColor("_BaseColor", new Color(0.92f, 0.95f, 1f));   // a faint cool tint, like glass
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        var camGo = new GameObject("Mirror Camera");
        camGo.transform.SetParent(transform, false);
        mirrorCam = camGo.AddComponent<Camera>();
        mirrorCam.targetTexture = rt;
        mirrorCam.cullingMask = cullingMask;
        mirrorCam.stereoTargetEye = StereoTargetEyeMask.None;
        mirrorCam.clearFlags = CameraClearFlags.SolidColor;
        mirrorCam.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
        mirrorCam.depth = -20;                                    // before the player's camera
        mirrorCam.allowMSAA = true;
        var data = mirrorCam.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderPostProcessing = false; data.renderShadows = false; }
    }

    void OnDestroy()
    {
        if (mirrorCam != null) mirrorCam.targetTexture = null;
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (mat != null) Destroy(mat);
    }

    void LateUpdate() { Place(); }
    void OnEnable() { Application.onBeforeRender += Place; }
    void OnDisable() { Application.onBeforeRender -= Place; }

    void Place()
    {
        if (mirrorCam == null || viewer == null) return;
        Vector3 c = glass.position;
        Vector3 n = -transform.forward;                           // the reflective side
        Vector3 eye = viewer.transform.position;
        float side = Vector3.Dot(eye - c, n);
        mirrorCam.enabled = side > 0.01f;                         // behind the mirror: nothing to show
        if (!mirrorCam.enabled) return;
        Vector3 eyeR = eye - 2f * side * n;                       // the eye's reflection, behind the glass

        float hw = size.x * 0.5f * transform.lossyScale.x, hh = size.y * 0.5f * transform.lossyScale.y;
        Vector3 vu = transform.up;
        Vector3 vr = transform.right;
        // screen axes as seen from behind the glass: forward (vr x vu) must point from eyeR to the glass
        bool flipped = Vector3.Dot(Vector3.Cross(vr, vu), c - eyeR) < 0f;
        if (flipped) vr = -vr;
        Vector3 f = Vector3.Cross(vr, vu).normalized;

        Vector3 pa = c - vr * hw - vu * hh;                       // lower-left, from behind
        float d = Vector3.Dot(pa - eyeR, f);                      // eye to glass plane
        float near = d + 0.002f;                                  // the near plane is the glass itself
        float k = near / d;
        float l = Vector3.Dot(vr, pa - eyeR) * k;
        float r = l + 2f * hw * k;
        float b = Vector3.Dot(vu, pa - eyeR) * k;
        float t = b + 2f * hh * k;

        mirrorCam.transform.SetPositionAndRotation(eyeR, Quaternion.LookRotation(f, vu));
        mirrorCam.nearClipPlane = near;
        mirrorCam.farClipPlane = farClip;
        mirrorCam.projectionMatrix = Matrix4x4.Frustum(l, r, b, t, near, farClip);

        // the texture's left edge is the glass's -vr side; show it the right way round on the quad
        Vector2 scale = flipped ? new Vector2(-1f, 1f) : Vector2.one;
        Vector2 offset = flipped ? new Vector2(1f, 0f) : Vector2.zero;
        mat.SetTextureScale("_BaseMap", scale); mat.SetTextureOffset("_BaseMap", offset);
    }
}
