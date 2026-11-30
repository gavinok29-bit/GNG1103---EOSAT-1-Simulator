using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// =====================================================================================
//  ColourBlindFilter — recolours the whole view for the chosen colour-blind mode
//  (ColourSettings: Deuteranope, Protanope or Tritanope), like Fortnite's colour-blind modes.
//
//  How: daltonization. For each type, Machado et al. (2009) gives how a colour looks to that eye;
//  the difference from the real colour (what that eye loses) is moved into channels it still sees:
//    deuteranope / protanope (red-green): the lost red-green difference goes into green and blue,
//                so reds and greens split apart (reds lean pink/blue, greens stay green)
//    tritanope (blue-yellow): the lost blue difference goes into red and green, so blues and
//                yellows split apart (blues lean purple/pink)
//  That correction is one 3x3 colour matrix, applied through URP's Channel Mixer on a global
//  Volume, so it costs nothing extra (it's baked into the colour grading lookup table) and
//  covers everything the headset / screen camera shows: the world, the menus and the panels.
//
//  Only the cameras that draw to the screen or the headset get it; cameras that draw into a
//  monitor texture (mission control) don't, so the monitors aren't corrected twice.
//  Nothing needs setting up: it creates itself at start-up and survives scene loads.
// =====================================================================================

public class ColourBlindFilter : MonoBehaviour
{
    /// <summary>How strong the correction is (0 = none, 1 = full).</summary>
    public static float Strength = 1f;
    /// <summary>The trailer recorder's camera: it draws into a texture but is really the screen view.</summary>
    public static Camera VideoCamera;

    const int VolumeLayer = 31;               // a layer nothing else uses: only cameras we pick see the volume

    static ColourBlindFilter instance;
    Volume volume;
    VolumeProfile profile;
    ChannelMixer mixer;
    readonly HashSet<Camera> marked = new HashSet<Camera>();
    float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("Colour Blind Filter");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ColourBlindFilter>();
    }

    void Awake()
    {
        gameObject.layer = VolumeLayer;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Colour Blind Filter";
        mixer = profile.Add<ChannelMixer>(true);
        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1000f;              // over every scene's own volumes
        volume.sharedProfile = profile;
    }

    void OnEnable()
    {
        ColourSettings.Changed += Apply;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Apply();
    }

    void OnDisable()
    {
        ColourSettings.Changed -= Apply;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (profile != null) Destroy(profile);
        if (instance == this) instance = null;
    }

    void OnSceneLoaded(Scene s, LoadSceneMode m) { marked.Clear(); ScanCameras(); }

    void Update()
    {
        // cameras come and go (the mission control room makes its own): check now and then
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 1f;
        ScanCameras();
    }

    void Apply()
    {
        Matrix4x4 m = Correction(ColourSettings.Current, Strength);
        mixer.redOutRedIn.Override(Pct(m.m00)); mixer.redOutGreenIn.Override(Pct(m.m01)); mixer.redOutBlueIn.Override(Pct(m.m02));
        mixer.greenOutRedIn.Override(Pct(m.m10)); mixer.greenOutGreenIn.Override(Pct(m.m11)); mixer.greenOutBlueIn.Override(Pct(m.m12));
        mixer.blueOutRedIn.Override(Pct(m.m20)); mixer.blueOutGreenIn.Override(Pct(m.m21)); mixer.blueOutBlueIn.Override(Pct(m.m22));
        mixer.active = ColourSettings.Current != ColourSettings.Mode.Standard;
        volume.enabled = mixer.active;
        ScanCameras();
    }

    static float Pct(float v) { return Mathf.Clamp(v * 100f, -200f, 200f); }

    // Screen / headset cameras see the volume and run post-processing while a mode is on; when it's
    // off, the cameras we changed go back to how they were.
    void ScanCameras()
    {
        bool on = ColourSettings.Current != ColourSettings.Mode.Standard;
        foreach (Camera cam in Camera.allCameras)
        {
            if (cam == null || cam.cameraType != CameraType.Game) continue;
            if (PassthroughView.IsPassthroughCamera(cam)) continue;   // post-processing would make its see-through background opaque
            var data = cam.GetUniversalAdditionalCameraData();
            if (cam.targetTexture != null && cam != VideoCamera)
            {
                // a monitor's camera: never corrected (the headset camera corrects what it shows)
                if (data != null) data.volumeLayerMask &= ~(1 << VolumeLayer);
                continue;
            }
            if (data == null || data.renderType == CameraRenderType.Overlay) continue;
            if (on && !marked.Contains(cam))
            {
                marked.Add(cam);
                data.volumeLayerMask |= 1 << VolumeLayer;
                if (!data.renderPostProcessing) { data.renderPostProcessing = true; addedPost.Add(cam); }
            }
        }
        if (!on)
        {
            foreach (Camera cam in marked)
            {
                if (cam == null) continue;
                var data = cam.GetUniversalAdditionalCameraData();
                data.volumeLayerMask &= ~(1 << VolumeLayer);
                if (addedPost.Contains(cam)) data.renderPostProcessing = false;
            }
            marked.Clear();
            addedPost.Clear();
        }
    }

    readonly HashSet<Camera> addedPost = new HashSet<Camera>();

    // ---------------------------------------------------------------------------------
    //  The colour matrix:  out = c + E (c - Sim c),  Sim = how that eye sees c (linear RGB)
    // ---------------------------------------------------------------------------------

    // Machado, Oliveira & Fernandes (2009), severity 1.0, linear RGB
    static readonly float[] SimProtan = { 0.152286f, 1.052583f, -0.204868f, 0.114503f, 0.786281f, 0.099216f, -0.003882f, -0.048116f, 1.051998f };
    static readonly float[] SimDeutan = { 0.367322f, 0.860646f, -0.227968f, 0.280085f, 0.672501f, 0.047413f, -0.011820f, 0.042940f, 0.968881f };
    static readonly float[] SimTritan = { 1.255528f, -0.076749f, -0.178779f, -0.078411f, 0.930809f, 0.147602f, 0.004733f, 0.691367f, 0.303900f };

    // where the lost difference goes
    static readonly float[] ShiftRedGreen = { 0f, 0f, 0f, 0.7f, 1f, 0f, 0.7f, 0f, 1f };   // into green and blue
    static readonly float[] ShiftBlue = { 0f, 0f, 0.7f, 0f, 0f, 0.7f, 0f, 0f, 0f };       // blue's into red and green

    public static Matrix4x4 Correction(ColourSettings.Mode mode, float strength)
    {
        float[] sim, shift;
        switch (mode)
        {
            case ColourSettings.Mode.Deuteranope: sim = SimDeutan; shift = ShiftRedGreen; break;
            case ColourSettings.Mode.Protanope: sim = SimProtan; shift = ShiftRedGreen; break;
            case ColourSettings.Mode.Tritanope: sim = SimTritan; shift = ShiftBlue; break;
            default: return Matrix4x4.identity;
        }
        Matrix4x4 lost = Sub(Matrix4x4.identity, M(sim));              // c - Sim c
        Matrix4x4 add = M(shift) * lost;
        Matrix4x4 r = Matrix4x4.identity;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                r[i, j] += strength * add[i, j];
        return r;
    }

    static Matrix4x4 M(float[] a)
    {
        Matrix4x4 m = Matrix4x4.identity;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                m[i, j] = a[i * 3 + j];
        return m;
    }

    static Matrix4x4 Sub(Matrix4x4 a, Matrix4x4 b)
    {
        Matrix4x4 m = Matrix4x4.identity;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                m[i, j] = a[i, j] - b[i, j];
        return m;
    }
}
