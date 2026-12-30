#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Creates persistent ShadowCaster2D prefab assets from normalized contour data.
/// URP 17 uses m_ShadowCastingSource and m_ShapePathHash. Setting the hash is
/// essential because ShadowCaster2D rebuilds its generated shadow mesh when
/// the path hash changes.
/// </summary>
internal static class BAShadowCasterPrefabFactory
{
    public static bool TryCreateOrUpdatePrefab(
        BackgroundShadowContour contour,
        string assetPath,
        IList<string> receiverSortingLayerNames,
        out GameObject prefab,
        out string error)
    {
        prefab = null;
        error = null;

        if (contour == null || contour.normalizedPoints == null || contour.normalizedPoints.Count < 3)
        {
            error = "Contour data is missing or has fewer than three points.";
            return false;
        }

        GameObject temporary = new GameObject("BA_ShadowCaster_Temp");
        try
        {
            ShadowCaster2D caster = temporary.AddComponent<ShadowCaster2D>();
            SerializedObject serializedCaster = new SerializedObject(caster);
            serializedCaster.Update();

            SerializedProperty shapePath = serializedCaster.FindProperty("m_ShapePath");
            if (shapePath == null || !shapePath.isArray)
            {
                error = "Could not find ShadowCaster2D.m_ShapePath. This URP package version is not supported.";
                return false;
            }

            shapePath.arraySize = contour.normalizedPoints.Count;
            for (int i = 0; i < contour.normalizedPoints.Count; i++)
            {
                Vector2 uv = contour.normalizedPoints[i];
                // The runtime maps this centered texture-UV polygon onto the source mesh.
                shapePath.GetArrayElementAtIndex(i).vector3Value = new Vector3(uv.x - 0.5f, uv.y - 0.5f, 0f);
            }

            if (!TrySetCastingSourceShapeEditor(serializedCaster, out error))
                return false;

            TrySetEnum(serializedCaster, "m_CastingOption", "CastShadow");

            // CRITICAL URP 17 FIX:
            // ShadowCaster2D.Update() uses m_ShapePathHash to decide whether the
            // cached ShadowMesh2D must be rebuilt. Writing m_ShapePath alone can
            // leave the default/previous shadow mesh active in the saved prefab.
            SerializedProperty pathHash = serializedCaster.FindProperty("m_ShapePathHash");
            if (pathHash != null && pathHash.propertyType == SerializedPropertyType.Integer)
                pathHash.intValue = CalculatePathHash(contour.normalizedPoints);

            SerializedProperty hasRenderer = serializedCaster.FindProperty("m_HasRenderer");
            if (hasRenderer != null && hasRenderer.propertyType == SerializedPropertyType.Boolean)
                hasRenderer.boolValue = false;

            // Legacy migration fields, when present.
            SerializedProperty castsShadows = serializedCaster.FindProperty("m_CastsShadows");
            if (castsShadows != null && castsShadows.propertyType == SerializedPropertyType.Boolean)
                castsShadows.boolValue = true;
            SerializedProperty selfShadows = serializedCaster.FindProperty("m_SelfShadows");
            if (selfShadows != null && selfShadows.propertyType == SerializedPropertyType.Boolean)
                selfShadows.boolValue = false;

            SerializedProperty targetLayers = serializedCaster.FindProperty("m_ApplyToSortingLayers");
            if (targetLayers != null && targetLayers.isArray)
            {
                List<int> ids = ResolveSortingLayerIds(receiverSortingLayerNames);
                targetLayers.arraySize = ids.Count;
                for (int i = 0; i < ids.Count; i++)
                    targetLayers.GetArrayElementAtIndex(i).intValue = ids[i];
            }
            else if (receiverSortingLayerNames != null && receiverSortingLayerNames.Count > 0)
            {
                error = "Could not find ShadowCaster2D.m_ApplyToSortingLayers. This URP package stores receiver layers differently.";
                return false;
            }

            serializedCaster.ApplyModifiedPropertiesWithoutUndo();

            caster.castingOption = ShadowCaster2D.ShadowCastingOptions.CastShadow;
            caster.castsShadows = true;
            caster.selfShadows = false;

            // The non-zero path hash causes URP's own Update() path to rebuild the
            // internal shadow mesh from the new m_ShapePath before saving the prefab.
            caster.Update();
            EditorUtility.SetDirty(caster);

            string folder = System.IO.Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(folder))
                EnsureAssetFolder(folder);

            prefab = PrefabUtility.SaveAsPrefabAsset(temporary, assetPath);
            if (prefab == null)
            {
                error = "PrefabUtility.SaveAsPrefabAsset did not return a prefab asset.";
                return false;
            }

            ShadowCaster2D savedCaster = prefab.GetComponent<ShadowCaster2D>();
            if (savedCaster == null || savedCaster.shapePath == null ||
                savedCaster.shapePath.Length != contour.normalizedPoints.Count)
            {
                prefab = null;
                error = "Saved prefab does not contain the expected Shape Editor path.";
                return false;
            }

            for (int i = 0; i < contour.normalizedPoints.Count; i++)
            {
                Vector2 expected = contour.normalizedPoints[i] - Vector2.one * 0.5f;
                Vector3 actual = savedCaster.shapePath[i];
                if ((new Vector2(actual.x, actual.y) - expected).sqrMagnitude > 0.000001f)
                {
                    prefab = null;
                    error = $"Saved caster point {i} differs from the generated contour. Regenerate this prefab.";
                    return false;
                }
            }

            return true;
        }
        catch (Exception exception)
        {
            error = "Could not create ShadowCaster2D prefab: " + exception.GetBaseException().Message;
            return false;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temporary);
        }
    }

    private static bool TrySetCastingSourceShapeEditor(SerializedObject serializedCaster, out string error)
    {
        error = null;

        // Correct field in URP 17.x (Unity 6.3): m_ShadowCastingSource.
        SerializedProperty source = serializedCaster.FindProperty("m_ShadowCastingSource");
        if (source == null)
            source = serializedCaster.FindProperty("m_CastingSource"); // Older package variants.

        if (source != null && source.propertyType == SerializedPropertyType.Enum)
        {
            string[] names = source.enumNames;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], "ShapeEditor", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(names[i], "Shape", StringComparison.OrdinalIgnoreCase))
                {
                    source.enumValueIndex = i;
                    return true;
                }
            }
        }

        // Legacy URP path selector.
        SerializedProperty legacy = serializedCaster.FindProperty("m_UseRendererSilhouette");
        if (legacy != null && legacy.propertyType == SerializedPropertyType.Boolean)
        {
            legacy.boolValue = false;
            return true;
        }

        error = "Could not select Shape Editor. Expected m_ShadowCastingSource (URP 17) or a compatible legacy field.";
        return false;
    }

    private static bool TrySetEnum(SerializedObject serializedObject, string propertyName, string enumName)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null || property.propertyType != SerializedPropertyType.Enum)
            return false;

        string[] names = property.enumNames;
        for (int i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], enumName, StringComparison.OrdinalIgnoreCase))
            {
                property.enumValueIndex = i;
                return true;
            }
        }
        return false;
    }

    private static int CalculatePathHash(IList<Vector2> points)
    {
        unchecked
        {
            int hash = 17;
            for (int i = 0; i < points.Count; i++)
            {
                hash = hash * 31 + points[i].x.GetHashCode();
                hash = hash * 31 + points[i].y.GetHashCode();
            }
            return hash == 0 ? 1 : hash;
        }
    }

    private static List<int> ResolveSortingLayerIds(IList<string> names)
    {
        List<int> ids = new List<int>();
        if (names != null)
        {
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                if (string.IsNullOrWhiteSpace(name)) continue;
                int id = SortingLayer.NameToID(name);
                if (id == 0 && name != "Default") continue;
                if (!ids.Contains(id)) ids.Add(id);
            }
        }

        if (ids.Count == 0)
        {
            SortingLayer[] layers = SortingLayer.layers;
            for (int i = 0; i < layers.Length; i++)
                ids.Add(layers[i].id);
        }
        return ids;
    }

    public static void EnsureAssetFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
            return;

        string normalized = folder.TrimEnd('/');
        int slash = normalized.LastIndexOf('/');
        if (slash <= 0)
            return;

        string parent = normalized.Substring(0, slash);
        string name = normalized.Substring(slash + 1);
        EnsureAssetFolder(parent);
        if (!AssetDatabase.IsValidFolder(normalized))
            AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
