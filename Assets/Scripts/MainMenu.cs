using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// =====================================================================================
//  MainMenu — the EOSAT-1 intro screen (StartingScreen scene).
//
//  Buttons (built by Tools > EOSAT-1 > Build Intro Screen In Open Scene):
//    START       loads the simulator scene with the chosen data source
//    MISSION CONTROL VIEW  loads the mission control room (MissionControl scene), which runs the
//                simulator behind its monitors with the same data source
//    DATA SOURCE switches between LIVE (TCP to vr_stub.py / the simulator) and RECORDED FILE
//    +           (left of DATA SOURCE) the RECORDINGS list: pick which recording RECORDED FILE
//                plays, see each one's date, time and important events (RecordingPicker)
//    TUTORIAL    starts the guided tour (TutorialController) here on the platform
//    SETTINGS    (the old LANGUAGE button) opens MainMenuSettings: LANGUAGE (English <-> Français,
//                everything, including the simulator scene), panel info, power data, colours, voice
//    QUIT        (right of SETTINGS, red) closes the app (in the Editor: stops Play mode)
//
//  Point with either controller and pull the trigger, or click with the mouse.
//  Keyboard shortcuts on desktop: Enter = start, T = tutorial, Esc = back.
// =====================================================================================

public class MainMenu : MonoBehaviour
{
    public static MainMenu Instance { get; private set; }

    [Header("Scene to load")]
    public string simulatorScene = "SampleScene";

    [Header("Live connection used when the source is LIVE")]
    public string host = "127.0.0.1";
    public int port = 8100;

    [Header("Built by the setup menu")]
    public TextMeshPro title;
    public TextMeshPro subtitle;
    public TextMeshPro hint;
    public TextMeshPro sourceInfo;
    public GameObject menuPanel;
    public GameObject tutorialPanel;
    public TextMeshPro tutorialTitle;
    public TextMeshPro tutorialBody;
    public MenuButton startButton, sourceButton, tutorialButton, languageButton, backButton;
    public MenuButton missionControlButton;

    InputAction enterKey, tutorialKey, backKey;
    bool loading;
    MenuButton recordingsButton, settingsButton, quitButton;
    RecordingPicker picker;
    MainMenuSettings settings;

    bool SubPageOpen { get { return (picker != null && picker.IsOpen) || (settings != null && settings.IsOpen); } }

    void Awake()
    {
        Instance = this;
        // Remember the last live host the menu was given, unless one was saved before.
        if (!PlayerPrefs.HasKey("EOSAT_Host")) LaunchSettings.Host = host;
        if (!PlayerPrefs.HasKey("EOSAT_Port")) LaunchSettings.Port = port;

        enterKey = new InputAction("Menu Start", InputActionType.Button, "<Keyboard>/enter");
        tutorialKey = new InputAction("Menu Tutorial", InputActionType.Button, "<Keyboard>/t");
        backKey = new InputAction("Menu Back", InputActionType.Button, "<Keyboard>/escape");
        backKey.AddBinding("<XRController>{LeftHand}/{MenuButton}");
        AddRecordingsButton();
        AddSettingsButton();
        AddQuitButton();
    }

    // SETTINGS and QUIT share the bottom row, half width each: QUIT is a red copy of SETTINGS.
    void AddQuitButton()
    {
        if (settingsButton == null) return;
        GameObject src = settingsButton.gameObject;
        BoxCollider col = src.GetComponent<BoxCollider>();
        float w = col != null ? col.size.x : 2.2f;
        const float gap = 0.08f;
        float half = (w - gap) * 0.5f;
        Vector3 row = src.transform.localPosition;

        bool wasActive = src.activeSelf;
        src.SetActive(false);                                  // the copy's Awake runs after it's placed
        GameObject go = Instantiate(src, src.transform.parent, false);
        src.SetActive(wasActive);
        go.name = "Button quit";
        quitButton = go.GetComponent<MenuButton>();
        quitButton.id = "quit";
        quitButton.baseColor = new Color(0.72f, 0.16f, 0.16f, 1f);
        quitButton.hoverColor = new Color(1f, 0.38f, 0.32f, 1f);
        Narrow(quitButton, half);
        go.transform.localPosition = row + new Vector3((half + gap) * 0.5f, 0f, 0f);
        go.SetActive(wasActive);

        Narrow(settingsButton, half);
        settingsButton.MoveTo(row - new Vector3((half + gap) * 0.5f, 0f, 0f));
    }

    // Make a button `width` wide (collider, box and label), its text shrinking to fit.
    static void Narrow(MenuButton b, float width)
    {
        BoxCollider col = b.GetComponent<BoxCollider>();
        if (col != null) col.size = new Vector3(width, col.size.y, col.size.z);
        if (b.body != null && b.body.transform != b.transform)
        {
            Vector3 s = b.body.transform.localScale;
            b.body.transform.localScale = new Vector3(width, s.y, s.z);
        }
        if (b.label != null)
        {
            Vector2 sd = b.label.rectTransform.sizeDelta;
            b.label.rectTransform.sizeDelta = new Vector2(width * 0.85f, sd.y);
            b.label.enableAutoSizing = true;
            b.label.fontSizeMax = b.label.fontSize;
            b.label.fontSizeMin = b.label.fontSize * 0.4f;
        }
    }

    void Quit()
    {
        if (loading) return;
        loading = true;
        WindowsDefaultMic.Restore();                           // put the PC's microphone back, if voice switched it
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // The LANGUAGE button becomes SETTINGS (language is the first choice on the settings page).
    void AddSettingsButton()
    {
        if (languageButton == null) return;
        settingsButton = languageButton;
        settingsButton.id = "settings";
        settingsButton.gameObject.name = "Button settings";
    }

    // The "+" button just left of DATA SOURCE, made from a copy of that button (so it looks the same).
    void AddRecordingsButton()
    {
        if (sourceButton == null) return;
        GameObject src = sourceButton.gameObject;
        bool wasActive = src.activeSelf;
        src.SetActive(false);                                  // the copy's Awake runs after it's resized
        GameObject go = Instantiate(src, src.transform.parent, false);
        src.SetActive(wasActive);

        go.name = "Button recordings";
        BoxCollider col = go.GetComponent<BoxCollider>();
        float w = col != null ? col.size.x : 2.2f, h = col != null ? col.size.y : 0.3f;
        float side = h;                                        // square
        go.transform.localPosition = src.transform.localPosition + new Vector3(-(w * 0.5f + 0.06f + side * 0.5f), 0f, 0f);
        if (col != null) col.size = new Vector3(side, h, col.size.z);
        recordingsButton = go.GetComponent<MenuButton>();
        recordingsButton.id = "recordings";
        if (recordingsButton.body != null && recordingsButton.body.transform != go.transform)
        {
            Vector3 s = recordingsButton.body.transform.localScale;
            recordingsButton.body.transform.localScale = new Vector3(side, s.y, s.z);
        }
        if (recordingsButton.label != null)
        {
            recordingsButton.label.rectTransform.sizeDelta = new Vector2(side * 0.8f, h * 0.8f);
            recordingsButton.label.text = "+";
        }
        go.SetActive(wasActive);
    }

    void OnEnable()
    {
        enterKey.Enable(); tutorialKey.Enable(); backKey.Enable();
        Loc.Changed += Refresh;
    }

    void OnDisable()
    {
        enterKey.Disable(); tutorialKey.Disable(); backKey.Disable();
        Loc.Changed -= Refresh;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        enterKey.Dispose(); tutorialKey.Dispose(); backKey.Dispose();
    }

    void Start()
    {
        SkinConsole();
        StandOut(hint);
        StandOut(sourceInfo);
        // always one line, shrunk to fit: a second line would drop behind the pedestal
        foreach (TextMeshPro t in new[] { hint, sourceInfo })
            if (t != null)
            {
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true;
                t.fontSizeMin = 0.05f;
                t.overflowMode = TextOverflowModes.Overflow;
            }
        ShowTutorial(false);
        Refresh();
        if (LaunchSettings.StartTourOnIntro)                  // TUTORIAL in the pause menu
        {
            LaunchSettings.StartTourOnIntro = false;
            StartTour();
        }
    }

    // Lean GUI look: the console's box backplates become rounded cards with a glowing outline.
    void SkinConsole()
    {
        if (!LeanSkin.Available) return;
        Color fill = new Color(0.03f, 0.06f, 0.11f, 0.94f), edge = new Color(0.3f, 0.85f, 1f, 0.95f);
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Backplate")
            {
                bool console = hint != null && r.transform.parent == hint.transform.parent;
                if (console && LeanSkin.SciFi)
                    LeanSkin.ReplaceBackplate(r, fill, edge, 0.09f, ConsoleArea(r));   // sci-fi panel big enough for everything on it
                else
                    LeanSkin.ReplaceBackplate(r, fill, edge, 0.09f, console);         // the tutorial page keeps the rounded box
            }
            else if (r.name == "Glow Strip") r.enabled = false;           // the outline glows instead
        }
    }

    // The main console's panel: the backplate grown to take in every button on it (the "+" sticks out on
    // the left), the controls hint above the buttons and the recording line below them, with a margin.
    Rect ConsoleArea(Renderer backplate)
    {
        const float margin = 0.1f;
        Transform panel = backplate.transform.parent;
        Rect a = LeanSkin.BackplateArea(backplate);
        float xMin = a.xMin, xMax = a.xMax, yMin = a.yMin, yMax = a.yMax;
        foreach (MenuButton b in panel.GetComponentsInChildren<MenuButton>(true))
        {
            if (b.transform.parent != panel) continue;
            BoxCollider col = b.GetComponent<BoxCollider>();
            if (col == null) continue;
            Vector3 c = b.transform.localPosition + Vector3.Scale(b.transform.localScale, col.center);
            Vector3 ext = Vector3.Scale(b.transform.localScale, col.size) * 0.5f;
            xMin = Mathf.Min(xMin, c.x - ext.x - margin); xMax = Mathf.Max(xMax, c.x + ext.x + margin);
            yMin = Mathf.Min(yMin, c.y - ext.y - margin); yMax = Mathf.Max(yMax, c.y + ext.y + margin);
        }
        foreach (TextMeshPro t in new[] { hint, sourceInfo })
        {
            if (t == null || t.transform.parent != panel) continue;
            float y = t.transform.localPosition.y, h = t.rectTransform.sizeDelta.y * 0.5f;
            yMin = Mathf.Min(yMin, y - h - margin * 0.5f); yMax = Mathf.Max(yMax, y + h + margin * 0.5f);
        }
        // a symmetric panel, and the one-line texts kept inside it (they shrink to fit their width)
        float half = Mathf.Max(Mathf.Abs(xMin), Mathf.Abs(xMax));
        foreach (TextMeshPro t in new[] { hint, sourceInfo })
            if (t != null && t.transform.parent == panel)
                t.rectTransform.sizeDelta = new Vector2(Mathf.Min(t.rectTransform.sizeDelta.x, 2f * half - 2f * margin), t.rectTransform.sizeDelta.y);
        return new Rect(-half, yMin, 2f * half, yMax - yMin);
    }

    void Update()
    {
        if (TutorialController.Instance != null) return;     // the tour has the controls
        if (enterKey.WasPressedThisFrame() && !TutorialOpen && !SubPageOpen) OnButton("start");
        if (tutorialKey.WasPressedThisFrame()) StartTour();
        if (backKey.WasPressedThisFrame() && picker != null && picker.IsOpen) picker.Close();
        else if (backKey.WasPressedThisFrame() && settings != null && settings.IsOpen) settings.Close();
        else if (backKey.WasPressedThisFrame() && TutorialOpen) ShowTutorial(false);
    }

    bool TutorialOpen { get { return tutorialPanel != null && tutorialPanel.activeSelf; } }

    public void OnButton(string id)
    {
        switch (id)
        {
            case "start": StartSimulator(); break;
            case "missioncontrol": StartMissionControl(); break;
            case "source":
                LaunchSettings.Source = LaunchSettings.Source == LaunchSettings.DataSource.LiveTcp
                    ? LaunchSettings.DataSource.RecordedFile
                    : LaunchSettings.DataSource.LiveTcp;
                Refresh();
                break;
            case "tutorial": StartTour(); break;
            case "recordings":
                if (picker == null && menuPanel != null) picker = RecordingPicker.Create(this, menuPanel);
                if (picker != null) picker.Open();
                break;
            case "settings":
                if (settings == null && menuPanel != null) settings = MainMenuSettings.Create(this, menuPanel);
                if (settings != null) settings.Open();
                break;
            case "back": ShowTutorial(false); break;
            case "quit": Quit(); break;
            case "language": Loc.Toggle(); break;   // Refresh runs from Loc.Changed
        }
    }

    void ShowTutorial(bool on)
    {
        if (tutorialPanel != null) tutorialPanel.SetActive(on);
        if (menuPanel != null) menuPanel.SetActive(!on);
    }

    // The guided tour runs here on the platform, with the simulator on a big screen (TutorialController).
    void StartTour()
    {
        if (loading || TutorialController.Instance != null) return;
        if (picker != null && picker.IsOpen) picker.Close();
        if (settings != null && settings.IsOpen) settings.Close();
        ShowTutorial(false);
        TutorialController.Begin(this);
    }

    void StartSimulator()
    {
        if (loading) return;
        loading = true;
        LaunchSettings.TutorialMode = false;
        LaunchSettings.MarkChosen();
        if (startButton != null && startButton.label != null) startButton.label.text = Loc.T("menu_loading");
        SceneManager.LoadSceneAsync(simulatorScene);
    }

    void StartMissionControl()
    {
        if (loading) return;
        if (!Application.CanStreamedLevelBeLoaded(LaunchSettings.MissionControlScene))
        {
            Debug.LogWarning("MainMenu: the MissionControl scene is not in the build settings " +
                             "(Tools > EOSAT-1 > Build Mission Control Scene adds it).");
            return;
        }
        loading = true;
        LaunchSettings.TutorialMode = false;
        LaunchSettings.MarkChosen();
        if (missionControlButton != null && missionControlButton.label != null) missionControlButton.label.text = Loc.T("menu_loading");
        SceneManager.LoadSceneAsync(LaunchSettings.MissionControlScene);
    }

    public void Refresh()
    {
        bool live = LaunchSettings.Source == LaunchSettings.DataSource.LiveTcp;
        Set(title, Loc.T("menu_title"));
        Set(subtitle, Loc.T("menu_subtitle"));
        Set(hint, Loc.T("menu_hint"));
        SetLabel(startButton, Loc.T("menu_start"));
        SetLabel(sourceButton, live ? Loc.F("menu_source_live", LaunchSettings.Host + ":" + LaunchSettings.Port)
                                    : Loc.T("menu_source_file"));
        SetLabel(tutorialButton, Loc.T("menu_tutorial"));
        SetLabel(settingsButton, Loc.T("pause_settings"));
        SetLabel(quitButton, Loc.T("menu_quit"));
        SetLabel(missionControlButton, Loc.T("menu_missioncontrol"));
        SetLabel(backButton, Loc.T("menu_back"));
        Set(sourceInfo, live ? Loc.T("menu_source_live_info") : ChosenRecording());   // one line: it must fit above the pedestal
        SetLabel(recordingsButton, "+");
        Set(tutorialTitle, Loc.T("tut_title"));
        Set(tutorialBody, Loc.T("tut_body"));
    }

    static string ChosenRecording()
    {
        string path = LaunchSettings.RecordingPath;
        if (path != RecordingLibrary.BuiltInPath)
            foreach (RecordingLibrary.Entry en in RecordingLibrary.All())
                if (en.path == path)
                    return Loc.F("rec_playing", RecordingLibrary.Title(en) + "  ·  " + RecordingLibrary.When(en));
        return Loc.F("rec_playing", Loc.T("rec_builtin"));
    }

    /// <summary>Bright yellow with a dark outline, readable over the Earth and the stars.</summary>
    public static void StandOut(TMP_Text t)
    {
        if (t == null) return;
        t.color = new Color(1f, 0.86f, 0.25f, 1f);
        t.fontStyle |= FontStyles.Bold;
        t.outlineWidth = 0.22f;
        t.outlineColor = new Color32(0, 0, 0, 230);
    }

    static void Set(TextMeshPro t, string s) { if (t != null) t.text = s; }
    static void SetLabel(MenuButton b, string s) { if (b != null && b.label != null) b.label.text = s; }
}
