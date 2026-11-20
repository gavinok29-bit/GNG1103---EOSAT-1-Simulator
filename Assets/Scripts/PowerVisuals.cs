using System.Collections.Generic;
using LightMaster;
using UnityEngine;

// =====================================================================================
//  PowerVisuals — shows the power data on the satellite model (POWER DATA setting only):
//
//    * FLAP GLOW    a DEPLOYED solar flap glows warm only on its top (zenith) side, never underneath,
//                   and only when that side faces the Sun and only
//                   while sunlight reaches it: brightest with the Sun straight on, fading as the
//                   Sun gets more side-on, dark when it is behind the flap or in eclipse. Stowed or
//                   still-deploying flaps and the bus are never coloured.
//    * SUNLIT FACES (off by default: showFaces) a soft tint on each face of the bus that makes
//                   power from its own cells. Hidden in the onboard view (you are inside).
//    * FLAP LIGHTS  a flat, even wash of light on each flap's top side (a wide spot light set back
//                   from the flap and aimed straight at it, not a bulb), driven by Light Expert's
//                   LightController: it fades on when the deployed flap faces the Sun and is in
//                   sunlight, and fades off when it turns away, in eclipse or when stowed, so the light spills
//                   onto the flap and the bus. Kept off the mission control room's layer.
//
//  The glow is a thin see-through sheet laid on each side of each flap and on each bus face, so
//  it works whatever material the model uses. The flap sheets hang on the flaps' hinges, so they
//  swing with them. Added to the satellite automatically by PowerFeed.
// =====================================================================================

[DefaultExecutionOrder(120)]
public class PowerVisuals : MonoBehaviour
{
    public PowerFeed feed;

    [Header("Brightness")]
    [Tooltip("A flap side glows only when the Sun is at least this square-on to it (cos of the angle; 0.05 = within about 87°).")]
    [Range(0f, 1f)] public float minSunFacing = 0.05f;
    public float faceFullWatts = 15.5f;
    [Range(0f, 1f)] public float flapMaxAlpha = 0.65f;
    [Range(0f, 1f)] public float faceMaxAlpha = 0.45f;
    [Tooltip("Also tint the bus faces that make power (off: only the deployed flaps are coloured).")]
    public bool showFaces = false;

    [Header("Flap lights (Light Expert)")]
    public bool flapLights = true;
    [Tooltip("How bright the wash on the flap is (the same everywhere on it).")]
    public float lightBrightness = 2.5f;
    [Tooltip("How far above the flap the light sits, as a multiple of the flap's length. Further = flatter.")]
    public float lightDistanceScale = 1.0f;
    public float fadeOnSeconds = 1.5f;
    public float fadeOffSeconds = 1.0f;

    class FlapLight
    {
        public LightController ctrl;
        public bool on;
        public float lastSwitch = -99f;
        public Transform hinge;
        public Vector3 centre, normal;       // hinge-local: the flap's centre and its thickness axis
        public float offset;                 // how far off the face the light sits
    }

    FlapLight lightPY, lightMY;
    SatelliteModel model;
    Material mat;
    MaterialPropertyBlock block;
    bool built, failed;
    readonly List<Renderer> flapPY = new List<Renderer>();
    readonly List<Renderer> flapMY = new List<Renderer>();
    readonly Renderer[] faces = new Renderer[6];             // px, mx, py, my, pz, mz (body axes)

    void Start()
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) { failed = true; enabled = false; return; }
        mat = new Material(sh) { name = "Power Glow" };
        block = new MaterialPropertyBlock();
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }

    void LateUpdate()
    {
        if (failed) return;
        if (!built) { TryBuild(); if (!built) return; }

        PowerData p = feed != null && PowerFeed.Active ? feed.Latest : null;
        VRViewRig rig = VRViewRig.Instance;
        bool onboard = rig != null && rig.CurrentView == VRViewRig.View.Onboard;
        Color glow = Palette.Sun;

        // Only a flap that is out (deployed) glows, and only the side of it that faces the Sun, as
        // brightly as the Sun hits it straight on (cos of the angle), and not at all in eclipse.
        PowerWing wpy = p != null && p.wings != null ? p.wings.wing_py : null;
        PowerWing wmy = p != null && p.wings != null ? p.wings.wing_my : null;
        float light = SunLight();
        float py = FlapGlow(flapPY, wpy != null && wpy.deployed, light, glow);
        float my = FlapGlow(flapMY, wmy != null && wmy.deployed, light, glow);
        PlaceOnTop(lightPY);
        PlaceOnTop(lightMY);
        UpdateLight(lightPY, py > minSunFacing);
        UpdateLight(lightMY, my > minSunFacing);

        PowerFaces f = p != null ? p.body_faces : null;
        bool facesOn = f != null && showFaces && !onboard;
        PowerFace[] list = f != null ? new[] { f.px, f.mx, f.py, f.my, f.pz, f.mz } : null;
        for (int i = 0; i < 6; i++)
        {
            float w = facesOn && list[i] != null ? list[i].power_w : 0f;
            Set(faces[i], glow, Mathf.Clamp01(w / faceFullWatts) * faceMaxAlpha);
        }
    }

    // How much sunlight reaches the satellite: 0 in eclipse, the frame's sun_fraction otherwise
    // (below 1 only in the penumbra, with the real simulator).
    float SunLight()
    {
        VRLinkClient link = feed != null ? feed.Link : null;
        VRState f = link != null ? link.LatestFrame : null;
        if (f == null || f.sun == null || f.sun.in_eclipse) return 0f;
        return Mathf.Clamp01(f.sun.sun_fraction);
    }

    // Each sheet of a flap glows by how squarely its own side faces the Sun (the sheets sit on both
    // sides of the flap, facing outward). Returns how strongly the flap's sunny side is lit (0 to 1).
    float FlapGlow(List<Renderer> sheets, bool deployed, float light, Color glow)
    {
        VRLinkClient link = feed != null ? feed.Link : null;
        Transform sun = link != null ? link.sun : null;
        float best = 0f;
        Vector3 zenith = -transform.up;                      // satellite local +Y is nadir, so -Y is the top deck
        foreach (Renderer r in sheets)
        {
            float facing = 0f;
            bool topSide = Vector3.Dot(r.transform.forward, zenith) > 0f;   // never the underside of a flap
            if (deployed && topSide && light > 0f && sun != null)
            {
                Vector3 toSun = (sun.position - r.transform.position).normalized;
                facing = Mathf.Clamp01(Vector3.Dot(r.transform.forward, toSun)) * light;
            }
            best = Mathf.Max(best, facing);
            Set(r, glow, facing > minSunFacing ? facing * flapMaxAlpha : 0f);
        }
        return best;
    }

    // Keep a flap's light on the side of the flap that faces up (zenith), never underneath it.
    void PlaceOnTop(FlapLight fl)
    {
        if (fl == null || fl.ctrl == null || fl.hinge == null) return;
        float side = Vector3.Dot(fl.hinge.TransformDirection(fl.normal), -transform.up) >= 0f ? 1f : -1f;
        fl.ctrl.transform.localPosition = fl.centre + fl.normal * (side * fl.offset);
        fl.ctrl.transform.localRotation = Quaternion.LookRotation(-fl.normal * side, LongAxis(fl.normal));   // aimed straight down at the flap
    }

    static Vector3 LongAxis(Vector3 normal) { return Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up; }

    // Light Expert fades the light; a new fade only starts once the last one has finished, so an on
    // and an off never run at the same time (eclipse and deployment changes are minutes apart anyway).
    void UpdateLight(FlapLight fl, bool lit)
    {
        if (fl == null || fl.ctrl == null || lit == fl.on) return;
        float busy = fl.on ? fadeOnSeconds : fadeOffSeconds;
        if (Time.time - fl.lastSwitch < busy + 0.1f) return;
        fl.on = lit;
        fl.lastSwitch = Time.time;
        if (lit) fl.ctrl.TurnOnSmooth(); else fl.ctrl.TurnOffSmooth();
    }

    void Set(Renderer r, Color c, float alpha)
    {
        if (r == null) return;
        bool on = alpha > 0.01f;
        if (r.enabled != on) r.enabled = on;
        if (!on) return;
        c.a = alpha;
        r.GetPropertyBlock(block);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
    }

    // ---------------------------------------------------------------------------------
    //  Building the sheets once SatelliteModel has loaded the real model
    // ---------------------------------------------------------------------------------

    void TryBuild()
    {
        if (model == null) model = GetComponent<SatelliteModel>();
        if (model == null || model.Model == null) return;
        built = true;

        Transform py = Find(model.Model, model.swapPanels ? model.minusYPanel : model.plusYPanel);
        Transform my = Find(model.Model, model.swapPanels ? model.plusYPanel : model.minusYPanel);
        Transform ant = Find(model.Model, model.antennaPivot);

        if (py != null) lightPY = FlapSheets(py, flapPY, "+Y");
        if (my != null) lightMY = FlapSheets(my, flapMY, "-Y");

        // The bus: every renderer of the model except the flaps and the antenna, in the satellite's frame.
        var bus = new List<Renderer>();
        foreach (Renderer r in model.Model.GetComponentsInChildren<Renderer>(true))
            if (!Under(r.transform, py) && !Under(r.transform, my) && !Under(r.transform, ant)) bus.Add(r);
        Bounds b;
        if (!LocalBounds(transform, bus, out b)) return;
        // Satellite local axes: body +X = local +X, body +Y = local +Z, body +Z (nadir) = local +Y.
        faces[0] = Sheet(transform, b, 0, 1f, "Power Face +X");
        faces[1] = Sheet(transform, b, 0, -1f, "Power Face -X");
        faces[2] = Sheet(transform, b, 2, 1f, "Power Face +Y");
        faces[3] = Sheet(transform, b, 2, -1f, "Power Face -Y");
        faces[4] = Sheet(transform, b, 1, 1f, "Power Face +Z");
        faces[5] = Sheet(transform, b, 1, -1f, "Power Face -Z");
    }

    FlapLight FlapSheets(Transform hinge, List<Renderer> into, string name)
    {
        var rs = new List<Renderer>(hinge.GetComponentsInChildren<Renderer>(true));
        Bounds b;
        if (!LocalBounds(hinge, rs, out b)) return null;
        int thin = 0;                                        // the flap's thickness axis
        for (int i = 1; i < 3; i++) if (b.size[i] < b.size[thin]) thin = i;
        into.Add(Sheet(hinge, b, thin, 1f, "Power Glow " + name + " (front)"));
        into.Add(Sheet(hinge, b, thin, -1f, "Power Glow " + name + " (back)"));
        return flapLights ? MakeLight(hinge, b, thin, "Power Light " + name) : null;
    }

    // A point light just off the flap's face, faded on and off by Light Expert's LightController.
    FlapLight MakeLight(Transform hinge, Bounds b, int thin, string name)
    {
        var go = new GameObject(name);
        go.SetActive(false);                                 // LightController reads its settings in Awake
        go.layer = hinge.gameObject.layer;
        go.transform.SetParent(hinge, false);
        Vector3 n = Vector3.zero;
        n[thin] = 1f;
        // A flat wash instead of a bulb: a wide spot light set back from the flap and aimed straight at it,
        // so every part of the flap is about the same distance away and gets about the same light.
        // (URP has no real-time area lights.)
        float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        float offsetLocal = b.size[thin] * 0.5f + longest * lightDistanceScale;
        go.transform.localPosition = b.center + n * offsetLocal;
        go.transform.localRotation = Quaternion.LookRotation(-n, LongAxis(n));
        float distWorld = hinge.TransformVector(n * offsetLocal).magnitude;
        float diagWorld = hinge.TransformVector(b.size).magnitude;

        Light l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = Palette.Sun;
        l.intensity = 0f;
        l.spotAngle = Mathf.Clamp(2f * Mathf.Atan2(diagWorld * 0.5f, distWorld) * Mathf.Rad2Deg * 1.05f, 10f, 160f);
        l.innerSpotAngle = l.spotAngle * 0.9f;                // even all the way to the edge of the flap
        l.range = distWorld * 2f;
        l.shadows = LightShadows.None;
        l.cullingMask = ~((1 << MissionControl.Layer) | (1 << PlayerAvatar.AvatarLayer));   // space only, never the room

        LightController c = go.AddComponent<LightController>();
        c.LightType = LightControllTypes.Default;
        c.SmoothSwitching = true;
        c.smoothOnOffVariables = new SmoothTurnOnOff
        {
            goOnTimer = Mathf.Max(0.05f, fadeOnSeconds),
            goOffTimer = Mathf.Max(0.05f, fadeOffSeconds),
            minIntensity = 0f,
            maxIntensity = lightBrightness * distWorld * distWorld   // light falls off with distance squared
        };
        c.timerLightVariables = new TimerLightVariables();
        c.colorGradientVariables = new ColorGradientVariables();
        c.colorSwitchVariables = new ColorSwitchVariables();
        c.intensityVariables = new LightIntensity();
        c.events = new Events();
        go.SetActive(true);
        return new FlapLight
        {
            ctrl = c, hinge = hinge, centre = b.center, normal = n,
            offset = offsetLocal
        };
    }

    // A see-through sheet just outside one face of a box (given in parent-local coordinates).
    Renderer Sheet(Transform parent, Bounds box, int axis, float sign, string name)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Collider c = q.GetComponent<Collider>();
        if (c != null) Destroy(c);
        q.name = name;
        q.layer = parent.gameObject.layer;
        q.transform.SetParent(parent, false);

        Vector3 n = Vector3.zero;
        n[axis] = sign;
        Quaternion rot = Quaternion.LookRotation(n, axis == 1 ? Vector3.forward : Vector3.up);
        float gap = box.size.magnitude * 0.006f;             // just clear of the surface
        q.transform.localPosition = box.center + n * (box.size[axis] * 0.5f + gap);
        q.transform.localRotation = rot;
        Vector3 right = rot * Vector3.right, up = rot * Vector3.up;
        q.transform.localScale = new Vector3(Mathf.Abs(Vector3.Dot(right, box.size)), Mathf.Abs(Vector3.Dot(up, box.size)), 1f);

        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = false;
        return r;
    }

    static bool LocalBounds(Transform space, List<Renderer> renderers, out Bounds b)
    {
        b = new Bounds();
        bool any = false;
        foreach (Renderer r in renderers)
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = space.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return any;
    }

    static Transform Find(Transform root, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    static bool Under(Transform t, Transform parent)
    {
        if (parent == null) return false;
        for (Transform p = t; p != null; p = p.parent) if (p == parent) return true;
        return false;
    }
}
