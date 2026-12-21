#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only helpers for validating campaign isolation before the final menu/selector UI is connected.
/// These commands are available only while the game is running in Play Mode.
/// </summary>
public static class NewGamePlusProgressionDebugMenu
{
    private static ProgressionManager GetRuntimeManager()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[NG+ Debug] Enter Play Mode before using campaign debug commands.");
            return null;
        }

        if (ProgressionManager.Instance == null)
        {
            Debug.LogError("[NG+ Debug] ProgressionManager.Instance is not available.");
            return null;
        }

        return ProgressionManager.Instance;
    }

    [MenuItem("BA Runner/New Game Plus/Debug/Select Story Campaign")]
    private static void SelectStoryCampaign()
    {
        ProgressionManager manager = GetRuntimeManager();
        if (manager != null)
            manager.TrySetNewGamePlusActive(false);
    }

    [MenuItem("BA Runner/New Game Plus/Debug/Select NG+ Campaign")]
    private static void SelectNewGamePlusCampaign()
    {
        ProgressionManager manager = GetRuntimeManager();
        if (manager != null)
            manager.TrySetNewGamePlusActive(true);
    }

    [MenuItem("BA Runner/New Game Plus/Debug/Start NG+ and Load Starting Level")]
    private static void StartNewGamePlusAndLoadStartingLevel()
    {
        ProgressionManager manager = GetRuntimeManager();
        if (manager == null || !manager.StartNewGamePlus())
            return;

        Level_Scriptable level = manager.GetCurrentLevelForCampaign(CampaignMode.NewGamePlus);
        if (level == null)
        {
            Debug.LogError("[NG+ Debug] No starting Level_Scriptable is configured.");
            return;
        }

        manager.LoadLevel(level);
    }

    [MenuItem("BA Runner/New Game Plus/Debug/Restart Completed NG+ and Load Starting Level")]
    private static void RestartCompletedNewGamePlus()
    {
        ProgressionManager manager = GetRuntimeManager();
        if (manager == null || !manager.RestartNewGamePlusCampaign())
        {
            Debug.LogWarning("[NG+ Debug] NG+ must be unlocked, started and completed before it can be restarted.");
            return;
        }

        Level_Scriptable level = manager.GetCurrentLevelForCampaign(CampaignMode.NewGamePlus);
        if (level != null)
            manager.LoadLevel(level);
    }
}
#endif
