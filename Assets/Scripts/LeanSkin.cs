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
                             bool opaqueBacking = false)
    {
        UiTheme theme = UiTheme.Get();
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
    public static Image ReplaceBackplate(Renderer r, Color fill, Color outline, float cornerMetres = 0.05f)
    {
        if (r == null || !Available) return null;
        Transform t = r.transform;
        Vector3 s = t.localScale;
        Vector3 front = t.localPosition - new Vector3(0f, 0f, Mathf.Abs(s.z) * 0.5f);
        Image card = Card(t.parent, t.name + " (Lean)", front, new Vector2(Mathf.Abs(s.x), Mathf.Abs(s.y)), fill, outline, cornerMetres, true, -2);   // under the buttons (-1)
        r.enabled = false;
        return card;
    }

    // ---- sounds and animation ------------------------------------------------------

    public static void Click(Vector3 at, bool back = false)
    {
        UiTheme theme = UiTheme.Get();
        if (theme == null) return;
        AudioClip c = back && theme.back != null ? theme.back : theme.click;
        if (c != null) AudioSource.PlayClipAtPoint(c, at, theme.volume);
    }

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
