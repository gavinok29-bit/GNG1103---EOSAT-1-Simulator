using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// =====================================================================================
//  StartPrompt — "press A to start" when the simulator opens.
//
//  A recorded mission waits, paused, with a card in front of you: press A on the right
//  controller (or Space) to start it. That's the normal pause / play button (PlaybackController),
//  so the card goes as soon as the recording plays. Live data can't be paused: the card just
//  waits for A or Space before it goes.
//
//  Not in the guided tour (it teaches this itself), not inside the mission control room (its
//  desk has the buttons), and not while the feature video is being recorded.
//  Nothing needs setting up: it creates itself when the simulator scene loads.
// =====================================================================================

[DefaultExecutionOrder(125)]   // after VRViewRig has placed the camera this frame
public class StartPrompt : MonoBehaviour
{
    public static StartPrompt Instance { get; private set; }
    public static bool IsOpen { get { return Instance != null && Instance.open; } }

    public float distance = 1.6f;
    public float drop = 0.1f;
    public float followSpeed = 8f;
    public Color frameColor = new Color(0.3f, 0.85f, 1f, 0.95f);
    public Color cardColor = new Color(0.03f, 0.06f, 0.11f, 0.95f);
    public Color titleColor = new Color(1f, 0.82f, 0.2f, 1f);

    VRLinkClient link;
    VRViewRig rig;
    Transform card;
    TextMeshPro title, body;
    InputAction go;
    bool open, live;

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => TryCreate();
        TryCreate();
    }

    static void TryCreate()
    {
        if (Instance != null || LaunchSettings.TutorialMode || LaunchSettings.MissionControlMode || FeatureVideoDirector.Running) return;
        var l = FindAnyObjectByType<VRLinkClient>();
        if (l == null) return;
        new GameObject("Start Prompt").AddComponent<StartPrompt>().link = l;
    }

    void Awake()
    {
        Instance = this;
        go = new InputAction("Start Prompt Go", InputActionType.Button);
        go.AddBinding("<Keyboard>/space");
        go.AddBinding("<XRController>{RightHand}/{PrimaryButton}");   // A
        go.Enable();
    }

    void OnEnable() { Loc.Changed += RefreshText; }
    void OnDisable() { Loc.Changed -= RefreshText; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        go.Dispose();
        if (card != null) Destroy(card.gameObject);
    }

    IEnumerator Start()
    {
        // the recording (or the first live frame) takes a moment to load
        float wait = 0f;
        while (link != null && !link.IsFilePlayback && link.LatestFrame == null && wait < 6f)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        if (link == null || LaunchSettings.MissionControlMode) { Destroy(gameObject); yield break; }
        rig = VRViewRig.Instance != null ? VRViewRig.Instance : FindAnyObjectByType<VRViewRig>();
        live = !link.IsFilePlayback;
        if (!live) link.SetPaused(true);
        Build();
        open = true;
        RefreshText();
        Place(true);
    }

    void Update()
    {
        if (!open) return;
        bool menuOpen = PauseMenu.Instance != null && PauseMenu.Instance.IsOpen;
        if (card.gameObject.activeSelf == menuOpen) card.gameObject.SetActive(!menuOpen);
        if (menuOpen) return;
        if (live ? go.WasPressedThisFrame() : !link.IsPaused) Close();   // A / Space plays the recording (PlaybackController)
    }

    void Close()
    {
        open = false;
        if (card != null) card.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (open) Place(false);
    }

    Camera ViewCamera()
    {
        if (rig != null && rig.viewCamera != null) return rig.viewCamera;
        return Camera.main;
    }

    // In front of your eyes, a little below eye level, catching up smoothly as you look around.
    void Place(bool instant)
    {
        Camera cam = ViewCamera();
        if (cam == null || card == null) return;
        Transform head = cam.transform;
        Vector3 pos = head.position + head.forward * distance - head.up * drop;
        Quaternion rot = Quaternion.LookRotation(head.forward, head.up);
        if (instant) { card.SetPositionAndRotation(pos, rot); return; }
        float k = 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime);
        card.SetPositionAndRotation(Vector3.Lerp(card.position, pos, k), Quaternion.Slerp(card.rotation, rot, k));
    }

    void Build()
    {
        card = new GameObject("Start Prompt Card").transform;
        Camera cam = ViewCamera();
        card.gameObject.layer = cam != null ? cam.gameObject.layer : 0;
        Vector2 size = new Vector2(1.15f, 0.42f);
        if (LeanSkin.Available)
            LeanSkin.Card(card, "Card", new Vector3(0f, 0f, 0.01f), size, cardColor, frameColor, 0.04f, true, 39);
        title = Text("Title", new Vector3(0f, 0.09f, 0f), new Vector2(1.0f, 0.12f), 1.6f);
        title.color = titleColor;
        title.fontStyle = FontStyles.Bold;
        body = Text("Body", new Vector3(0f, -0.07f, 0f), new Vector2(1.0f, 0.16f), 0.9f);
        body.color = Color.white;
        body.textWrappingMode = TextWrappingModes.Normal;
    }

    TextMeshPro Text(string name, Vector3 pos, Vector2 size, float maxFont)
    {
        var g = new GameObject(name);
        g.layer = card.gameObject.layer;
        g.transform.SetParent(card, false);
        g.transform.localPosition = pos;
        var t = g.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = maxFont;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.sortingOrder = 40;                  // over the card
        return t;
    }

    void RefreshText()
    {
        if (title == null) return;
        title.text = Loc.T("start_title");
        body.text = Loc.T(live ? "start_live" : "start_file");
    }
}
