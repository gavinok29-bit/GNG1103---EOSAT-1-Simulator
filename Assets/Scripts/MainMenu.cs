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
        if (enterKey.WasPressedThisFrame() && !TutorialOpen) OnButton("start");
        if (tutorialKey.WasPressedThisFrame()) StartTour();
        if (backKey.WasPressedThisFrame() && TutorialOpen) ShowTutorial(false);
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

    void Refresh()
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
        Set(sourceInfo, live ? Loc.T("menu_source_live_info") : Loc.T("menu_source_file_info"));
        Set(tutorialTitle, Loc.T("tut_title"));
        Set(tutorialBody, Loc.T("tut_body"));
    }

    static void Set(TextMeshPro t, string s) { if (t != null) t.text = s; }
    static void SetLabel(MenuButton b, string s) { if (b != null && b.label != null) b.label.text = s; }
}
