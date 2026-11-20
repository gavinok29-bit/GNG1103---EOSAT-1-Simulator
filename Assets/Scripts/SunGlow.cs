using UnityEngine;
using UnityEngine.Rendering;

// =====================================================================================
//  SunGlow — one Sun, with its glow exactly around it.
//
//  The planet pack's StarCorona draws the Sun's glow as a full-screen effect that works out
//  where the Sun is from the camera. In the headset (and with the extra cameras: mission control
//  monitors, the tour's screen) that didn't line up with the Sun itself, so a second, offset
//  "sun" showed. This turns StarCorona off and puts a soft glow on the Sun instead: a disc that
//  is a child of the Sun and turns to face each camera as it draws, so it is always centred on
//  the Sun, in both eyes and every camera.
//
//  VRLinkClient adds this to the Sun when the simulator starts; nothing needs setting up.
// =====================================================================================

[DisallowMultipleComponent]
public class SunGlow : MonoBehaviour
{
    [Tooltip("Glow size, as a multiple of the Sun's diameter.")]
    public float size = 2.6f;
    public Color color = new Color(1f, 0.62f, 0.12f, 0.85f);
    [Tooltip("Turn off the planet pack's full-screen corona (the offset second sun).")]
    public bool disableStarCorona = true;

    Transform glow;
    Material mat;
    Texture2D tex;

    public static SunGlow Attach(Transform sun)
    {
        if (sun == null) return null;
        SunGlow g = sun.GetComponent<SunGlow>();
        return g != null ? g : sun.gameObject.AddComponent<SunGlow>();
    }

    void Start()
    {
        if (disableStarCorona)
            foreach (var c in GetComponents<ParallelCascades.ProceduralPlanetGenerationCommon.Runtime.StarCorona>())
                c.enabled = false;

        tex = RadialTexture(128);
        mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex, color = color };
        mat.renderQueue = 3000;

        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Sun Glow";
        Destroy(q.GetComponent<Collider>());
        glow = q.transform;
        glow.SetParent(transform, false);
        glow.localPosition = Vector3.zero;
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        q.layer = gameObject.layer;

        RenderPipelineManager.beginCameraRendering += FaceCamera;
    }

    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= FaceCamera;
        if (mat != null) Destroy(mat);
        if (tex != null) Destroy(tex);
    }

    // Every camera sees the disc face-on, centred on the Sun.
    void FaceCamera(ScriptableRenderContext ctx, Camera cam)
    {
        if (glow == null || cam == null) return;
        Vector3 toCam = cam.transform.position - transform.position;
        if (toCam.sqrMagnitude < 1e-6f) return;
        glow.rotation = Quaternion.LookRotation(-toCam.normalized, cam.transform.up);
        // world size from the Sun's own size (the mesh is a 1-unit sphere), whatever its parent's scale
        float diameter = transform.lossyScale.x;
        Vector3 s = transform.lossyScale;
        glow.localScale = new Vector3(diameter * size / Mathf.Max(1e-6f, s.x), diameter * size / Mathf.Max(1e-6f, s.y), 1f);
        if (mat != null) mat.color = color;
    }

    // White in the middle fading smoothly to nothing at the edge.
    static Texture2D RadialTexture(int px)
    {
        var t = new Texture2D(px, px, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (px - 1) * 0.5f;
        var cols = new Color32[px * px];
        for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);           // smooth
                a *= a;                              // soft outer falloff
                cols[y * px + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        t.SetPixels32(cols);
        t.Apply();
        return t;
    }
}
