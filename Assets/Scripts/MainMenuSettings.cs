using System.Collections.Generic;
using TMPro;
using UnityEngine;

// =====================================================================================
//  MainMenuSettings — the SETTINGS page of the intro screen (the SETTINGS button beside TUTORIAL).
//
//  The same choices as the pause menu's SETTINGS page, so they can be set before starting:
//    LANGUAGE     English <-> Français
//    PANEL INFO   standard <-> advanced (InfoSettings)
//    POWER DATA   on <-> off (PowerSettings)
//    COLOURS      standard <-> colour-blind safe (ColourSettings)
//    VOICE        on <-> off (VoiceSettings, Windows: the headset mic, or the PC's default mic)
//    BACK         back to the menu (or Esc / the left controller's menu button)
//  Every choice is saved (PlayerPrefs) and used by the simulator and the mission control room.
//
//  MainMenu builds this when SETTINGS is first pressed; nothing needs setting up.
// =====================================================================================

public class MainMenuSettings : MonoBehaviour, IMenuHandler
{
    const int SortText = 20, SortCard = 18;
    static readonly Color CardColor = new Color(0.03f, 0.06f, 0.11f, 0.97f);
    static readonly Color FrameColor = new Color(0.3f, 0.85f, 1f, 0.95f);
    static readonly Color TitleColor = new Color(1f, 0.82f, 0.2f, 1f);
    static readonly Color DimColor = new Color(0.6f, 0.75f, 0.9f, 1f);

    MainMenu menu;
    GameObject menuPanel;
    readonly List<Material> materials = new List<Material>();
    TextMeshPro title, note, hint;
    MenuButton bLanguage, bInfo, bPower, bColour, bVoice, bBack;

    public bool IsOpen { get { return gameObject.activeSelf; } }

    /// <summary>Build the page in the same place as the intro screen's menu panel.</summary>
    public static MainMenuSettings Create(MainMenu menu, GameObject menuPanel)
    {
        var go = new GameObject("Settings Page");
        Transform anchor = menuPanel.transform;
        go.transform.SetParent(anchor.parent, false);
        go.transform.localPosition = anchor.localPosition;
        go.transform.localRotation = anchor.localRotation;
        go.transform.localScale = anchor.localScale;
        go.layer = menuPanel.layer;
        var s = go.AddComponent<MainMenuSettings>();
        s.menu = menu;
        s.menuPanel = menuPanel;
        s.Build();
        go.SetActive(false);
        return s;
    }

    void OnEnable() { Loc.Changed += Refresh; }
    void OnDisable() { Loc.Changed -= Refresh; }
    void OnDestroy() { foreach (Material m in materials) if (m != null) Destroy(m); }

    public void Open()
    {
        if (menuPanel != null) menuPanel.SetActive(false);
        gameObject.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        gameObject.SetActive(false);
        if (menuPanel != null) menuPanel.SetActive(true);
        if (menu != null) menu.Refresh();
    }

    public void OnButton(string id)
    {
        switch (id)
        {
            case "back": Close(); return;
            case "language": Loc.Toggle(); return;            // Refresh runs from Loc.Changed
            case "info": InfoSettings.Toggle(); break;
            case "power": PowerSettings.Toggle(); break;
            case "colour": ColourSettings.Toggle(); break;
            case "voice": if (VoiceSettings.Supported) VoiceSettings.Toggle(); break;
        }
        Refresh();
    }

    void Refresh()
    {
        if (title == null) return;
        title.text = Loc.T("pause_settings");
        note.text = Loc.T("menu_settings_note");
        hint.text = Loc.T("pause_hint");
        SetLabel(bLanguage, Loc.T("menu_language"));
        SetLabel(bInfo, Loc.T(InfoSettings.Advanced ? "pause_info_adv" : "pause_info_std"));
        SetLabel(bPower, Loc.T(PowerSettings.Enabled ? "pause_power_on" : "pause_power_off"));
        SetLabel(bColour, Loc.T(ColourSettings.LabelKey));
        SetLabel(bVoice, !VoiceSettings.Supported ? Loc.T("pause_voice_na")
                         : Loc.T(VoiceSettings.Enabled ? "pause_voice_on" : "pause_voice_off"));
        SetLabel(bBack, Loc.T("menu_back"));
    }

    static void SetLabel(MenuButton b, string s) { if (b != null && b.label != null) b.label.text = s; }

    // ---- building (in the menu panel's space; kept above ~0.45 m, lower down the pedestal hides it) ----

    void Build()
    {
        Vector2 size = new Vector2(2.9f, 2.45f);
        float cy = 1.5f;
        if (LeanSkin.Available)
            LeanSkin.Card(transform, "Card", new Vector3(0f, cy, 0.03f), size, CardColor, FrameColor, 0.08f, true, SortCard, true);
        else
            Quad(transform, "Card", new Vector3(0f, cy, 0.03f), size, Unlit(CardColor));

        title = Text(transform, "Title", new Vector3(0f, 2.55f, -0.01f), new Vector2(2.6f, 0.22f), 2.6f, TextAlignmentOptions.Center);
        title.color = TitleColor; title.fontStyle = FontStyles.Bold;
        note = Text(transform, "Note", new Vector3(0f, 2.38f, -0.01f), new Vector2(2.6f, 0.09f), 0.8f, TextAlignmentOptions.Center);
        note.color = DimColor;

        // A backing the laser stops on (not a button, so the buttons in front of it still win):
        // without it the laser went straight through the card between the buttons.
        var back = new GameObject("Card Collider");
        back.transform.SetParent(transform, false);
        back.transform.localPosition = new Vector3(0f, cy, 0.03f);
        back.AddComponent<BoxCollider>().size = new Vector3(size.x, size.y, 0.02f);

        Vector2 btn = new Vector2(2.4f, 0.26f), lbl = new Vector2(2.2f, 0.17f);
        bLanguage = Button("language", new Vector3(0f, 2.15f, 0f), btn, lbl);
        bInfo = Button("info", new Vector3(0f, 1.85f, 0f), btn, lbl);
        bPower = Button("power", new Vector3(0f, 1.55f, 0f), btn, lbl);
        bColour = Button("colour", new Vector3(0f, 1.25f, 0f), btn, lbl);
        bVoice = Button("voice", new Vector3(0f, 0.95f, 0f), btn, lbl);
        bBack = Button("back", new Vector3(0f, 0.6f, 0f), new Vector2(1.2f, 0.26f), new Vector2(1.0f, 0.17f));

        hint = Text(transform, "Hint", new Vector3(0f, 0.38f, -0.01f), new Vector2(2.7f, 0.08f), 0.7f, TextAlignmentOptions.Center);
        hint.color = DimColor;

        SetLayer(transform, gameObject.layer);
    }

    MenuButton Button(string id, Vector3 pos, Vector2 size, Vector2 labelSize)
    {
        var go = new GameObject("Button " + id);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;                    // before MenuButton.Awake reads its rest position
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(size.x, size.y + 0.04f, 0.04f);   // a little taller: no dead gaps between rows

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(go.transform, false);
        body.transform.localScale = new Vector3(size.x, size.y, 0.04f);
        var r = body.GetComponent<MeshRenderer>();
        r.sharedMaterial = Unlit(Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        TextMeshPro label = Text(go.transform, "Label", new Vector3(0f, 0f, -0.025f), labelSize, 1.4f, TextAlignmentOptions.Center);
        label.color = Color.white;
        label.fontStyle = FontStyles.Bold;

        var b = go.AddComponent<MenuButton>();
        b.id = id;
        b.handler = this;
        b.label = label;
        b.body = r;
        b.pressDepth = 0.015f;
        b.baseColor = new Color(0.10f, 0.20f, 0.36f, 1f);
        b.hoverColor = new Color(0.25f, 0.55f, 0.95f, 1f);
        return b;
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    void Quad(Transform parent, string name, Vector3 pos, Vector2 size, Material mat)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.localPosition = pos;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    Material Unlit(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        materials.Add(m);
        return m;
    }

    static TextMeshPro Text(Transform parent, string name, Vector3 pos, Vector2 size, float maxFont, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = maxFont;
        t.alignment = align;
        t.richText = true;
        t.sortingOrder = SortText;
        return t;
    }
}
