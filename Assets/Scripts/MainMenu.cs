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
//    TUTORIAL    starts the guided tour (TutorialController) in the simulator scene
//    LANGUAGE    English <-> Français (everything, including the simulator scene)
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
    MenuButton recordingsButton;
    RecordingPicker picker;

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
    }

    // Lean GUI look: the console's box backplates become rounded cards with a glowing outline.
    void SkinConsole()
    {
        if (!LeanSkin.Available) return;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Backplate") LeanSkin.ReplaceBackplate(r, new Color(0.03f, 0.06f, 0.11f, 0.94f), new Color(0.3f, 0.85f, 1f, 0.95f), 0.09f);
            else if (r.name == "Glow Strip") r.enabled = false;           // the outline glows instead
        }
    }

    void Update()
    {
        if (enterKey.WasPressedThisFrame() && !TutorialOpen && !(picker != null && picker.IsOpen)) OnButton("start");
        if (tutorialKey.WasPressedThisFrame()) StartTour();
        if (backKey.WasPressedThisFrame() && picker != null && picker.IsOpen) picker.Close();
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
            case "back": ShowTutorial(false); break;
            case "language": Loc.Toggle(); break;   // Refresh runs from Loc.Changed
        }
    }

    void ShowTutorial(bool on)
    {
        if (tutorialPanel != null) tutorialPanel.SetActive(on);
        if (menuPanel != null) menuPanel.SetActive(!on);
    }

    // The guided tour runs in the simulator scene with the recording paused (TutorialController).
    void StartTour()
    {
        if (loading) return;
        loading = true;
        LaunchSettings.TutorialMode = true;
        LaunchSettings.MarkChosen();
        if (tutorialButton != null && tutorialButton.label != null) tutorialButton.label.text = Loc.T("menu_loading");
        SceneManager.LoadSceneAsync(simulatorScene);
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
        SetLabel(missionControlButton, Loc.T("menu_missioncontrol"));
        SetLabel(languageButton, Loc.T("menu_language"));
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
