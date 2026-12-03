using UnityEngine;

// =====================================================================================
//  UiTheme — the art and sounds every menu, panel and card in the project is drawn with:
//    * panels: the SCI FI UI Elements frame (Assets/SCI FI UI Elements, Panel-1)
//    * buttons: the Layer Lab GUI-BasicButtonPack square buttons (Assets/Layer Lab)
//    * the rest from the Lean GUI asset (Assets/Plugins/CW/LeanGUI): pill shapes, the drop shadow,
//      the alert icon and the click sounds (and the fallback look if either pack is missing).
//
//  Lives at Assets/EOSAT/Resources/UiTheme.asset so the code can load it at runtime.
//  Tools > EOSAT-1 > Create UI Theme (Lean GUI) makes it and fills it in; swap any sprite
//  or sound there to restyle everything at once. If it's missing, the UI falls back to
//  plain square shapes. LeanSkin does the drawing.
// =====================================================================================

[CreateAssetMenu(menuName = "EOSAT-1/UI Theme", fileName = "UiTheme")]
public class UiTheme : ScriptableObject
{
    public const string ResourceName = "UiTheme";

    [Header("Lean GUI sprites (9-sliced)")]
    public Sprite panel;            // Round10: filled rounded rectangle
    public Sprite outline;          // Round10_Thickness5: rounded border only
    public Sprite shadow;           // Round10_Blur10: soft shadow
    public Sprite pill;             // Round50: fully rounded (pills and circles)
    public Sprite pillOutline;      // Round50_Thickness5
    public Sprite alert;            // AlertA: warning triangle

    [Header("Lean GUI sounds")]
    public AudioClip click;
    public AudioClip back;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("Ambience (AmbientSound plays these on a loop)")]
    [Tooltip("The background hum everywhere: the 3D Scifi Kit's Ambiant_Loop.")]
    public AudioClip ambience;
    [Range(0f, 1f)] public float ambienceVolume = 0.3f;
    [Tooltip("Layered on top in the mission control room: the kit's Computer_loop.")]
    public AudioClip roomAmbience;
    [Range(0f, 1f)] public float roomAmbienceVolume = 0.15f;

    [Header("Colours")]
    public Color panelColor = new Color(0.03f, 0.06f, 0.11f, 0.92f);
    public Color outlineColor = new Color(0.30f, 0.70f, 1.00f, 0.9f);
    public Color shadowColor = new Color(0f, 0f, 0f, 0.55f);

    [Header("Panels: SCI FI UI Elements")]
    [Tooltip("Every panel (info panels, pause menu, tutorial, recordings, tumble warning, intro console) is a solid " +
             "dark fill inside this frame, which takes the panel's accent colour. Empty = the Lean GUI rounded look.")]
    public Sprite sciFiFrame;               // Panel-1: frame with a header tab, open in the middle (every panel)
    [Tooltip("The cut-corner panel, used for the GROUND TRACK panel: its outline (the pack's Panel-4, sliced).")]
    public Sprite sciFiCutFrame;            // EOSAT/UI/SciFiFrame
    [Tooltip("The cut-corner panel's shape, solid, drawn in the panel colour under its outline.")]
    public Sprite sciFiCutFill;             // EOSAT/UI/SciFiFill: Panel-5's shape, made solid so text reads over space
    [Tooltip("The bracket frame behind small labels (mission control's titles and hints): the pack's Button-1.")]
    public Sprite labelFrame;               // Button-1
    public bool useSciFiPanels = true;

    [Header("Buttons: Layer Lab GUI-BasicButtonPack (square)")]
    [Tooltip("Every button uses the sprite whose colour is closest to the button's own colour (and to its hover colour " +
             "while pointed at). Empty = the Lean GUI rounded look.")]
    public ButtonSkin[] buttons = new ButtonSkin[0];
    public bool useButtonPack = true;

    [System.Serializable]
    public class ButtonSkin
    {
        public string name;
        public Sprite sprite;
        public Color color = Color.white;   // the sprite's main colour, used to pick it
    }

    static UiTheme cached;
    static bool looked;

    /// <summary>The theme, or null if Assets/EOSAT/Resources/UiTheme.asset doesn't exist.</summary>
    public static UiTheme Get()
    {
        if (!looked || cached == null)
        {
            looked = true;
            cached = Resources.Load<UiTheme>(ResourceName);
        }
        return cached;
    }
}
