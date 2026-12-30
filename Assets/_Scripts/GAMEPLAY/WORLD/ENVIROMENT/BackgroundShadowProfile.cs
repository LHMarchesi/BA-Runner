using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One profile belongs to one EnvironmentProfile layer (for example Level01 / Layer1).
/// It can contain contour sets for every material used by that layer's sequence.
/// Contour points are normalized texture UV coordinates (0..1, bottom-left origin).
/// </summary>
[CreateAssetMenu(
    fileName = "BackgroundShadowProfile",
    menuName = "BA Runner/Lighting/Background Shadow Profile")]
public sealed class BackgroundShadowProfile : ScriptableObject
{
    [Header("Profile identity")]
    public string levelId = "Level01";
    public string layerId = "Layer1";

    [Header("Runtime shadow settings")]
    [Tooltip("Sorting Layers that receive shadows from this profile. These are receiver layers, not the caster's own layer.")]
    public List<string> targetSortingLayers = new List<string>();

    [Tooltip("Maximum number of ShadowCaster2D shapes enabled on each active parallax segment. Smaller contours are ignored after sorting by area.")]
    [Min(0)] public int maxCastersPerSegment = 8;

    [Tooltip("When false, the profile data is retained but no runtime ShadowCaster2D objects are enabled.")]
    public bool runtimeShadowsEnabled = true;

    [Header("Material contour entries")]
    public List<BackgroundShadowMaterialEntry> materialEntries = new List<BackgroundShadowMaterialEntry>();

    public bool TryGetEntry(Material material, Texture texture, out BackgroundShadowMaterialEntry entry)
    {
        // Exact material reference is the preferred match. Texture match is a fallback
        // for Addressables/material instances which preserve the source texture but not
        // the original material object reference.
        for (int i = 0; i < materialEntries.Count; i++)
        {
            BackgroundShadowMaterialEntry candidate = materialEntries[i];
            if (candidate == null || !EntryBelongsToThisProfile(candidate))
                continue;

            if (material != null && candidate.sourceMaterial == material)
            {
                entry = candidate;
                return true;
            }
        }

        if (texture != null)
        {
            for (int i = 0; i < materialEntries.Count; i++)
            {
                BackgroundShadowMaterialEntry candidate = materialEntries[i];
                if (candidate != null && EntryBelongsToThisProfile(candidate) && candidate.sourceTexture == texture)
                {
                    entry = candidate;
                    return true;
                }
            }
        }

        entry = null;
        return false;
    }

    public void UpsertEntry(BackgroundShadowMaterialEntry entry)
    {
        if (entry == null)
            return;

        for (int i = 0; i < materialEntries.Count; i++)
        {
            BackgroundShadowMaterialEntry current = materialEntries[i];
            if (current == null || !EntryBelongsToThisProfile(current))
                continue;

            bool sameMaterial = entry.sourceMaterial != null && current.sourceMaterial == entry.sourceMaterial;
            bool sameTexture = entry.sourceTexture != null && current.sourceTexture == entry.sourceTexture;
            if (sameMaterial || sameTexture)
            {
                materialEntries[i] = entry;
                return;
            }
        }

        materialEntries.Add(entry);
    }

    private bool EntryBelongsToThisProfile(BackgroundShadowMaterialEntry entry)
    {
        if (entry == null)
            return false;

        bool levelMatches = string.IsNullOrWhiteSpace(entry.sourceLevelId) ||
                            string.Equals(entry.sourceLevelId, levelId, StringComparison.OrdinalIgnoreCase);
        bool layerMatches = string.IsNullOrWhiteSpace(entry.sourceLayerId) ||
                            string.Equals(NormalizeLayer(entry.sourceLayerId), NormalizeLayer(layerId), StringComparison.OrdinalIgnoreCase);
        return levelMatches && layerMatches;
    }

    private static string NormalizeLayer(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Replace("_", string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
    }
}

[Serializable]
public sealed class BackgroundShadowMaterialEntry
{
    [Tooltip("Level that generated these contours. Used for Editor validation and migration diagnostics.")]
    public string sourceLevelId;
    [Tooltip("Parallax layer that generated these contours. Each EnvironmentProfile layer should use its own BackgroundShadowProfile.")]
    public string sourceLayerId;
    public Material sourceMaterial;
    public Texture2D sourceTexture;
    public List<BackgroundShadowContour> contours = new List<BackgroundShadowContour>();
}

[Serializable]
public sealed class BackgroundShadowContour
{
    public string contourName = "Building";
    [Min(0)] public int sourcePixelArea;
    [Tooltip("Normalized source texture coordinates, 0..1. The first point does not need to be repeated at the end.")]
    public List<Vector2> normalizedPoints = new List<Vector2>();
    [Tooltip("Editor-generated ShadowCaster2D prefab. Runtime instantiates this prefab; it does not generate or edit the caster shape.")]
    public GameObject shadowCasterPrefab;
}
