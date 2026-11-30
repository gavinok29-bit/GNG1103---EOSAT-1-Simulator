using TMPro;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
//  MenuButton — a 3D button (intro screen, pause menu, mission control desk and camera tiles).
//  A collider and a text label; MenuPointer (controller laser or mouse) hovers and clicks it,
//  and the click goes to its handler (or MainMenu.OnButton(id)).
//
//  Look: drawn with the Layer Lab GUI-BasicButtonPack (UiTheme / LeanSkin): the pack's square
//  button in the colour closest to baseColor replaces the box; hovering swaps it to the pack
//  colour closest to hoverColor and pops it up slightly (LeanTransition), and a click plays
//  Lean GUI's click sound (the back sound for BACK / MAIN MENU). Without the pack it uses the
//  Lean GUI rounded card, and without the theme asset it tints the box as before.
// =====================================================================================

/// <summary>Anything that reacts to its MenuButtons (MainMenu, PauseMenu, MissionControl).</summary>
public interface IMenuHandler
{
    void OnButton(string id);
}

public class MenuButton : MonoBehaviour
{
    public string id = "start";              // start / source / tutorial / language / back ...
    public TextMeshPro label;
    public Renderer body;
    public Color baseColor = new Color(0.16f, 0.32f, 0.55f, 1f);
    public Color hoverColor = new Color(0.30f, 0.62f, 1.00f, 1f);
    public float pressDepth = 0.03f;
    public bool useLeanSkin = true;
    [System.NonSerialized] public IMenuHandler handler;   // set by code-built menus; null = MainMenu

    bool hovered, shownHover, skinned, packed;   // packed: drawn with the GUI-BasicButtonPack sprites
    float press;                              // 0..1 click animation
    Vector3 restPos;
    MaterialPropertyBlock block;
    Image fill, outline;
    Transform skin;

    void Awake()
    {
        restPos = transform.localPosition;
        block = new MaterialPropertyBlock();
    }

    // Start, not Awake: code-built menus fill in `body` right after AddComponent.
    void Start()
    {
        // one line, shrunk to fit (Conthrax is a wide font, and "-60 s" shouldn't break in two)
        if (label != null) label.textWrappingMode = TextWrappingModes.NoWrap;
        if (useLeanSkin) BuildSkin();
        ApplyColor(baseColor, true);
    }

    void BuildSkin()
    {
        if (skinned || body == null || !LeanSkin.Available) return;
        Transform b = body.transform;
        if (b == transform) return;           // the box is the button itself: nothing to swap
        Vector3 s = b.localScale;
        Vector3 front = b.localPosition - new Vector3(0f, 0f, Mathf.Abs(s.z) * 0.5f);
        Vector2 size = new Vector2(Mathf.Abs(s.x), Mathf.Abs(s.y));
        float corner = Mathf.Min(size.x, size.y) * 0.18f;
        int order = label != null ? label.sortingOrder - 1 : -1;   // just under its own label
        if (LeanSkin.PackButtons)
        {
            // GUI-BasicButtonPack: the sprite closest to this button's colour (and to its hover colour while pointed at)
            fill = LeanSkin.ButtonCard(transform, "Pack Button", front, size, baseColor, order);
            outline = null;
            packed = true;
        }
        else
        {
            fill = LeanSkin.Card(transform, "Lean Button", front, size, baseColor, Outline(baseColor), corner, true, order);
            outline = LeanSkin.OutlineOf(fill);
        }
        skin = fill.transform.parent;
        body.enabled = false;
        skinned = true;
    }

    static Color Outline(Color c) { Color o = Color.Lerp(c, Color.white, 0.45f); o.a = 0.95f; return o; }

    public void SetHover(bool on) { hovered = on; }

    /// <summary>Move the button (local position) and make that its resting place for the press animation.</summary>
    public void MoveTo(Vector3 localPosition) { transform.localPosition = restPos = localPosition; }

    /// <summary>True while a pointer (controller laser or mouse) is on it.</summary>
    public bool Hovered { get { return hovered; } }

    public void Click()
    {
        press = 1f;
        LeanSkin.Click(transform.position, id == "back" || id == "menu" || id == "mainmenu");
        if (skin != null) { skin.localScale = Vector3.one * 0.9f / LeanSkin.PixelsPerMetre; LeanSkin.PopScaled(skin, Vector3.one / LeanSkin.PixelsPerMetre, 1f, 0.25f); }
        // The menu that built this button (e.g. PauseMenu) takes the click; otherwise the intro screen.
        if (handler != null) handler.OnButton(id);
        else if (MainMenu.Instance != null) MainMenu.Instance.OnButton(id);
    }

    void Update()
    {
        press = Mathf.MoveTowards(press, 0f, Time.unscaledDeltaTime * 5f);
        transform.localPosition = restPos + new Vector3(0f, 0f, pressDepth * press);   // pushes away from the viewer
        if (hovered != shownHover) ApplyColor(hovered ? hoverColor : baseColor, false);
    }

    void ApplyColor(Color c, bool instant)
    {
        shownHover = hovered;
        if (packed)
        {
            // swap to the pack sprite nearest the new colour; the sprite carries the colour itself
            Sprite s = LeanSkin.ButtonSprite(c);
            if (s != null) fill.sprite = s;
            fill.color = new Color(1f, 1f, 1f, c.a);
            if (!instant) LeanSkin.PopScaled(skin, Vector3.one / LeanSkin.PixelsPerMetre, hovered ? 1.05f : 1f);
            return;
        }
        if (skinned)
        {
            if (instant) { fill.color = c; if (outline != null) outline.color = Outline(c); return; }
            LeanSkin.Fade(fill, c);
            LeanSkin.Fade(outline, hovered ? Color.white : Outline(c));
            LeanSkin.PopScaled(skin, Vector3.one / LeanSkin.PixelsPerMetre, hovered ? 1.05f : 1f);
            return;
        }
        if (body == null) return;
        body.GetPropertyBlock(block);
        block.SetColor("_BaseColor", c);            // URP Lit / Unlit
        block.SetColor("_Color", c);                // built-in fallback
        block.SetColor("_EmissionColor", c * (hovered ? 0.6f : 0.25f));
        body.SetPropertyBlock(block);
    }
}
