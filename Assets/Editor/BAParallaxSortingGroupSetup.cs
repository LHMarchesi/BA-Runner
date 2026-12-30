#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-time setup utility for existing BA Runner parallax sequence hosts.
/// Adds a SortingGroup in Edit Mode and copies the current template renderer's
/// sorting layer/order so existing scene configuration is preserved.
/// </summary>
public static class BAParallaxSortingGroupSetup
{
    [MenuItem("BA Runner/Parallax/Add Missing Sorting Groups")]
    private static void AddMissingSortingGroups()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[BA Runner] Stop Play Mode before setting up Parallax Sorting Groups.");
            return;
        }

        BackgroundMaterialSequence[] sequences =
            Object.FindObjectsByType<BackgroundMaterialSequence>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

        int added = 0;
        int alreadyPresent = 0;

        foreach (BackgroundMaterialSequence sequence in sequences)
        {
            if (sequence == null)
                continue;

            SortingGroup group = sequence.GetComponent<SortingGroup>();
            if (group != null)
            {
                alreadyPresent++;
                continue;
            }

            MeshRenderer sourceRenderer = sequence.GetComponent<MeshRenderer>();
            group = Undo.AddComponent<SortingGroup>(sequence.gameObject);

            if (sourceRenderer != null)
            {
                group.sortingLayerID = sourceRenderer.sortingLayerID;
                group.sortingOrder = sourceRenderer.sortingOrder;
            }

            EditorUtility.SetDirty(group);
            EditorUtility.SetDirty(sequence.gameObject);
            added++;
        }

        Debug.Log(
            $"[BA Runner] Parallax Sorting Group setup finished. Added: {added}; already present: {alreadyPresent}. " +
            "Now select each sequence host and set Sorting Type = Sort 3D As 2D, then choose BG_FAR / BG_MID / BG_NEAR / BG_FRONT.");
    }

    [MenuItem("BA Runner/Parallax/Select Sequence Hosts")]
    private static void SelectSequenceHosts()
    {
        BackgroundMaterialSequence[] sequences =
            Object.FindObjectsByType<BackgroundMaterialSequence>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

        Selection.objects = System.Array.ConvertAll(sequences, sequence => sequence.gameObject);
        if (sequences.Length == 0)
            Debug.LogWarning("[BA Runner] No BackgroundMaterialSequence components were found in loaded scenes.");
    }
}
#endif
