using UnityEngine;

// =====================================================================================
//  UiTheme — the art and sounds every menu, panel and card in the project is drawn with,
//  taken from the Lean GUI asset (Assets/Plugins/CW/LeanGUI): rounded 9-slice panels,
//  rounded outlines, a soft drop shadow, a pill shape, the alert icon and the click sounds.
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
    [Range(0f, 1f)] public float volume = 0.5f;

    [Header("Colours")]
    public Color panelColor = new Color(0.03f, 0.06f, 0.11f, 0.92f);
    public Color outlineColor = new Color(0.30f, 0.70f, 1.00f, 0.9f);
    public Color shadowColor = new Color(0f, 0f, 0f, 0.55f);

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
