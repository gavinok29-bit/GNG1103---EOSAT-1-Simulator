using UnityEngine;

/// <summary>Runs after the info panels have turned this frame, and points the panel monitors' cameras at them.</summary>
[DefaultExecutionOrder(130)]
public class MissionControlPanels : MonoBehaviour
{
    MissionControl mc;
    void Awake() { mc = GetComponent<MissionControl>(); }
    void LateUpdate() { if (mc != null) mc.PlacePanelCameras(); }
}
