using UnityEngine;
using UnityEngine.SceneManagement;

// =====================================================================================
//  SatelliteModel — puts the real EOSAT-1 model (EOSAT1-Assembly-FIXED prefab) on the
//  satellite in place of the placeholder cube, and moves its parts with the data:
//
//    * the two solar panels fold out as wing_py / wing_my go from STOWED (0 %) to DEPLOYED (100 %)
//    * the antenna swings out when the antenna deploys (and only part-way if it is JAMMED)
//
//  The panels and antenna turn on their hinge pins with the prefab's HingeDeployer components
//  (L_Panel Pivot, R_Panel Pivot, Antenna Pivot); this script only sets how far open each one is.
//
//  Nothing needs setting up: it adds itself to VRLinkClient's satellite when the scene loads and
//  loads the prefab from Assets/EOSAT/Resources. To change the settings, add this component to the
//  Satellite object yourself; then the automatic one is skipped and yours is used.
//
//  Axes: the model's long axis (camera end) is lined up with body +Z (the imager, toward the Earth
//  when nadir pointing) and its panel sides with body ±Y, the same frame as the simulator data.
// =====================================================================================

[DefaultExecutionOrder(60)]   // after VRLinkClient (50) has read this frame's data
public class SatelliteModel : MonoBehaviour
{
    public const string PrefabResource = "EOSAT1-Assembly-FIXED";

    [Header("Model")]
    public GameObject prefab;                         // empty = load from Resources
    public float bodyLength = 1.2f;                   // scene units along the long axis (the old cube was 1)
    [Tooltip("Where the model's own +Z (long axis, camera end) points in the satellite's local frame.")]
    public Vector3 modelForward = Vector3.up;         // satellite local +Y = body +Z (imager)
    [Tooltip("Where the model's own +Y points in the satellite's local frame.")]
    public Vector3 modelUp = Vector3.right;           // satellite local +X = body +X
    public bool hidePlaceholder = true;               // hide the cube's renderer (its collider stays)

    [Header("Moving parts (found by name in the prefab)")]
    public string plusYPanel = "R_Panel Pivot";       // body +Y solar wing
    public string minusYPanel = "L_Panel Pivot";      // body -Y solar wing
    public string antennaPivot = "Antenna Pivot";
    public bool swapPanels = false;                   // tick if the wings open the wrong way round

    [Header("Motion")]
    public float panelSecondsFullTravel = 1.0f;       // smooths the jumps between data frames
    public float antennaSecondsFullTravel = 1.5f;     // the data says stowed/deployed; this animates it
    [Range(0f, 1f)] public float jammedAntennaOpen = 0.3f;   // a JAMMED antenna stops part-way

    public Transform Model { get; private set; }

    VRLinkClient link;
    HingeDeployer wingPY, wingMY, antenna;
    float shownPY, shownMY, shownAnt;
    bool snapped;

    // ---------------------------------------------------------------------------------
    //  Automatic install
    // ---------------------------------------------------------------------------------

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => Install();
        Install();
    }

    static void Install()
    {
        foreach (VRLinkClient l in FindObjectsByType<VRLinkClient>(FindObjectsSortMode.None))
            if (l.satellite != null && l.satellite.GetComponent<SatelliteModel>() == null)
                l.satellite.gameObject.AddComponent<SatelliteModel>().link = l;
    }

    // ---------------------------------------------------------------------------------

    void Start()
    {
        if (link == null) link = FindAnyObjectByType<VRLinkClient>();
        if (prefab == null) prefab = Resources.Load<GameObject>(PrefabResource);
        if (prefab == null)
        {
            Debug.LogWarning("SatelliteModel: prefab '" + PrefabResource + "' not found in a Resources folder; keeping the cube.");
            enabled = false;
            return;
        }

        var holder = new GameObject("EOSAT-1 Model").transform;
        holder.SetParent(transform, false);
        Transform m = Instantiate(prefab, holder, false).transform;
        m.name = prefab.name;
        Fit(m);
        Model = holder;

        wingPY = FindHinge(m, swapPanels ? minusYPanel : plusYPanel);
        wingMY = FindHinge(m, swapPanels ? plusYPanel : minusYPanel);
        antenna = FindHinge(m, antennaPivot);

        // Hide the placeholder cube and tell the camera rig which renderers to hide in the onboard view.
        Renderer old = GetComponent<Renderer>();
        if (hidePlaceholder && old != null) old.enabled = false;
        foreach (Collider c in holder.GetComponentsInChildren<Collider>(true)) c.enabled = false;   // the cube's collider is enough
        VRViewRig rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        if (rig != null) rig.SetSatelliteRenderers(holder, hidePlaceholder ? old : null);
    }

    // Turn the model onto the satellite's axes, scale it to bodyLength and centre the body on the satellite.
    void Fit(Transform m)
    {
        m.localRotation = Quaternion.LookRotation(modelForward, modelUp);
        var mf = m.GetComponent<MeshFilter>();
        Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : LocalBounds(m);
        float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        float scale = longest > 1e-6f ? bodyLength / longest : 1f;
        m.localScale = Vector3.one * scale;
        m.localPosition = -(m.localRotation * (b.center * scale));
    }

    static Bounds LocalBounds(Transform m)
    {
        var b = new Bounds();
        bool any = false;
        foreach (MeshFilter f in m.GetComponentsInChildren<MeshFilter>())
        {
            if (f.sharedMesh == null) continue;
            Bounds fb = f.sharedMesh.bounds;
            Vector3 c = m.InverseTransformPoint(f.transform.TransformPoint(fb.center));
            var nb = new Bounds(c, fb.size);
            if (!any) { b = nb; any = true; } else b.Encapsulate(nb);
        }
        return b;
    }

    static HingeDeployer FindHinge(Transform root, string name)
    {
        foreach (HingeDeployer h in root.GetComponentsInChildren<HingeDeployer>(true))
            if (h.name == name) return h;
        Debug.LogWarning("SatelliteModel: no HingeDeployer called '" + name + "' in the model; that part won't move.");
        return null;
    }

    void Update()
    {
        VRState f = link != null ? link.LatestFrame : null;
        if (f == null || f.deploy == null) return;

        float py = f.deploy.wing_py != null ? Mathf.Clamp01(f.deploy.wing_py.fraction) : 1f;
        float my = f.deploy.wing_my != null ? Mathf.Clamp01(f.deploy.wing_my.fraction) : 1f;
        float ant = 0f;
        if (f.deploy.antenna != null)
            ant = f.deploy.antenna.deployed ? 1f : f.deploy.antenna.state == "JAMMED" ? jammedAntennaOpen : 0f;

        if (!snapped)
        {
            shownPY = py; shownMY = my; shownAnt = ant;   // first frame: no swinging in from the default pose
            snapped = true;
        }
        float dt = Time.unscaledDeltaTime;
        shownPY = Mathf.MoveTowards(shownPY, py, dt / Mathf.Max(0.01f, panelSecondsFullTravel));
        shownMY = Mathf.MoveTowards(shownMY, my, dt / Mathf.Max(0.01f, panelSecondsFullTravel));
        shownAnt = Mathf.MoveTowards(shownAnt, ant, dt / Mathf.Max(0.01f, antennaSecondsFullTravel));

        if (wingPY != null) wingPY.deployPercent = shownPY;
        if (wingMY != null) wingMY.deployPercent = shownMY;
        if (antenna != null) antenna.deployPercent = shownAnt;
    }
}
