using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// =====================================================================================
//  PlaybackController — keys and Quest buttons for time control and breakpoints.
//
//                              Quest controllers               Keyboard
//    pause / play              Y (left)                        Space
//    faster / slower           right trigger / left trigger    = or + / - (also numpad)
//    skip forward / back 60 s  right grip / left grip          Right arrow / Left arrow
//                              (not while pointing at an info panel: then the grip grabs it)
//    next / previous event     left stick flick right / left   N or Page Down / P or Page Up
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

        pause = Button("Pause", "<Keyboard>/space", "<XRController>{LeftHand}/{SecondaryButton}");
        faster = Button("Faster", "<Keyboard>/equals", "<Keyboard>/numpadPlus", "<XRController>{RightHand}/{TriggerButton}");
        slower = Button("Slower", "<Keyboard>/minus", "<Keyboard>/numpadMinus", "<XRController>{LeftHand}/{TriggerButton}");
        skipFwd = Button("Skip Forward", "<Keyboard>/rightArrow", "<XRController>{RightHand}/{GripButton}");
        skipBack = Button("Skip Back", "<Keyboard>/leftArrow", "<XRController>{LeftHand}/{GripButton}");
        nextEv = Button("Next Event", "<Keyboard>/n", "<Keyboard>/pageDown");
        prevEv = Button("Previous Event", "<Keyboard>/p", "<Keyboard>/pageUp");
        restart = Button("Restart", "<Keyboard>/r", "<Keyboard>/home");

        flickStick = new InputAction("Event Flick", InputActionType.Value, expectedControlType: "Vector2");
        flickStick.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
    }

    // A grip pressed while that controller points at an info panel grabs the panel
    // (SatelliteInfoPanel) instead of skipping time.
    static bool GripOnPanel(InputAction a, bool right)
    {
        return FromController(a) && SatelliteInfoPanel.HandOnPanel(right);
    }

    // A trigger pressed while that controller points at the satellite's MISSION CONTROL button
    // presses the button instead; in mission control the triggers click the room's buttons.
    static bool TriggerTaken(InputAction a, bool right)
    {
        if (!FromController(a)) return false;
        return LaunchSettings.MissionControlMode || MissionControlButton.HandOnButton(right);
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

    void Update()
    {
        if (link == null) return;

        if (pause.WasPressedThisFrame() && !(LaunchSettings.MissionControlMode && FromController(pause))) link.TogglePause();
        if (faster.WasPressedThisFrame() && !TriggerTaken(faster, true)) link.Faster();
        if (slower.WasPressedThisFrame() && !TriggerTaken(slower, false)) link.Slower();
        if (skipFwd.WasPressedThisFrame() && !LaunchSettings.MissionControlMode && !GripOnPanel(skipFwd, true)) link.SkipForward();
        if (skipBack.WasPressedThisFrame() && !LaunchSettings.MissionControlMode && !GripOnPanel(skipBack, false)) link.SkipBack();
        if (nextEv.WasPressedThisFrame()) link.NextEvent();
        if (prevEv.WasPressedThisFrame()) link.PreviousEvent();
        if (restart.WasPressedThisFrame()) link.Restart();

        // Left stick flick left / right = previous / next event. Up / down stays zoom (VRViewRig).
        Vector2 s = flickStick.ReadValue<Vector2>();
        if (flickArmed && Mathf.Abs(s.x) > flickThreshold && Mathf.Abs(s.x) > Mathf.Abs(s.y))
        {
            flickArmed = false;
            if (s.x > 0) link.NextEvent(); else link.PreviousEvent();
        }
        else if (!flickArmed && Mathf.Abs(s.x) < 0.3f)
        {
            flickArmed = true;
        }
    }
}
