using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Applies the Mobile v1 UI policy after every scene load:
/// direct pointer/touch input only, with no Submit/Cancel/Move navigation.
/// Pointer clicks, sliders, toggles and ScrollRect touch dragging remain enabled.
/// </summary>
internal static class MobileTouchOnlyBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyTouchOnlySettings();
    }

    private static void ApplyTouchOnlySettings()
    {
        EventSystem[] eventSystems = Object.FindObjectsByType<EventSystem>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (EventSystem eventSystem in eventSystems)
        {
            if (eventSystem == null)
                continue;

            eventSystem.sendNavigationEvents = false;
            eventSystem.firstSelectedGameObject = null;

            if (eventSystem.currentSelectedGameObject != null)
                eventSystem.SetSelectedGameObject(null);
        }

        Selectable[] selectables = Object.FindObjectsByType<Selectable>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (Selectable selectable in selectables)
        {
            if (selectable == null)
                continue;

            Navigation navigation = selectable.navigation;
            navigation.mode = Navigation.Mode.None;
            selectable.navigation = navigation;
        }
    }
}
