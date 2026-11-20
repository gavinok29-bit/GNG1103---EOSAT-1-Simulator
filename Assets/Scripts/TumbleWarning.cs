using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// =====================================================================================
//  TumbleWarning — motion-sickness protection while the satellite tumbles.
//
//  When VRLinkClient says the satellite is tumbling (body rate above ~1 deg/s):
//    * the background is blurred: URP Depth of Field (Gaussian far blur) plus a much stronger
//      disc blur of the world (TumbleBlurFeature, a renderer feature on PC/Mobile_Renderer)
//    * a red vignette pulses gently around the edge of the view
//    * a warning card with a big "!" floats in front of you and slowly pulses red
//    * file playback speeds through it (x10 by default, set on VRLinkClient)
//  Everything fades out when the tumble ends. Text follows the English/French setting.
//
//  ANTENNA JAMMED: when playback (or live data) reaches the antenna jamming, the same card and
//  red vignette come up as ONE flash (fade in, fade out, ~3 s) saying ANTENNA JAMMED. No blur
//  or fast-forward (that's only for tumbling). If the satellite is tumbling too, the tumble
//  warning wins.
//
//  How the card stays sharp while the rest is blurred: the card is an opaque quad 1.2 m
//  in front of your eyes, and the blur only starts at 2.5 m, so only things behind it blur.
//  Needs post-processing on the camera (this script turns it on for the camera it uses).
//  While the pause menu is open the card slides back behind it (2.2 m, still inside the sharp
//  zone), so the menu is drawn on top.
// =====================================================================================

[DefaultExecutionOrder(120)]
public class TumbleWarning : MonoBehaviour
{
    [Header("References")]
    public VRLinkClient link;
    public VRViewRig rig;                   // optional; otherwise Camera.main
    public Material cardMaterial;           // URP Unlit (opaque) — the setup menu makes one

    [Header("Behaviour")]
    public bool comfortMode = true;         // master switch
    public bool blurBackground = true;
    public bool redVignette = true;
    public float fadeSeconds = 0.35f;

    [Header("Blur")]
    public float blurStart = 2.5f;          // metres: closer than this stays sharp (the card)
    public float blurEnd = 8f;              // metres: fully blurred from here on
    [Range(0.5f, 1.5f)] public float blurRadius = 1.5f;     // URP's depth of field (its maximum is 1.5)
    [Tooltip("The much stronger blur on top (TumbleBlurFeature): 0 = off, 1 = full.")]
    [Range(0f, 1f)] public float strongBlur = 1f;

    [Header("Flashing")]
    public Color flashColor = new Color(0.95f, 0.08f, 0.05f, 1f);
    public Color cardColor = new Color(0.10f, 0.01f, 0.01f, 1f);
    // Gentle pulse rather than a hard flash (new field names so the softer defaults apply
    // to the existing scene instead of the old 2 Hz values saved in it).
    public float pulseHz = 0.6f;
    [Range(0f, 1f)] public float flashAmount = 0.4f;   // 0 = steady, 1 = full on/off
    [Range(0f, 1f)] public float vignetteLow = 0.32f, vignetteHigh = 0.42f;

    [Header("Card")]
    public float cardDistance = 1.2f;       // metres in front of the eyes
    public Vector2 cardSize = new Vector2(0.90f, 0.42f);
    public float behindMenuGap = 0.4f;      // metres behind the pause menu while it is open

    [Header("Antenna jammed alert (one flash)")]
    public bool alertOnAntennaJam = true;
    public float jamAlertSeconds = 3f;
    float jamUntil = -1f;

    float weight, behindMenu;
    Camera cam;
    Volume volume;
    VolumeProfile profile;
    DepthOfField dof;
    Vignette vignette;
    ColorAdjustments tint;
    Transform card;
    Material borderMat, fillMat;
    UnityEngine.UI.Image leanFill, leanBorder, icon;
    TextMeshPro bang, title, sub;
    float nextText;

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (rig == null) rig = VRViewRig.Instance;
        BuildVolume();
        if (link != null) link.EventReached += OnEvent;
    }

    void OnEvent(VRLinkClient.MissionEvent ev)
    {
        if (alertOnAntennaJam && ev != null && ev.key == "ev_antenna_jammed")
            jamUntil = Time.unscaledTime + jamAlertSeconds;
    }

    void OnDisable() { TumbleBlurFeature.Strength = 0f; }

    void OnDestroy()
    {
        if (link != null) link.EventReached -= OnEvent;
        TumbleBlurFeature.Strength = 0f;
        if (profile != null) Destroy(profile);
        if (borderMat != null) Destroy(borderMat);
        if (fillMat != null) Destroy(fillMat);
    }

    // ---------------------------------------------------------------------------------

    void BuildVolume()
    {
        var go = new GameObject("Tumble Comfort Volume");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;              // above the scene's Global Volume
        volume.weight = 0f;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        dof = profile.Add<DepthOfField>(true);
        dof.mode.value = DepthOfFieldMode.Gaussian;
        dof.gaussianStart.value = blurStart;
        dof.gaussianEnd.value = blurEnd;
        dof.gaussianMaxRadius.value = blurRadius;
        dof.highQualitySampling.value = true;

        vignette = profile.Add<Vignette>(true);
        vignette.color.value = flashColor;
        vignette.intensity.value = vignetteLow;
        vignette.smoothness.value = 0.6f;
        vignette.center.value = new Vector2(0.5f, 0.5f);
        vignette.rounded.value = false;

        tint = profile.Add<ColorAdjustments>(false);   // only the colour filter is overridden
        tint.colorFilter.overrideState = true;
        tint.colorFilter.value = Color.white;

        volume.sharedProfile = profile;
    }

    void EnsureCard(Camera c)
    {
        if (card != null && cam == c) return;
        if (card != null) Destroy(card.gameObject);
        cam = c;

        // Post-processing must be on for the blur and vignette to show.
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;

        card = new GameObject("Tumble Warning Card").transform;
        card.SetParent(cam.transform, false);
        card.localPosition = new Vector3(0f, -0.04f, cardDistance);
        card.localRotation = Quaternion.identity;

        Material baseMat = cardMaterial;
        if (baseMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            baseMat = new Material(s != null ? s : Shader.Find("Sprites/Default"));
        }
        borderMat = new Material(baseMat);
        fillMat = new Material(baseMat);
        fillMat.color = cardColor;

        float w = cardSize.x, h = cardSize.y;
        if (LeanSkin.Available)
        {
            // Lean GUI look: rounded card, pulsing outline, alert icon. An opaque quad just inside the
            // card still writes depth there, so the blur (which starts at 2.5 m) leaves the card sharp.
            MakeQuad("Depth", new Vector3(0f, 0f, 0.002f), cardSize - new Vector2(0.06f, 0.06f), fillMat);
            leanFill = LeanSkin.Card(card, "Card", Vector3.zero, cardSize + new Vector2(0.03f, 0.03f), cardColor, flashColor, 0.05f, false, 30);
            leanBorder = LeanSkin.OutlineOf(leanFill);
            UiTheme theme = UiTheme.Get();
            if (theme.alert != null)
            {
                RectTransform cr = (RectTransform)leanFill.transform.parent;
                icon = LeanSkin.Rounded(cr, "Alert", theme.alert, flashColor, 0f, 0f);
                icon.type = Image.Type.Simple;
                icon.preserveAspect = true;
                icon.rectTransform.sizeDelta = new Vector2(w * 0.2f, h * 0.6f) * LeanSkin.PixelsPerMetre;
                icon.rectTransform.anchoredPosition = new Vector2(-w * 0.36f, 0f) * LeanSkin.PixelsPerMetre;
            }
        }
        else
        {
            MakeQuad("Border", new Vector3(0f, 0f, 0.004f), cardSize + new Vector2(0.04f, 0.04f), borderMat);
            MakeQuad("Fill", Vector3.zero, cardSize, fillMat);
        }

        bang = MakeText("!", new Vector3(-w * 0.36f, 0f, -0.005f), new Vector2(w * 0.22f, h * 0.85f),
                        TextAlignmentOptions.Center, true);
        title = MakeText("Title", new Vector3(w * 0.12f, h * 0.24f, -0.005f), new Vector2(w * 0.68f, h * 0.30f),
                         TextAlignmentOptions.Center, true);
        sub = MakeText("Sub", new Vector3(w * 0.12f, -h * 0.17f, -0.005f), new Vector2(w * 0.68f, h * 0.50f),
                       TextAlignmentOptions.Top, false);
        bang.text = icon != null ? "" : "!";
        card.gameObject.SetActive(false);
    }

    void MakeQuad(string name, Vector3 localPos, Vector2 size, Material mat)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Collider col = q.GetComponent<Collider>();
        if (col != null) Destroy(col);
        q.transform.SetParent(card, false);
        q.transform.localPosition = localPos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        var mr = q.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    TextMeshPro MakeText(string name, Vector3 localPos, Vector2 size, TextAlignmentOptions align, bool bold)
    {
        var go = new GameObject(name);
        go.transform.SetParent(card, false);
        go.transform.localPosition = localPos;
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.alignment = align;
        t.enableAutoSizing = true;            // fit the text to the box whatever the font scale
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = 20f;
        t.color = Color.white;
        if (bold) t.fontStyle = FontStyles.Bold;
        t.sortingOrder = 31;                  // over the card and any panels
        return t;
    }

    // ---------------------------------------------------------------------------------

    void LateUpdate()
    {
        if (link == null || volume == null) return;
        if (rig == null) rig = VRViewRig.Instance;
        Camera c = rig != null && rig.ActiveCamera != null ? rig.ActiveCamera : Camera.main;
        if (c == null) return;
        EnsureCard(c);

        bool active = comfortMode && link.IsTumbling && !LaunchSettings.MissionControlMode;   // no card on mission control's monitors
        float step = fadeSeconds > 0f ? Time.unscaledDeltaTime / fadeSeconds : 1f;
        weight = Mathf.MoveTowards(weight, active ? 1f : 0f, step);

        // One flash for the antenna jam: up and back down once over jamAlertSeconds.
        float jam = 0f;
        if (Time.unscaledTime < jamUntil && !LaunchSettings.MissionControlMode && jamAlertSeconds > 0f)
        {
            float u = 1f - (jamUntil - Time.unscaledTime) / jamAlertSeconds;
            jam = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
        }
        bool jamShown = jam > weight;             // the tumble warning wins when both are on
        float shown = Mathf.Max(weight, jam);

        volume.weight = shown;
        // the strong blur (TumbleBlurFeature on the URP renderer) on the same camera, fading with the rest
        TumbleBlurFeature.TargetCamera = c;
        TumbleBlurFeature.Strength = blurBackground ? weight * strongBlur : 0f;
        TumbleBlurFeature.StartMetres = blurStart;
        TumbleBlurFeature.EndMetres = blurEnd;
        dof.active = blurBackground && !jamShown;    // no blur for the jam alert
        vignette.active = redVignette;

        bool show = shown > 0.01f;
        if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
        if (!show) return;

        // Slow, smooth pulse: everything eases between a calm red and a slightly brighter red.
        float phase = Time.unscaledTime * pulseHz;
        float pulse = 0.5f + 0.5f * Mathf.Sin(phase * 2f * Mathf.PI);
        float k = pulse * flashAmount;
        if (jamShown) { pulse = jam; k = jam; }     // a single flash instead of the slow pulse
        borderMat.color = Color.Lerp(Color.Lerp(cardColor, flashColor, 0.6f), flashColor, k);
        bang.color = Color.Lerp(flashColor, Color.white, k);
        if (leanBorder != null) leanBorder.color = borderMat.color;
        if (icon != null) icon.color = bang.color;
        title.color = Color.white;
        vignette.intensity.value = Mathf.Lerp(vignetteLow, vignetteHigh, pulse);
        tint.colorFilter.value = Color.Lerp(Color.white, new Color(1f, 0.72f, 0.72f, 1f), 0.2f + 0.15f * k);
        // While the pause menu is open, slide the card back behind it (and scale it up by the
        // same ratio so it looks the same size) so the menu draws on top.
        PauseMenu pm = PauseMenu.Instance;
        bool menuOpen = pm != null && pm.IsOpen;
        behindMenu = Mathf.MoveTowards(behindMenu, menuOpen ? 1f : 0f, step);
        float camScale = Mathf.Max(1e-6f, cam.transform.lossyScale.z);
        float nearDist = cardDistance;                                   // camera-local
        float farDist = pm != null ? (pm.distance + behindMenuGap) / camScale : cardDistance;
        float dist = Mathf.Lerp(nearDist, Mathf.Max(nearDist, farDist), behindMenu);
        card.localPosition = new Vector3(0f, -0.04f * dist / cardDistance, dist);
        card.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, shown) * (dist / cardDistance);

        if (jamShown)
        {
            title.text = Loc.T("warn_jam_title");
            sub.text = Loc.T("warn_jam_sub");
            nextText = 0f;                            // back to the tumble text straight away after
        }
        else if (Time.unscaledTime >= nextText)
        {
            nextText = Time.unscaledTime + 0.2f;
            title.text = Loc.T("warn_title");
            string speed = link.IsFilePlayback && link.fastForwardTumbles
                ? Loc.F("warn_ff", Loc.N(link.tumbleSpeedMultiplier, "0.##"))
                : Loc.T("warn_live");
            sub.text = Loc.T("warn_blur") + "\n" + speed;
        }
    }
}
