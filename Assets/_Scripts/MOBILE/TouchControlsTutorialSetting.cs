using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Persistent preference shared by Level Mode and Survival.
/// </summary>
public static class TouchControlsTutorialSettings
{
    private const string PlayerPrefsKey = "BA_RUNNER_SHOW_TOUCH_TUTORIAL";
    public static bool IsEnabled => PlayerPrefs.GetInt(PlayerPrefsKey, 1) == 1;

    public static void SetEnabled(bool enabled)
    {
        PlayerPrefs.SetInt(PlayerPrefsKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }
}

/// <summary>
/// Attach to the Settings Toggle and assign it in the Inspector.
/// Toggle ON = show touch tutorial arrows.
/// </summary>
[DisallowMultipleComponent]
public sealed class TouchControlsTutorialSetting : MonoBehaviour
{
    [SerializeField] private Toggle tutorialToggle;

    private void Awake()
    {
        if (tutorialToggle == null)
            tutorialToggle = GetComponent<Toggle>();

        if (tutorialToggle == null)
        {
            Debug.LogError("[TouchControlsTutorialSetting] No Toggle assigned.", this);
            enabled = false;
            return;
        }

        tutorialToggle.SetIsOnWithoutNotify(TouchControlsTutorialSettings.IsEnabled);
        tutorialToggle.onValueChanged.AddListener(OnToggleChanged);
    }

    private void OnDestroy()
    {
        if (tutorialToggle != null)
            tutorialToggle.onValueChanged.RemoveListener(OnToggleChanged);
    }

    private void OnToggleChanged(bool isOn)
    {
        TouchControlsTutorialSettings.SetEnabled(isOn);
    }
}
