using Lean.Transition;
using UnityEngine;
using UnityEngine.UI;

// =====================================================================================
//  LeanSkin — draws the project's UI with the Lean GUI look (see UiTheme):
//
//    Card(...)      a rounded panel with a soft shadow and an outline, as a small world-space
//                   canvas; used for the pause menu pages, tutorial screen, tumble warning,
//                   intro menu console and every MenuButton
//    Rounded(...)   one rounded Image inside an existing canvas (info panels, camera wheel)
//    Click(...)     Lean GUI's click / back sound
//    Fade / Pop     colour and scale animations with LeanTransition
//
//  The project's pointers (MenuPointer, the panel grabber) ray-cast against colliders, so
//  the Lean GUI components that need Unity's EventSystem (LeanButton, LeanWindow) aren't
//  used; its art, sounds and LeanTransition animations are.
// =====================================================================================

public static class LeanSkin
{
    /// <summary>Canvas pixels per metre for world-space cards.</summary>
    public const float PixelsPerMetre = 1000f;

    public static bool Available { get { UiTheme t = UiTheme.Get(); return t != null && t.panel != null; } }

    /// <summary>A rounded card facing -Z of `parent` (the side the camera sees), centred on localPos.
    /// Returns the card's fill Image; its outline is the next sibling (OutlineOf).</summary>
    public static Image Card(Transform parent, string name, Vector3 localPos, Vector2 sizeMetres,
                             Color fill, Color outline, float cornerMetres = 0.03f, bool shadow = true, int sortingOrder = -1,
                             bool opaqueBacking = false, bool sciFi = true)
    {
        UiTheme theme = UiTheme.Get();
        // sciFi: false keeps the Lean GUI rounded card (the guided tour's screen and caption)
        if (sciFi && SciFi) return SciFiCard(parent, name, localPos, sizeMetres, fill, outline, sortingOrder, opaqueBacking);
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 0;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;   // below the 3D text in front of it; menus use a high order to stay on top
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = sizeMetres * PixelsPerMetre;
        rt.localScale = Vector3.one / PixelsPerMetre;

        float cornerPx = cornerMetres * PixelsPerMetre;
        if (shadow && theme != null && theme.shadow != null)
        {
            Image s = Rounded(rt, "Shadow", theme.shadow, theme.shadowColor, cornerPx * 2.2f, 27f);
            Stretch(s.rectTransform, -cornerPx * 1.2f);
            s.rectTransform.anchoredPosition = new Vector2(0f, -cornerPx * 0.35f);
        }
        // An opaque quad just behind the card writes depth there, so the tumbling blur (which only
        // blurs what's far away) leaves the card sharp. Inset so it hides behind the rounded corners.
        if (opaqueBacking) Backing(rt, fill, sizeMetres * PixelsPerMetre, cornerPx * 0.7f);
        Image f = Rounded(rt, "Fill", theme != null ? theme.panel : null, fill, cornerPx, 12f);
        Stretch(f.rectTransform, 0f);
        Image o = Rounded(rt, "Outline", theme != null ? theme.outline : null, outline, cornerPx, 12f);
        Stretch(o.rectTransform, 0f);
        if (theme == null || theme.outline == null) o.enabled = false;
        return f;
    }

    /// <summary>The outline Image of a Card.</summary>
    public static Image OutlineOf(Image cardFill)
    {
        if (cardFill == null) return null;
        Transform t = cardFill.transform.parent.Find("Outline");
        return t != null ? t.GetComponent<Image>() : null;
    }

    /// <summary>A rounded, sliced Image inside a canvas. `borderPx` is the sprite's own slice border,
    /// so the corner ends up `cornerPx` canvas pixels round.</summary>
    public static Image Rounded(RectTransform parent, string name, Sprite sprite, Color color, float cornerPx, float borderPx)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        img.color = color;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = cornerPx > 0.01f ? borderPx / cornerPx : 1f;
        }
        return img;
    }

    /// <summary>Give an Image that already exists the rounded panel look.</summary>
    public static void MakeRounded(Image img, float cornerPx, bool outlineOnly = false)
    {
        UiTheme theme = UiTheme.Get();
        if (img == null || theme == null) return;
        Sprite s = outlineOnly ? theme.outline : theme.panel;
        if (s == null) return;
        img.sprite = s;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = cornerPx > 0.01f ? 12f / cornerPx : 1f;
    }

    /// <summary>A shadow and an outline around an existing rounded Image (same canvas).</summary>
    public static Image Decorate(Image img, Color outline, float cornerPx, bool shadow = true)
    {
        UiTheme theme = UiTheme.Get();
        if (img == null || theme == null) return null;
        RectTransform rt = img.rectTransform;
        if (shadow && theme.shadow != null)
        {
            Image s = Rounded((RectTransform)rt.parent, img.name + " Shadow", theme.shadow, theme.shadowColor, cornerPx * 2.2f, 27f);
            CopyRect(rt, s.rectTransform, cornerPx * 1.2f);
            s.rectTransform.anchoredPosition += new Vector2(0f, -cornerPx * 0.35f);
            s.transform.SetSiblingIndex(rt.GetSiblingIndex());
        }
        Image o = null;
        if (theme.outline != null)
        {
            o = Rounded((RectTransform)rt.parent, img.name + " Outline", theme.outline, outline, cornerPx, 12f);
            CopyRect(rt, o.rectTransform, 0f);
            o.transform.SetSiblingIndex(rt.GetSiblingIndex() + 1);
        }
        return o;
    }

    /// <summary>Replace a box-shaped backplate (a cube or quad) with a rounded card of the same size.</summary>
    public static Image ReplaceBackplate(Renderer r, Color fill, Color outline, float cornerMetres = 0.05f, bool sciFi = true)
    {
        if (r == null) return null;
        return ReplaceBackplate(r, fill, outline, cornerMetres, BackplateArea(r), sciFi);
    }

    /// <summary>A box backplate's own area, in its parent's local x / y (metres).</summary>
    public static Rect BackplateArea(Renderer r)
    {
        Vector3 s = r.transform.localScale, p = r.transform.localPosition;
        return new Rect(p.x - Mathf.Abs(s.x) * 0.5f, p.y - Mathf.Abs(s.y) * 0.5f, Mathf.Abs(s.x), Mathf.Abs(s.y));
    }

    /// <summary>Replace a box-shaped backplate with a card covering `area` (in the backplate's parent's
    /// local x / y, metres) instead of the box's own size: to take in things that stick out of the box.</summary>
    public static Image ReplaceBackplate(Renderer r, Color fill, Color outline, float cornerMetres, Rect area, bool sciFi = true)
    {
        if (r == null || !Available) return null;
        Transform t = r.transform;
        Vector3 s = t.localScale;
        Vector3 front = new Vector3(area.center.x, area.center.y, t.localPosition.z - Mathf.Abs(s.z) * 0.5f);
        Image card = Card(t.parent, t.name + " (Lean)", front, area.size, fill, outline, cornerMetres, true, -2, false, sciFi);   // under the buttons (-1)
        r.enabled = false;
        return card;
    }

    // ---- panels: SCI FI UI Elements ------------------------------------------------
    //
    // Two looks from the pack, both a solid fill with a frame in the panel's accent colour over it:
    //   * Panel-1 (menu cards: pause menu, intro console, tumble warning ...): a frame with a header tab,
    //     over a plain dark rectangle.
    //   * the cut-corner panel (the floating info panels, when its sprites are in UiTheme): the pack's
    //     Panel-4 outline over Panel-5's shape made solid (EOSAT/UI/SciFiFrame and SciFiFill), both
    //     9-sliced so the cut corner keeps its shape.

    /// <summary>True when panels use the SCI FI UI Elements look.</summary>
    public static bool SciFi
    {
        get { UiTheme t = UiTheme.Get(); return t != null && t.useSciFiPanels && t.sciFiFrame != null; }
    }

    /// <summary>True when the cut-corner look is available (the floating info panels use it then).</summary>
    public static bool SciFiCut
    {
        get { UiTheme t = UiTheme.Get(); return SciFi && t.sciFiCutFrame != null; }
    }

    // A sprite's size in canvas pixels at pixelsPerUnitMultiplier 1. Unity shrinks big images on import
    // (Panel-1: 2576 -> 2048 px) and lowers the sprite's pixels-per-unit to match, so it still draws at its
    // original size: work from that, not from the shrunk rect (canvases use 100 reference pixels per unit).
    static Vector2 DrawnSize(Sprite s)
    {
        return s.rect.size * (100f / Mathf.Max(1e-3f, s.pixelsPerUnit));
    }

    static Image SlicedImage(RectTransform parent, string name, Sprite s, Color color, float multiplier)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        img.color = color;
        if (s != null)
        {
            img.sprite = s;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = multiplier;
        }
        return img;
    }

    // -- Panel-1 --
    // Its inner frame line (the edge of the area the fill covers) sits this far in from the sprite's
    // edges, as a fraction of the sprite (measured on the image):
    const float FrameInsetSide = 0.0439f, FrameInsetTop = 0.172f, FrameInsetBottom = 0.074f;

    // The frame is 9-sliced; one scale for its corners keeps their shape, set so the frame spans the
    // whole width or height (whichever runs out first) and the middle stretches for the rest.
    static float FrameMultiplier(Sprite s, Vector2 sizePx)
    {
        Vector2 d = DrawnSize(s);
        return Mathf.Max(d.x / Mathf.Max(1f, sizePx.x), d.y / Mathf.Max(1f, sizePx.y));
    }

    /// <summary>How far in from each edge (left, right, top, bottom; canvas pixels) Panel-1's inner line
    /// sits on a panel of this size: keep text and content inside it.</summary>
    public static Vector4 SciFiInsets(Vector2 sizePx)
    {
        UiTheme t = UiTheme.Get();
        if (t == null || t.sciFiFrame == null) return Vector4.zero;
        Sprite s = t.sciFiFrame;
        Vector2 d = DrawnSize(s) / FrameMultiplier(s, sizePx);
        return new Vector4(FrameInsetSide * d.x, FrameInsetSide * d.x, FrameInsetTop * d.y, FrameInsetBottom * d.y);
    }

    // A card whose CONTENT area keeps the size it was asked for: the fill covers exactly that area and the
    // frame is drawn around it (its header tab above), so menus laid out for the old cards still fit.
    static Image SciFiCard(Transform parent, string name, Vector3 localPos, Vector2 sizeMetres,
                           Color fill, Color outline, int sortingOrder, bool opaqueBacking)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 0;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;
        var rt = (RectTransform)go.transform;
        Vector2 size = sizeMetres * PixelsPerMetre;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one / PixelsPerMetre;

        if (opaqueBacking) Backing(rt, fill, size, 1f);
        Image f = Rounded(rt, "Fill", null, fill, 0f, 0f);          // solid: no sprite
        Stretch(f.rectTransform, 0f);

        // Frame around the fill: its inner line on the fill's edge. Sized from the content first, then
        // once more from its own (bigger) size so the corners come out right.
        Vector4 ins = SciFiInsets(size);
        Vector2 outer = size + new Vector2(ins.x + ins.y, ins.z + ins.w);
        ins = SciFiInsets(outer);
        outer = size + new Vector2(ins.x + ins.y, ins.z + ins.w);
        Sprite s = UiTheme.Get().sciFiFrame;
        Image o = SlicedImage(rt, "Outline", s, outline, FrameMultiplier(s, outer));
        RectTransform ort = o.rectTransform;
        ort.anchorMin = Vector2.zero;
        ort.anchorMax = Vector2.one;
        ort.offsetMin = new Vector2(-ins.x, -ins.w);
        ort.offsetMax = new Vector2(ins.y, ins.z);
        return f;
    }

    /// <summary>Turn an existing full-size panel background into a Panel-1 sci-fi panel: the background
    /// becomes a solid fill inside the frame's inner line, and the frame (returned, in `accent`) is drawn
    /// over it at the background's full size. Use <see cref="SciFiInsets"/> to keep content inside.</summary>
    public static Image SciFiPanel(Image background, Color accent)
    {
        if (background == null || !SciFi) return null;
        RectTransform rt = background.rectTransform;
        Vector2 size = PanelSize(rt);
        Vector4 ins = SciFiInsets(size);
        Sprite s = UiTheme.Get().sciFiFrame;
        Image frame = SlicedImage((RectTransform)rt.parent, background.name + " Frame", s, accent, FrameMultiplier(s, size));
        CopyRect(rt, frame.rectTransform, 0f);
        frame.transform.SetSiblingIndex(rt.GetSiblingIndex() + 1);

        background.sprite = null;                                   // solid
        background.type = Image.Type.Simple;
        rt.offsetMin += new Vector2(ins.x, ins.w);
        rt.offsetMax -= new Vector2(ins.y, ins.z);
        return frame;
    }

    static Vector2 PanelSize(RectTransform rt)
    {
        Vector2 size = rt.rect.size;
        return size.x < 1f || size.y < 1f ? ((RectTransform)rt.parent).sizeDelta : size;
    }

    // -- the cut-corner panel (GROUND TRACK) --
    // Measured on EOSAT/UI/SciFiFrame (1144 x 712 px): the cut corner is ~180 px across, the line ~22 px.
    const float CutCornerSrcPx = 180f, LineSrcPx = 22f;

    // The cut corner about 14% of the panel's shorter side (36 to 110 canvas pixels), the same on fill and frame.
    static float CutMultiplier(Sprite s, Vector2 sizePx)
    {
        float cut = Mathf.Clamp(0.14f * Mathf.Min(sizePx.x, sizePx.y), 36f, 110f);
        return CutCornerSrcPx * (100f / Mathf.Max(1e-3f, s.pixelsPerUnit)) / cut;
    }

    /// <summary>How far in from each edge (left, right, top, bottom; canvas pixels) content should start on a
    /// cut-corner panel of this size: clear of the line, with the top margin clearing the cut corner.</summary>
    public static Vector4 SciFiCutInsets(Vector2 sizePx)
    {
        UiTheme t = UiTheme.Get();
        if (t == null || t.sciFiCutFrame == null) return Vector4.zero;
        Sprite s = t.sciFiCutFrame;
        float k = (100f / Mathf.Max(1e-3f, s.pixelsPerUnit)) / CutMultiplier(s, sizePx);
        float cut = CutCornerSrcPx * k, line = LineSrcPx * k;
        return new Vector4(line * 1.5f, line * 1.5f, cut * 0.5f + line, line * 1.5f);
    }

    /// <summary>Turn an existing full-size panel background into a cut-corner panel: the background takes the
    /// panel's shape (fill) and the outline (returned, in `accent`) is drawn over it. Use
    /// <see cref="SciFiCutInsets"/> to keep content clear of the line and the cut corner.</summary>
    public static Image SciFiCutPanel(Image background, Color accent)
    {
        if (background == null || !SciFiCut) return null;
        UiTheme theme = UiTheme.Get();
        RectTransform rt = background.rectTransform;
        Vector2 size = PanelSize(rt);
        float m = CutMultiplier(theme.sciFiCutFrame, size);
        if (theme.sciFiCutFill != null)
        {
            background.sprite = theme.sciFiCutFill;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = m;
        }
        else
        {
            background.sprite = null;                               // a plain rectangle
            background.type = Image.Type.Simple;
        }
        Image frame = SlicedImage((RectTransform)rt.parent, background.name + " Frame", theme.sciFiCutFrame, accent, m);
        CopyRect(rt, frame.rectTransform, 0f);
        frame.transform.SetSiblingIndex(rt.GetSiblingIndex() + 1);
        return frame;
    }

    // -- label frames: the pack's Button-1 (corner brackets and a thin line) --
    // On Button-1 (788 x 263 px) the line runs ~25 px in from every edge: the fill stops there.
    const float LabelLineInset = 25f / 263f;

    /// <summary>True when small labels can use the bracket frame.</summary>
    public static bool LabelFrames
    {
        get { UiTheme t = UiTheme.Get(); return t != null && t.useSciFiPanels && t.labelFrame != null; }
    }

    /// <summary>A small label backing facing -Z of `parent`: a dark fill inside the pack's bracket frame
    /// (Button-1), its corners scaled to the label's height so its width can change freely later.
    /// Returns the card's RectTransform (resize it with sizeDelta, in canvas pixels).</summary>
    public static RectTransform LabelCard(Transform parent, string name, Vector3 localPos, Vector2 sizeMetres,
                                          Color fill, Color frame, int sortingOrder)
    {
        Sprite s = UiTheme.Get().labelFrame;
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 0;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;
        var rt = (RectTransform)go.transform;
        Vector2 size = sizeMetres * PixelsPerMetre;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one / PixelsPerMetre;

        float m = DrawnSize(s).y / Mathf.Max(1f, size.y);        // the frame's full height = the label's height
        float inset = LabelLineInset * size.y;
        Image f = Rounded(rt, "Fill", null, fill, 0f, 0f);
        Stretch(f.rectTransform, -inset);                         // inside the frame's line
        Image o = SlicedImage(rt, "Outline", s, frame, m);
        Stretch(o.rectTransform, 0f);
        return rt;
    }

    // ---- buttons: Layer Lab GUI-BasicButtonPack -------------------------------------

    /// <summary>True when buttons use the GUI-BasicButtonPack sprites.</summary>
    public static bool PackButtons
    {
        get { UiTheme t = UiTheme.Get(); return t != null && t.useButtonPack && t.buttons != null && t.buttons.Length > 0; }
    }

    /// <summary>The pack's button sprite closest in colour to `c` (hue first for colourful colours,
    /// brightness for greys).</summary>
    public static Sprite ButtonSprite(Color c)
    {
        UiTheme t = UiTheme.Get();
        if (t == null || t.buttons == null) return null;
        Sprite best = null;
        float bestD = float.MaxValue;
        foreach (UiTheme.ButtonSkin b in t.buttons)
        {
            if (b == null || b.sprite == null) continue;
            float d = ColourDistance(c, b.color);
            if (d < bestD) { bestD = d; best = b.sprite; }
        }
        return best;
    }

    static float ColourDistance(Color a, Color b)
    {
        float ma = Mathf.Max(a.r, Mathf.Max(a.g, a.b)), mb = Mathf.Max(b.r, Mathf.Max(b.g, b.b));
        float na = Mathf.Max(ma, 1e-3f), nb = Mathf.Max(mb, 1e-3f);
        Vector3 ca = new Vector3(a.r, a.g, a.b) / na, cb = new Vector3(b.r, b.g, b.b) / nb;
        float sat = (ma - Mathf.Min(a.r, Mathf.Min(a.g, a.b))) / na;     // how colourful `a` is
        return (ca - cb).magnitude * (0.25f + sat) + Mathf.Abs(ma - mb);
    }

    /// <summary>Give an existing Image the button pack's look in the colour closest to `c`: a pill whose
    /// rounded ends keep their shape at any width.</summary>
    public static void MakeButton(Image img, Color c, float heightPx)
    {
        Sprite s = ButtonSprite(c);
        if (img == null || s == null) return;
        img.sprite = s;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = DrawnSize(s).y / Mathf.Max(1f, heightPx);
        img.color = new Color(1f, 1f, 1f, c.a);                  // the sprite has its own colour
    }

    /// <summary>A button-pack button facing -Z of `parent`, as a small world-space canvas (MenuButton).</summary>
    public static Image ButtonCard(Transform parent, string name, Vector3 localPos, Vector2 sizeMetres, Color c, int sortingOrder)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 0;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;
        var rt = (RectTransform)go.transform;
        Vector2 size = sizeMetres * PixelsPerMetre;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one / PixelsPerMetre;
        Image img = Rounded(rt, "Fill", null, Color.white, 0f, 0f);
        Stretch(img.rectTransform, 0f);
        MakeButton(img, c, size.y);
        return img;
    }

    // ---- sounds and animation ------------------------------------------------------

    public static void Click(Vector3 at, bool back = false)
    {
        UiTheme theme = UiTheme.Get();
        if (theme == null) return;
        AudioClip c = back && theme.back != null ? theme.back : theme.click;
        if (c == null) return;
        // 2D (not placed at the button), so a click is always at full volume wherever the button is
        if (clickSource == null)
        {
            var go = new GameObject("UI Click Sound");
            Object.DontDestroyOnLoad(go);
            clickSource = go.AddComponent<AudioSource>();
            clickSource.spatialBlend = 0f;
            clickSource.playOnAwake = false;
            clickSource.priority = 0;
        }
        clickSource.PlayOneShot(c, Mathf.Clamp01(theme.volume) * ClickBoost);
    }

    static AudioSource clickSource;
    const float ClickBoost = 1.6f;   // PlayOneShot allows above 1: louder than the clip itself

    /// <summary>Animate a Graphic's colour (LeanTransition).</summary>
    public static void Fade(Graphic g, Color to, float seconds = 0.12f)
    {
        if (g == null) return;
        g.colorTransition(to, seconds, LeanEase.Smooth);
    }

    /// <summary>Animate a Transform's scale (LeanTransition), with a little overshoot.</summary>
    public static void Pop(Transform t, float scale, float seconds = 0.18f)
    {
        if (t == null) return;
        t.localScaleTransition(Vector3.one * scale, seconds, LeanEase.BackOut);
    }

    public static void PopScaled(Transform t, Vector3 baseScale, float scale, float seconds = 0.18f)
    {
        if (t == null) return;
        t.localScaleTransition(baseScale * scale, seconds, LeanEase.BackOut);
    }

    static Material backingMat;

    /// <summary>An opaque quad behind a canvas element (sizes in canvas pixels).</summary>
    public static void Backing(RectTransform canvasRect, Color color, Vector2 sizePx, float insetPx)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Depth Backing";
        Object.Destroy(q.GetComponent<Collider>());
        q.layer = canvasRect.gameObject.layer;
        q.transform.SetParent(canvasRect, false);
        q.transform.localPosition = new Vector3(0f, 0f, 1f);     // 1 px (1 mm) behind
        q.transform.localScale = new Vector3(Mathf.Max(1f, sizePx.x - 2f * insetPx), Mathf.Max(1f, sizePx.y - 2f * insetPx), 1f);
        if (backingMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            backingMat = new Material(sh != null ? sh : Shader.Find("Unlit/Color"));
        }
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = backingMat;
        var block = new MaterialPropertyBlock();
        Color c = color; c.a = 1f;
        block.SetColor("_BaseColor", c);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // ---- helpers -----------------------------------------------------------------

    static void Stretch(RectTransform r, float outset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(-outset, -outset);
        r.offsetMax = new Vector2(outset, outset);
    }

    static void CopyRect(RectTransform from, RectTransform to, float outset)
    {
        to.anchorMin = from.anchorMin;
        to.anchorMax = from.anchorMax;
        to.pivot = from.pivot;
        to.anchoredPosition = from.anchoredPosition;
        to.sizeDelta = from.sizeDelta + new Vector2(outset * 2f, outset * 2f);
        to.localScale = from.localScale;
        to.localRotation = from.localRotation;
    }
}
