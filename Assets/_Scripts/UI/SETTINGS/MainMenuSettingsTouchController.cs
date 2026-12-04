using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Owns the Main Menu Settings open/close flow for the Mobile build.
/// MenuCanvasButtons remains active; CanvasGroup hides it and blocks raycasts
/// while Settings is visible, preserving its Canvas and GraphicRaycaster.
/// </summary>
[DisallowMultipleComponent]
public sealed class MainMenuSettingsTouchController : MonoBehaviour
{
    [Header("Settings panel")]
    [SerializeField] private GameObject settingsPanelRoot;

    [Header("Touch buttons")]
    [SerializeField] private Button openSettingsButton;
    [SerializeField] private Button backButton;

    [Header("Main menu CanvasGroup")]
    [SerializeField] private CanvasGroup menuButtonsCanvasGroup;

    [Header("Other panel to close when Settings opens")]
    [SerializeField] private GameObject languagePanelToHide;

    private bool settingsIsOpen;
    private float previousMenuAlpha = 1f;
    private bool previousMenuInteractable = true;
    private bool previousMenuBlocksRaycasts = true;

    private void Awake()
    {
        if (settingsPanelRoot != null && settingsPanelRoot.activeSelf)
            settingsPanelRoot.SetActive(false);

        if (menuButtonsCanvasGroup == null)
        {
            Debug.LogError(
                "[MainMenuSettingsTouchController] Menu Buttons CanvasGroup is not assigned.",
                this);
        }
    }

    private void OnEnable()
    {
        Bind(openSettingsButton, OpenSettings);
        Bind(backButton, CloseSettings);
    }

    private void OnDisable()
    {
        Unbind(openSettingsButton, OpenSettings);
        Unbind(backButton, CloseSettings);

        if (settingsIsOpen)
            RestoreMenuAndCloseSettings();
    }

    public void OpenSettings()
    {
        if (settingsIsOpen)
            return;

        if (settingsPanelRoot == null || menuButtonsCanvasGroup == null)
        {
            Debug.LogError(
                "[MainMenuSettingsTouchController] Assign Settings Panel Root and Menu Buttons CanvasGroup.",
                this);
            return;
        }

        previousMenuAlpha = menuButtonsCanvasGroup.alpha;
        previousMenuInteractable = menuButtonsCanvasGroup.interactable;
        previousMenuBlocksRaycasts = menuButtonsCanvasGroup.blocksRaycasts;

        // Do not deactivate MenuCanvasButtons: it owns a Canvas and GraphicRaycaster.
        menuButtonsCanvasGroup.alpha = 0f;
        menuButtonsCanvasGroup.interactable = false;
        menuButtonsCanvasGroup.blocksRaycasts = false;

        // Match the existing Settings gear behavior: close the language popup.
        if (languagePanelToHide != null)
            languagePanelToHide.SetActive(false);

        settingsPanelRoot.SetActive(true);
        settingsIsOpen = true;
    }

    public void CloseSettings()
    {
        if (!settingsIsOpen && (settingsPanelRoot == null || !settingsPanelRoot.activeSelf))
            return;

        RestoreMenuAndCloseSettings();
    }

    private void RestoreMenuAndCloseSettings()
    {
        if (settingsPanelRoot != null)
            settingsPanelRoot.SetActive(false);

        if (menuButtonsCanvasGroup != null)
        {
            menuButtonsCanvasGroup.alpha = previousMenuAlpha;
            menuButtonsCanvasGroup.interactable = previousMenuInteractable;
            menuButtonsCanvasGroup.blocksRaycasts = previousMenuBlocksRaycasts;
        }

        settingsIsOpen = false;
    }

    private static void Bind(Button button, UnityEngine.Events.UnityAction callback)
    {
        if (button == null)
            return;

        button.onClick.RemoveListener(callback);
        button.onClick.AddListener(callback);
    }

    private static void Unbind(Button button, UnityEngine.Events.UnityAction callback)
    {
        if (button != null)
            button.onClick.RemoveListener(callback);
    }
}
