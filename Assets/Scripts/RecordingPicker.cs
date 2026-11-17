using System.Collections.Generic;
using TMPro;
using UnityEngine;

// =====================================================================================
//  RecordingPicker — the RECORDINGS list on the intro screen (the "+" button left of DATA).
//
//  Shows every recording in RecordingLibrary, five to a page, newest first (the built-in sample
//  stays on top): its name, date and time, length, and its important events. Point and pull the
//  trigger (or A, or click) on one to play it with RECORDED FILE; the data source switches to
//  RECORDED FILE too. OPEN FOLDER opens the Recordings folder on the computer, so another file
//  (.ndjson / .json) can be copied in; it appears the next time the list opens.
//  Live sessions are added to the list automatically when they end (VRLinkClient).
//
//  MainMenu builds this when the "+" button is first pressed; nothing needs setting up.
// =====================================================================================

public class RecordingPicker : MonoBehaviour, IMenuHandler
{
    const int PerPage = 5;
    const int SortText = 20, SortCard = 18;
    static readonly Color CardColor = new Color(0.03f, 0.06f, 0.11f, 0.97f);
    static readonly Color FrameColor = new Color(0.3f, 0.85f, 1f, 0.95f);
    static readonly Color TitleColor = new Color(1f, 0.82f, 0.2f, 1f);
    static readonly Color DimColor = new Color(0.6f, 0.75f, 0.9f, 1f);

    MainMenu menu;
    GameObject menuPanel;
    readonly List<Material> materials = new List<Material>();
    TextMeshPro title, hint, pageText;
    readonly MenuButton[] rows = new MenuButton[PerPage];
    readonly TextMeshPro[] rowEvents = new TextMeshPro[PerPage];
    MenuButton bPrev, bNext, bFolder, bBack;
    List<RecordingLibrary.Entry> entries = new List<RecordingLibrary.Entry>();
    int page;

    public bool IsOpen { get { return gameObject.activeSelf; } }

    /// <summary>Build the list in the same place as the intro screen's menu panel.</summary>
    public static RecordingPicker Create(MainMenu menu, GameObject menuPanel)
    {
        var go = new GameObject("Recordings List");
        Transform anchor = menuPanel.transform;
        go.transform.SetParent(anchor.parent, false);
        go.transform.localPosition = anchor.localPosition;
        go.transform.localRotation = anchor.localRotation;
        go.transform.localScale = anchor.localScale;
        go.layer = menuPanel.layer;
        var p = go.AddComponent<RecordingPicker>();
        p.menu = menu;
        p.menuPanel = menuPanel;
        p.Build();
        go.SetActive(false);
        return p;
    }

    void OnEnable() { Loc.Changed += Refresh; }
    void OnDisable() { Loc.Changed -= Refresh; }
    void OnDestroy() { foreach (Material m in materials) if (m != null) Destroy(m); }

    public void Open()
    {
        entries = RecordingLibrary.All();
        // start on the page that has the one being played
        page = 0;
        for (int i = 0; i < entries.Count; i++)
            if (entries[i].path == LaunchSettings.RecordingPath) { page = i / PerPage; break; }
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
            case "rec_prev": if (page > 0) page--; Refresh(); return;
            case "rec_next": if ((page + 1) * PerPage < entries.Count) page++; Refresh(); return;
            case "rec_folder": Application.OpenURL("file:///" + RecordingLibrary.Folder.Replace('\\', '/')); return;
        }
        if (id.StartsWith("rec_"))
        {
            int i;
            if (int.TryParse(id.Substring(4), out i) && page * PerPage + i < entries.Count)
            {
                LaunchSettings.RecordingPath = entries[page * PerPage + i].path;
                LaunchSettings.Source = LaunchSettings.DataSource.RecordedFile;
                Close();
            }
        }
    }

    void Refresh()
    {
        if (title == null) return;
        int pages = Mathf.Max(1, (entries.Count + PerPage - 1) / PerPage);
        page = Mathf.Clamp(page, 0, pages - 1);
        title.text = Loc.T("rec_title");
        hint.text = Loc.T("rec_hint");
        pageText.text = (page + 1) + " / " + pages;
        string chosen = LaunchSettings.RecordingPath;
        for (int i = 0; i < PerPage; i++)
        {
            int k = page * PerPage + i;
            bool has = k < entries.Count;
            rows[i].gameObject.SetActive(has);
            if (!has) continue;
            RecordingLibrary.Entry e = entries[k];
            bool sel = e.path == chosen;
            rows[i].label.text = (sel ? "<color=#73FF8C>" + Loc.T("rec_selected") + "</color>   " : "") +
                                 RecordingLibrary.Title(e) + "<color=#9AB8D8>      " + RecordingLibrary.When(e) +
                                 "      " + RecordingLibrary.Length(e) + "</color>";
            rowEvents[i].text = RecordingLibrary.EventsLine(e, 4);
        }
        SetLabel(bPrev, "<");
        SetLabel(bNext, ">");
        SetLabel(bFolder, Loc.T("rec_folder"));
        SetLabel(bBack, Loc.T("menu_back"));
        bPrev.gameObject.SetActive(page > 0);
        bNext.gameObject.SetActive(page < pages - 1);
    }

    static void SetLabel(MenuButton b, string s) { if (b != null && b.label != null) b.label.text = s; }

    // ---- building (in the menu panel's space: buttons there are ~2.2 wide, y 0.6 - 2.1) ----

    void Build()
    {
        // kept above ~0.45 m: lower down, the intro screen's pedestal hides it
        Vector2 size = new Vector2(3.4f, 2.25f);
        float cy = 1.6f;
        if (LeanSkin.Available)
            LeanSkin.Card(transform, "Card", new Vector3(0f, cy, 0.03f), size, CardColor, FrameColor, 0.08f, true, SortCard, true);
        else
            Quad(transform, "Card", new Vector3(0f, cy, 0.03f), size, Unlit(CardColor));

        title = Text(transform, "Title", new Vector3(0f, 2.55f, -0.01f), new Vector2(3.0f, 0.18f), 2.4f, TextAlignmentOptions.Center);
        title.color = TitleColor; title.fontStyle = FontStyles.Bold;
        hint = Text(transform, "Hint", new Vector3(0f, 2.4f, -0.01f), new Vector2(3.1f, 0.09f), 0.8f, TextAlignmentOptions.Center);
        hint.color = DimColor;

        for (int i = 0; i < PerPage; i++)
        {
            float y = 2.18f - i * 0.3f;
            rows[i] = Button("rec_" + i, new Vector3(0f, y, 0f), new Vector2(3.1f, 0.27f), new Vector2(3.0f, 0.12f), 0.06f);
            rowEvents[i] = Text(rows[i].transform, "Events", new Vector3(0f, -0.065f, -0.035f), new Vector2(3.0f, 0.09f), 0.9f,
                                TextAlignmentOptions.Center);
            rowEvents[i].color = new Color(1f, 0.85f, 0.4f);
            rowEvents[i].textWrappingMode = TextWrappingModes.NoWrap;
        }

        float by = 0.69f;                                    // inside the card's bottom edge (0.475)
        bPrev = Button("rec_prev", new Vector3(-1.42f, by, 0f), new Vector2(0.38f, 0.22f), new Vector2(0.3f, 0.16f), 0f);
        bFolder = Button("rec_folder", new Vector3(-0.62f, by, 0f), new Vector2(1.1f, 0.22f), new Vector2(1.0f, 0.15f), 0f);
        pageText = Text(transform, "Page", new Vector3(0.12f, by, -0.01f), new Vector2(0.35f, 0.14f), 1.2f, TextAlignmentOptions.Center);
        pageText.color = DimColor;
        bBack = Button("back", new Vector3(0.82f, by, 0f), new Vector2(0.8f, 0.22f), new Vector2(0.7f, 0.15f), 0f);
        bNext = Button("rec_next", new Vector3(1.42f, by, 0f), new Vector2(0.38f, 0.22f), new Vector2(0.3f, 0.16f), 0f);

        SetLayer(transform, gameObject.layer);
    }

    MenuButton Button(string id, Vector3 pos, Vector2 size, Vector2 labelSize, float labelUp)
    {
        var go = new GameObject("Button " + id);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;                    // before MenuButton.Awake reads its rest position
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(size.x, size.y, 0.04f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(go.transform, false);
        body.transform.localScale = new Vector3(size.x, size.y, 0.04f);
        var r = body.GetComponent<MeshRenderer>();
        r.sharedMaterial = Unlit(Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        TextMeshPro label = Text(go.transform, "Label", new Vector3(0f, labelUp, -0.025f), labelSize, 1.4f, TextAlignmentOptions.Center);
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
