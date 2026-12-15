using System.Collections.Generic;
using UnityEngine;

public class LevelSelectManager : MonoBehaviour
{
    [Header("Nodes")]
    [SerializeField] private List<LevelNodeUI> levelNodes = new List<LevelNodeUI>();

    [Header("Connections")]
    [Tooltip("Asigná acá únicamente las líneas que dibujaste y posicionaste manualmente en la escena.")]
    [SerializeField] private List<LevelConnectionUI> levelConnections = new List<LevelConnectionUI>();

    [Header("Mobile Preview")]
    [SerializeField] private LevelBackgroundController backgroundController;

    private bool hasStarted;

    private void Awake()
    {
        if (backgroundController == null)
            backgroundController = FindObjectOfType<LevelBackgroundController>();

        InitializeNodes();
        DisableUnassignedConnections();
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

    /// <summary>
    /// Only Inspector-assigned connections are used. Any LevelConnectionUI
    /// component in this scene that is not in the serialized list is disabled
    /// (not destroyed, moved, duplicated, or resized). This prevents old orphan
    /// objects from rendering stray lines while preserving the hand-authored layout.
    /// </summary>
    private void DisableUnassignedConnections()
    {
        HashSet<LevelConnectionUI> assigned = new HashSet<LevelConnectionUI>();

        if (levelConnections != null)
        {
            foreach (LevelConnectionUI connection in levelConnections)
            {
                if (connection != null)
                    assigned.Add(connection);
            }
        }

        LevelConnectionUI[] sceneConnections = FindObjectsOfType<LevelConnectionUI>(true);
        int disabledCount = 0;

        foreach (LevelConnectionUI connection in sceneConnections)
        {
            if (connection == null || connection.gameObject.scene != gameObject.scene)
                continue;

            if (assigned.Contains(connection))
                continue;

            if (connection.gameObject.activeSelf)
            {
                connection.gameObject.SetActive(false);
                disabledCount++;
            }
        }

        Debug.Log(
            $"[LevelSelect] Modo conexiones manuales: {assigned.Count} conexión(es) " +
            $"asignada(s) en Inspector; {disabledCount} objeto(s) no asignado(s) desactivado(s). " +
            "No se generaron ni reposicionaron líneas."
        );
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

        // Refresh visibility only. The line RectTransforms remain exactly as
        // positioned, rotated, scaled, and parented in the Inspector/Scene view.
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
        {
            return LevelNodeState.Current;
        }

        if (ProgressionManager.Instance.IsLevelCompleted(level))
            return LevelNodeState.Completed;

        return LevelNodeState.Unlocked;
    }

    private void PreviewFirstAvailableLevel()
    {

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
