using UnityEngine;

// =====================================================================================
//  MicIndicator — a microphone badge in the top right of your view while voice control is
//  listening for a command.
//
//    "Computer"           the badge appears (cyan) and pulses for as long as it waits for a command
//    a command is heard   it flashes green, then fades out
//    nothing said         it fades out when the listening time runs out
//
//  It follows the head (fixed in the corner of your view). The icon is drawn in code, so it
//  needs no image files. VoiceControl calls Listening() and Heard(); nothing needs setting up.
// =====================================================================================

public class MicIndicator : MonoBehaviour
{
    // Where it sits in front of the eye (metres): right, up, forward. About 15 degrees right and up.
    static readonly Vector3 Offset = new Vector3(0.17f, 0.13f, 0.65f);
    const float Size = 0.055f;

    static readonly Color ListenColor = new Color(0.35f, 0.85f, 1f, 1f);
    static readonly Color HeardColor = new Color(0.35f, 1f, 0.45f, 1f);
    static readonly Color BackColor = new Color(0.02f, 0.05f, 0.10f, 0.85f);

    static MicIndicator instance;
    static Texture2D discTex, ringTex, micTex;

    Camera cam;
    Material back, ring, mic;
    float showUntil, heardUntil;

    /// <summary>The wake word was heard: show the badge for this long (or until a command).</summary>
    public static void Listening(float seconds)
    {
        MicIndicator m = Get();
        if (m == null) return;
        m.showUntil = Time.unscaledTime + seconds;
        m.heardUntil = -1f;
    }

    /// <summary>A command was recognised: flash green, then fade out.</summary>
    public static void Heard()
    {
        MicIndicator m = Get();
        if (m == null) return;
        m.heardUntil = Time.unscaledTime + 0.8f;
        m.showUntil = m.heardUntil;
    }

    static MicIndicator Get()
    {
        Camera c = Camera.main;
        if (c == null) return null;
        if (instance != null && instance.cam != c) { Destroy(instance.gameObject); instance = null; }
        if (instance == null)
        {
            var go = new GameObject("Mic Indicator");
            instance = go.AddComponent<MicIndicator>();
            instance.Build(c);
        }
        return instance;
    }

    void Build(Camera c)
    {
        cam = c;
        transform.SetParent(c.transform, false);
        transform.localPosition = Offset;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one * Size;
        gameObject.layer = VisibleLayer(c);

        if (discTex == null)
        {
            discTex = Draw(Disc);
            ringTex = Draw(Ring);
            micTex = Draw(Microphone);
        }
        back = Quad("Back", discTex, 0f, 0);
        ring = Quad("Ring", ringTex, -0.01f, 1);
        mic = Quad("Mic", micTex, -0.02f, 2);
        SetAlpha(0f);
    }

    // A layer the camera draws (mission control's camera only draws its room's layer).
    static int VisibleLayer(Camera c)
    {
        if ((c.cullingMask & (1 << c.gameObject.layer)) != 0) return c.gameObject.layer;
        for (int l = 0; l < 32; l++) if ((c.cullingMask & (1 << l)) != 0) return l;
        return 0;
    }

    Material Quad(string name, Texture2D tex, float z, int order)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.layer = gameObject.layer;
        q.transform.SetParent(transform, false);
        q.transform.localPosition = new Vector3(0f, 0f, z);
        var r = q.GetComponent<MeshRenderer>();
        var m = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
        m.renderQueue = 4000 + order;        // drawn over the scene
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return m;
    }

    void OnDestroy()
    {
        foreach (Material m in new[] { back, ring, mic }) if (m != null) Destroy(m);
        if (instance == this) instance = null;
    }

    void LateUpdate()
    {
        float now = Time.unscaledTime;
        float left = showUntil - now;
        float a = left <= 0f ? 0f : Mathf.Clamp01(left / 0.3f);    // fades out over the last 0.3 s
        bool heard = now < heardUntil;

        Color c = heard ? HeardColor : ListenColor;
        float pulse = heard ? 1f : 0.75f + 0.25f * Mathf.Sin(now * 6f);
        transform.localScale = Vector3.one * Size * (heard ? 1.1f : 1f + 0.06f * Mathf.Sin(now * 6f));
        back.color = new Color(BackColor.r, BackColor.g, BackColor.b, BackColor.a * a);
        ring.color = new Color(c.r, c.g, c.b, a * pulse);
        mic.color = new Color(c.r, c.g, c.b, a);
        foreach (Transform t in transform) t.gameObject.SetActive(a > 0f);
    }

    void SetAlpha(float a)
    {
        back.color = new Color(0f, 0f, 0f, a); ring.color = new Color(1f, 1f, 1f, a); mic.color = new Color(1f, 1f, 1f, a);
    }

    // ---- the icon, drawn as white shapes on a clear 128 x 128 texture ----------------------

    const int N = 128;
    delegate float Shape(float x, float y);   // signed distance in pixels (negative = inside)

    static Texture2D Draw(Shape shape)
    {
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float d = shape(x + 0.5f, y + 0.5f);
                byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);   // 1 px anti-aliased edge
                px[y * N + x] = new Color32(255, 255, 255, a);
            }
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }

    static float Circle(float x, float y, float cx, float cy, float r) { return Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r; }

    static float Box(float x, float y, float x0, float y0, float x1, float y1)
    {
        float dx = Mathf.Max(x0 - x, x - x1), dy = Mathf.Max(y0 - y, y - y1);
        return Mathf.Max(dx, dy);
    }

    static float Capsule(float x, float y, float cx, float y0, float y1, float r)
    {
        float cy = Mathf.Clamp(y, y0, y1);
        return Circle(x, y, cx, cy, r);
    }

    static float Disc(float x, float y) { return Circle(x, y, 64f, 64f, 60f); }
    static float Ring(float x, float y) { return Mathf.Abs(Circle(x, y, 64f, 64f, 57f)) - 3f; }

    static float Microphone(float x, float y)
    {
        float head = Capsule(x, y, 64f, 68f, 88f, 14f);                         // the rounded mic head
        float arc = Mathf.Abs(Circle(x, y, 64f, 70f, 25f)) - 3.5f;              // the U-shaped holder...
        arc = Mathf.Max(arc, y - 72f);                                          // ...lower half only
        float stem = Box(x, y, 60.5f, 32f, 67.5f, 46f);
        float foot = Box(x, y, 48f, 28f, 80f, 34f);
        return Mathf.Min(Mathf.Min(head, arc), Mathf.Min(stem, foot));
    }
}
