using UnityEngine;

// Which camera floating text (info panels, SUN / EARTH labels) should turn to face.
// Normally the headset camera; the tutorial points it at its "screenshot" camera instead.
public static class ViewFocus
{
    public static Camera Override;

    public static Camera Get(VRViewRig rig)
    {
        if (Override != null) return Override;
        if (rig != null && rig.ActiveCamera != null) return rig.ActiveCamera;
        if (VRViewRig.Instance != null && VRViewRig.Instance.ActiveCamera != null) return VRViewRig.Instance.ActiveCamera;
        return Camera.main;
    }
}
