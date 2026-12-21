using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inspector-authored connection between two level nodes.
/// This component only controls visibility; it never changes the line's
/// RectTransform, hierarchy, position, rotation, scale, or size.
/// </summary>
public class LevelConnectionUI : MonoBehaviour
{
    [Header("Connection")]
    [SerializeField] private Level_Scriptable fromLevel;
    [SerializeField] private Level_Scriptable toLevel;

    [Header("UI")]
    [SerializeField] private Image lineImage;

    private void Reset()
    {
        lineImage = GetComponent<Image>();
    }

    /// <summary>Compatibility overload: refreshes against the currently active campaign.</summary>
    public void Refresh()
    {
        CampaignMode mode = ProgressionManager.Instance != null
            ? ProgressionManager.Instance.ActiveCampaignMode
            : CampaignMode.Story;
        Refresh(mode);
    }

    public void Refresh(CampaignMode mode)
    {
        if (ProgressionManager.Instance == null)
            return;

        bool shouldShow =
            fromLevel != null &&
            toLevel != null &&
            ProgressionManager.Instance.IsLevelDiscovered(fromLevel, mode) &&
            ProgressionManager.Instance.IsLevelDiscovered(toLevel, mode);

        gameObject.SetActive(shouldShow);

        if (lineImage != null)
            lineImage.enabled = shouldShow;
    }
}
