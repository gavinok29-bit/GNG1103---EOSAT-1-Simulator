using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// =====================================================================================
//  PlaybackController — keys and Quest buttons for time control and breakpoints.
//  All the time controls are on the right controller, so one hand runs the playback.
//
//                              Quest controllers               Keyboard
//    pause / play              A (right)                       Space
//                              (A presses the MISSION CONTROL button instead while pointing at it)
//    slower / faster           right stick flick left / right  - / = or + (also numpad)
//    previous / next event     right stick flick down / up     P or Page Up / N or Page Down
//    skip back / forward 60 s  left trigger / right trigger    Left arrow / Right arrow
//                              (not while that hand points at an info panel or the MISSION CONTROL
//                              button: then the trigger grabs / presses that instead)
//    restart                   -                               R (Home)
//  Pause menu (resume, settings, keybinds, back to the intro screen): left menu button (≡) / Esc,
//  handled by PauseMenu, which also turns this component off while it is open.
//  introScene below is the scene PauseMenu's MAIN MENU button loads.
//
//  Speed, skips and events work when VRLinkClient plays a file (Source = NdjsonFile).
//  With live TCP data the simulator owns time, so they only show a message.
//  Put this on the same object as VRLinkClient (the setup menu does that).
// =====================================================================================

public class PlaybackController : MonoBehaviour
{
    public VRLinkClient link;
    public string introScene = "StartingScreen";
    [Range(0.3f, 0.95f)] public float flickThreshold = 0.7f;

    InputAction pause, faster, slower, skipFwd, skipBack, nextEv, prevEv, restart, flickStick;
    bool flickArmed = true;

    void Awake()
    {
        if (link == null) link = GetComponent<VRLinkClient>();

        pause = Button("Pause", "<Keyboard>/space", "<XRController>{RightHand}/{PrimaryButton}");   // A
        faster = Button("Faster", "<Keyboard>/equals", "<Keyboard>/numpadPlus");
        slower = Button("Slower", "<Keyboard>/minus", "<Keyboard>/numpadMinus");
        skipFwd = Button("Skip Forward", "<Keyboard>/rightArrow", "<XRController>{RightHand}/{TriggerButton}");
        skipBack = Button("Skip Back", "<Keyboard>/leftArrow", "<XRController>{LeftHand}/{TriggerButton}");
        nextEv = Button("Next Event", "<Keyboard>/n", "<Keyboard>/pageDown");
        prevEv = Button("Previous Event", "<Keyboard>/p", "<Keyboard>/pageUp");
        restart = Button("Restart", "<Keyboard>/r", "<Keyboard>/home");

        // Right stick: left / right = slower / faster, down / up = previous / next event.
        flickStick = new InputAction("Speed Flick", InputActionType.Value, expectedControlType: "Vector2");
        flickStick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
    }

    static bool FromController(InputAction a)
    {
        InputControl c = a.activeControl;
        return c != null && c.device is UnityEngine.InputSystem.XR.XRController;
    }

    static InputAction Button(string name, params string[] bindings)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string b in bindings) a.AddBinding(b);
        return a;
    }

    InputAction[] All { get { return new[] { pause, faster, slower, skipFwd, skipBack, nextEv, prevEv, restart, flickStick }; } }

    void OnEnable() { foreach (var a in All) a.Enable(); }
    void OnDisable() { foreach (var a in All) a.Disable(); }
    void OnDestroy() { foreach (var a in All) a.Dispose(); }

    // A is "accept": while the right controller points at something A can press (the MISSION CONTROL
    // button on the satellite, or the camera wheel is open), it presses that instead of pausing.
    static bool ATaken(InputAction a)
    {
        if (!FromController(a)) return false;
        if (LaunchSettings.MissionControlMode) return true;   // mission control has its own buttons
        if (MissionControlButton.HandOnButton(true)) return true;
        if (CameraWheel.IsOpen) return true;
        return false;
    }

    // A trigger only skips when that hand isn't pointing at something the trigger acts on.
    static bool TriggerTaken(InputAction a, bool right)
    {
        if (!FromController(a)) return false;
        if (LaunchSettings.MissionControlMode) return true;          // the room's buttons
        if (SatelliteInfoPanel.HandOnPanel(right)) return true;      // grabs the panel
        if (MissionControlButton.HandOnButton(right)) return true;   // presses the button
        if (CameraWheel.IsOpen) return true;
        return false;
    }

    void Update()
    {
        if (link == null) return;

        if (pause.WasPressedThisFrame() && !ATaken(pause)) link.TogglePause();
        if (faster.WasPressedThisFrame()) link.Faster();
        if (slower.WasPressedThisFrame()) link.Slower();
        if (skipFwd.WasPressedThisFrame() && !TriggerTaken(skipFwd, true)) link.SkipForward();
        if (skipBack.WasPressedThisFrame() && !TriggerTaken(skipBack, false)) link.SkipBack();
        if (nextEv.WasPressedThisFrame()) link.NextEvent();
        if (prevEv.WasPressedThisFrame()) link.PreviousEvent();
        if (restart.WasPressedThisFrame()) link.Restart();

        // Right stick flicks. One step per flick: let the stick come back to the middle to go again.
        Vector2 s = flickStick.ReadValue<Vector2>();
        if (CameraWheel.IsOpen || LaunchSettings.MissionControlMode) s = Vector2.zero;
        float big = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
        if (flickArmed && big > flickThreshold)
        {
            flickArmed = false;
            if (Mathf.Abs(s.x) >= Mathf.Abs(s.y))
            {
                if (s.x > 0) link.Faster(); else link.Slower();
            }
            else
            {
                if (s.y > 0) link.NextEvent(); else link.PreviousEvent();
            }
        }
        else if (!flickArmed && big < 0.3f)
        {
            flickArmed = true;
        }
    }
}
