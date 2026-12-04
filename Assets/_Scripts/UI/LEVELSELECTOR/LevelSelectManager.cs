using System.Collections.Generic;
using UnityEngine;

public class LevelSelectManager : MonoBehaviour
{
    [Header("Nodes")]
    [SerializeField] private List<LevelNodeUI> levelNodes = new List<LevelNodeUI>();

    [Header("Connections")]
    [SerializeField] private List<LevelConnectionUI> levelConnections = new List<LevelConnectionUI>();

    [Header("Mobile Preview")]
    [SerializeField] private LevelBackgroundController backgroundController;

    private bool hasStarted;

    private void Awake()
    {
        if (backgroundController == null)
            backgroundController = FindObjectOfType<LevelBackgroundController>();

        InitializeNodes();
    }

    private void Start()
    {
        hasStarted = true;
        RefreshLevelSelector();
        PreviewFirstAvailableLevel();
    }

    private void OnEnable()
    {
        if (!hasStarted)
            return;

        RefreshLevelSelector();
        PreviewFirstAvailableLevel();
    }

    private void InitializeNodes()
    {
        foreach (LevelNodeUI node in levelNodes)
        {
            if (node != null)
                node.Initialize(this);
        }
    }

    public void RefreshLevelSelector()
    {
        if (ProgressionManager.Instance == null)
            return;

        foreach (LevelNodeUI node in levelNodes)
        {
            if (node == null || node.Level == null)
                continue;

            node.SetState(GetStateForLevel(node.Level));
        }

        foreach (LevelConnectionUI connection in levelConnections)
        {
            if (connection != null)
                connection.Refresh();
        }
    }

    private LevelNodeState GetStateForLevel(Level_Scriptable level)
    {
        if (!ProgressionManager.Instance.IsLevelDiscovered(level))
            return LevelNodeState.Hidden;

        if (ProgressionManager.Instance.CurrentLevel == level &&
            !ProgressionManager.Instance.IsLevelCompleted(level))
            return LevelNodeState.Current;

        if (ProgressionManager.Instance.IsLevelCompleted(level))
            return LevelNodeState.Completed;

        return LevelNodeState.Unlocked;
    }

    private void PreviewFirstAvailableLevel()
    {
        if (backgroundController == null)
            backgroundController = FindObjectOfType<LevelBackgroundController>();

        if (backgroundController == null)
            return;

        foreach (LevelNodeUI node in levelNodes)
        {
            if (node != null && node.IsMobileInteractable)
            {
                PreviewLevel(node);
                return;
            }
        }
    }

    public void PreviewLevel(LevelNodeUI node)
    {
        if (node == null || !node.IsMobileInteractable)
            return;

        if (backgroundController == null)
            backgroundController = FindObjectOfType<LevelBackgroundController>();

        if (backgroundController != null)
            backgroundController.ShowPreview(node.BackgroundSprite);
    }

    public void SelectLevel(Level_Scriptable level)
    {
        if (level == null || ProgressionManager.Instance == null)
            return;

        if (!ProgressionManager.Instance.IsLevelDiscovered(level))
            return;

        ProgressionManager.Instance.LoadLevel(level);
    }
}
