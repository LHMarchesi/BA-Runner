using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Owns baked ShadowCaster2D prefab instances for one generated parallax segment.
/// Contours are authored in source-texture UV space (0..1, bottom-left origin).
/// Runtime maps this UV space onto the actual source mesh UV basis, so UV orientation,
/// mesh bounds, tiling and offset are handled consistently.
/// </summary>
[DisallowMultipleComponent]
public sealed class BackgroundShadowSegmentRuntime : MonoBehaviour
{
    private sealed class CasterSlot
    {
        public GameObject prefabAsset;
        public GameObject instance;
        public ShadowCaster2D caster;
    }

    private readonly List<CasterSlot> slots = new List<CasterSlot>();
    private Mesh sourceMesh;
    private bool hasWarnedMissingPrefab;
    private bool hasWarnedMissingEntry;
    private bool hasWarnedInvalidUvMapping;

    public void Initialize(Mesh mesh) => sourceMesh = mesh;

    public void Apply(
        BackgroundShadowProfile profile,
        Material sourceMaterial,
        Texture texture,
        Mesh mesh,
        Vector2 textureScale,
        Vector2 textureOffset)
    {
        if (mesh != null)
            sourceMesh = mesh;

        if (profile == null || !profile.runtimeShadowsEnabled ||
            sourceMaterial == null || sourceMesh == null ||
            profile.maxCastersPerSegment <= 0)
        {
            SetAllInstancesActive(false);
            return;
        }

        if (!profile.TryGetEntry(sourceMaterial, texture, out BackgroundShadowMaterialEntry entry) ||
            entry == null || entry.contours == null || entry.contours.Count == 0)
        {
            SetAllInstancesActive(false);
            if (!hasWarnedMissingEntry)
            {
                Debug.LogWarning(
                    $"[BA Shadow] Profile '{profile.name}' ({profile.levelId}/{profile.layerId}) has no contour entry matching " +
                    $"material '{sourceMaterial.name}' and texture '{(texture != null ? texture.name : "<None>")}'. " +
                    $"Check that this profile contains contours for the material assigned to this EnvironmentProfile layer.", this);
                hasWarnedMissingEntry = true;
            }
            return;
        }

        // A successful lookup means this segment has a valid profile/material pair.
        hasWarnedMissingEntry = false;

        if (!TryBuildTextureUvTransform(
                sourceMesh, textureScale, textureOffset,
                out Vector3 localCenter,
                out Quaternion localRotation,
                out Vector3 localScale,
                out string mappingError))
        {
            SetAllInstancesActive(false);
            if (!hasWarnedInvalidUvMapping)
            {
                Debug.LogError(
                    $"[BA Shadow] Cannot map contours onto mesh '{sourceMesh.name}' for '{name}': {mappingError}", this);
                hasWarnedInvalidUvMapping = true;
            }
            return;
        }

        int desiredCount = Mathf.Min(profile.maxCastersPerSegment, entry.contours.Count);
        EnsureSlotCount(desiredCount);

        for (int i = 0; i < slots.Count; i++)
        {
            CasterSlot slot = slots[i];
            if (i >= desiredCount)
            {
                SetSlotActive(slot, false);
                continue;
            }

            BackgroundShadowContour contour = entry.contours[i];
            GameObject prefab = contour != null ? contour.shadowCasterPrefab : null;
            if (prefab == null)
            {
                SetSlotActive(slot, false);
                if (!hasWarnedMissingPrefab)
                {
                    Debug.LogWarning(
                        "[BA Shadow] One or more contours have no generated ShadowCaster prefab. " +
                        "Open Tools > BA Runner > Shadow Profile Generator and save the profile again.", this);
                    hasWarnedMissingPrefab = true;
                }
                continue;
            }

            if (slot.instance == null || slot.prefabAsset != prefab)
                ReplaceSlotInstance(slot, prefab, i);

            if (slot.instance == null || slot.caster == null)
            {
                SetSlotActive(slot, false);
                continue;
            }

            Transform casterTransform = slot.instance.transform;
            casterTransform.localPosition = localCenter;
            casterTransform.localRotation = localRotation;
            casterTransform.localScale = localScale;
            SetSlotActive(slot, true);
        }
    }

    /// <summary>
    /// The prefab's shapePath is stored as (textureUV - 0.5). This method creates a
    /// transform whose origin is where the mesh samples texture UV (0.5, 0.5), and
    /// whose local X/Y axes follow the mesh's actual UV directions.
    /// </summary>
    private static bool TryBuildTextureUvTransform(
        Mesh mesh,
        Vector2 textureScale,
        Vector2 textureOffset,
        out Vector3 localCenter,
        out Quaternion localRotation,
        out Vector3 localScale,
        out string error)
    {
        localCenter = Vector3.zero;
        localRotation = Quaternion.identity;
        localScale = Vector3.one;
        error = null;

        if (mesh == null)
        {
            error = "Source mesh is null.";
            return false;
        }
        if (Mathf.Abs(textureScale.x) < 0.00001f || Mathf.Abs(textureScale.y) < 0.00001f)
        {
            error = $"Texture tiling is zero or nearly zero ({textureScale}).";
            return false;
        }

        Vector2[] uvs = mesh.uv;
        Vector3[] vertices = mesh.vertices;
        if (uvs == null || vertices == null || uvs.Length != vertices.Length || uvs.Length < 4)
        {
            error = "Mesh must have matching vertex and UV arrays with at least four vertices.";
            return false;
        }

        Vector2 uvMin = uvs[0];
        Vector2 uvMax = uvs[0];
        for (int i = 1; i < uvs.Length; i++)
        {
            uvMin = Vector2.Min(uvMin, uvs[i]);
            uvMax = Vector2.Max(uvMax, uvs[i]);
        }

        float uvRangeX = uvMax.x - uvMin.x;
        float uvRangeY = uvMax.y - uvMin.y;
        if (uvRangeX < 0.00001f || uvRangeY < 0.00001f)
        {
            error = $"Mesh UV range is degenerate: min {uvMin}, max {uvMax}.";
            return false;
        }

        int i00 = FindNearestUvVertex(uvs, new Vector2(uvMin.x, uvMin.y));
        int i10 = FindNearestUvVertex(uvs, new Vector2(uvMax.x, uvMin.y));
        int i01 = FindNearestUvVertex(uvs, new Vector2(uvMin.x, uvMax.y));
        int i11 = FindNearestUvVertex(uvs, new Vector2(uvMax.x, uvMax.y));
        if (i00 < 0 || i10 < 0 || i01 < 0 || i11 < 0)
        {
            error = "Could not find all four corner vertices in the mesh UV layout.";
            return false;
        }

        Vector3 p00 = vertices[i00];
        Vector3 axisU = vertices[i10] - p00;
        Vector3 axisV = vertices[i01] - p00;
        Vector3 expectedP11 = p00 + axisU + axisV;
        float cornerError = Vector3.Distance(expectedP11, vertices[i11]);
        if (axisU.sqrMagnitude < 0.000001f || axisV.sqrMagnitude < 0.000001f)
        {
            error = "Mesh UV corner axes have zero length.";
            return false;
        }

        // Invert TRANSFORM_TEX: textureUV = meshUV * tiling + offset.
        Vector2 meshUvAtTextureCenter = new Vector2(
            (0.5f - textureOffset.x) / textureScale.x,
            (0.5f - textureOffset.y) / textureScale.y);
        float normalizedMeshU = (meshUvAtTextureCenter.x - uvMin.x) / uvRangeX;
        float normalizedMeshV = (meshUvAtTextureCenter.y - uvMin.y) / uvRangeY;
        localCenter = p00 + axisU * normalizedMeshU + axisV * normalizedMeshV;

        // One full source-texture UV unit expressed in the mesh's local coordinates.
        Vector3 unitsPerTextureU = axisU / (uvRangeX * textureScale.x);
        Vector3 unitsPerTextureV = axisV / (uvRangeY * textureScale.y);
        if (unitsPerTextureU.sqrMagnitude < 0.000001f || unitsPerTextureV.sqrMagnitude < 0.000001f)
        {
            error = "Calculated texture UV axes have zero length.";
            return false;
        }

        Vector3 axisX = unitsPerTextureU.normalized;
        Vector3 axisY = unitsPerTextureV.normalized;
        Vector3 normal = Vector3.Cross(axisX, axisY).normalized;
        if (normal.sqrMagnitude < 0.000001f)
        {
            error = "Mesh UV axes are parallel; a 2D shadow plane cannot be constructed.";
            return false;
        }

        float axisDot = Mathf.Abs(Vector3.Dot(axisX, axisY));
        if (axisDot > 0.01f || cornerError > 0.01f)
        {
            error = $"Mesh UVs are not a rectangular planar mapping (axis dot {axisDot:F4}, corner error {cornerError:F4}). Use a regular Plane mesh with planar UVs.";
            return false;
        }

        localRotation = Quaternion.LookRotation(normal, axisY);
        localScale = new Vector3(unitsPerTextureU.magnitude, unitsPerTextureV.magnitude, 1f);
        return true;
    }

    private static int FindNearestUvVertex(Vector2[] uvs, Vector2 target)
    {
        int bestIndex = -1;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < uvs.Length; i++)
        {
            float distance = (uvs[i] - target).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }
        return bestDistance <= 0.0001f ? bestIndex : -1;
    }

    private void EnsureSlotCount(int required)
    {
        while (slots.Count < required)
            slots.Add(new CasterSlot());
    }

    private void ReplaceSlotInstance(CasterSlot slot, GameObject prefab, int index)
    {
        DestroySlotInstance(slot);
        GameObject instance = Instantiate(prefab, transform, false);
        instance.name = "__BA_ShadowCaster_" + index.ToString("00");
        instance.layer = gameObject.layer;

        ShadowCaster2D caster = instance.GetComponent<ShadowCaster2D>();
        if (caster == null)
            caster = instance.GetComponentInChildren<ShadowCaster2D>(true);

        if (caster == null)
        {
            Debug.LogError($"[BA Shadow] Generated prefab '{prefab.name}' has no ShadowCaster2D component.", this);
            DestroyRuntimeObject(instance);
            slot.instance = null;
            slot.caster = null;
            slot.prefabAsset = null;
            return;
        }

        slot.prefabAsset = prefab;
        slot.instance = instance;
        slot.caster = caster;
    }

    private static void SetSlotActive(CasterSlot slot, bool active)
    {
        if (slot != null && slot.instance != null && slot.instance.activeSelf != active)
            slot.instance.SetActive(active);
    }

    private void SetAllInstancesActive(bool active)
    {
        for (int i = 0; i < slots.Count; i++)
            SetSlotActive(slots[i], active);
    }

    private void DestroySlotInstance(CasterSlot slot)
    {
        if (slot == null || slot.instance == null)
            return;
        slot.instance.SetActive(false);
        DestroyRuntimeObject(slot.instance);
        slot.instance = null;
        slot.caster = null;
        slot.prefabAsset = null;
    }

    private void DestroyRuntimeObject(Object runtimeObject)
    {
        if (runtimeObject == null)
            return;
        if (Application.isPlaying)
            Destroy(runtimeObject);
        else
            DestroyImmediate(runtimeObject);
    }

    private void OnDestroy() => slots.Clear();
}
