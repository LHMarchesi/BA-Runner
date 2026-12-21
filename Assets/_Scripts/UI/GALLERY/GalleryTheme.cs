using UnityEngine;
using TMPro;

[CreateAssetMenu(
    fileName = "GalleryTheme",
    menuName = "BA Runner/Gallery/Gallery Theme"
)]
public class GalleryTheme : ScriptableObject
{
    [Header("Optional Typography")]
    public TMP_FontAsset displayFont;
    public TMP_FontAsset bodyFont;

    [Header("BUNKER 26 Palette")]
    public Color background = new Color32(10, 13, 19, 255);
    public Color panel = new Color32(20, 27, 36, 255);
    public Color panelRaised = new Color32(29, 39, 51, 255);
    public Color primaryText = new Color32(239, 240, 235, 255);
    public Color secondaryText = new Color32(157, 169, 181, 255);
    public Color redAccent = new Color32(228, 48, 56, 255);
    public Color cyanAccent = new Color32(39, 205, 204, 255);
    public Color amberAccent = new Color32(231, 177, 70, 255);
    public Color lockedOverlay = new Color(0.025f, 0.035f, 0.05f, 0.84f);
}
