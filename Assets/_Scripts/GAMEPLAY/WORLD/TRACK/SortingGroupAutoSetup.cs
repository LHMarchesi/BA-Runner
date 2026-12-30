using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Add this component to the ROOT of an NPC car prefab.
/// It creates/configures a SortingGroup after instantiation and re-applies the
/// settings when the object is reparented by a lane/traffic spawner or object pool.
/// It does not alter transforms, colliders, Rigidbody2D, or movement scripts.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class SortingGroupAutoSetup : MonoBehaviour
{
    [Header("Sorting")]
    [SerializeField] private bool inheritFromLaneHierarchy = true;
    [Tooltip("Fallback used when no parent SortingGroup/Renderer can provide sorting data. Set this to an existing Sorting Layer in your project.")]
    [SerializeField] private string fallbackSortingLayerName = "Lane_Front";
    [SerializeField] private int fallbackSortingOrder = 0;
    [SerializeField] private int sortingOrderOffset = 0;
    [Tooltip("Lets this car sort independently of a SortingGroup on its lane parent.")]
    [SerializeField] private bool sortAtRoot = true;

    private SortingGroup sortingGroup;

    private void Awake() => ApplySorting();
    private void OnEnable() => ApplySorting();
    private void OnTransformParentChanged()
    {
        if (isActiveAndEnabled)
            ApplySorting();
    }

    /// <summary>Can also be called by a custom traffic spawner after assigning the lane parent.</summary>
    public void ApplySorting()
    {
        if (sortingGroup == null)
            sortingGroup = GetComponent<SortingGroup>();

        if (sortingGroup == null)
            sortingGroup = gameObject.AddComponent<SortingGroup>();

        int layerId = SortingLayer.NameToID("Default");
        int order = fallbackSortingOrder;
        bool resolved = false;

        if (inheritFromLaneHierarchy)
            resolved = TryGetParentSorting(out layerId, out order);

        if (!resolved)
            resolved = TryGetFallbackSortingLayer(fallbackSortingLayerName, out layerId);

        if (!resolved)
        {
            Renderer ownRenderer = GetComponent<Renderer>();
            if (ownRenderer == null)
                ownRenderer = GetComponentInChildren<Renderer>(true);

            if (ownRenderer != null)
            {
                layerId = ownRenderer.sortingLayerID;
                order = ownRenderer.sortingOrder;
                resolved = true;
            }
        }

        sortingGroup.sortingLayerID = layerId;
        sortingGroup.sortingOrder = order + sortingOrderOffset;
        sortingGroup.sortAtRoot = sortAtRoot;

        if (!resolved)
        {
            Debug.LogWarning(
                $"[SortingGroupAutoSetup] No lane sorting settings or valid fallback Sorting Layer were found for '{name}'. Using Default.",
                this);
        }
    }

    private bool TryGetParentSorting(out int layerId, out int order)
    {
        for (Transform current = transform.parent; current != null; current = current.parent)
        {
            SortingGroup parentGroup = current.GetComponent<SortingGroup>();
            if (parentGroup != null)
            {
                layerId = parentGroup.sortingLayerID;
                order = parentGroup.sortingOrder;
                return true;
            }

            Renderer parentRenderer = current.GetComponent<Renderer>();
            if (parentRenderer != null)
            {
                layerId = parentRenderer.sortingLayerID;
                order = parentRenderer.sortingOrder;
                return true;
            }
        }

        layerId = 0;
        order = 0;
        return false;
    }

    private static bool TryGetFallbackSortingLayer(string layerName, out int layerId)
    {
        if (!string.IsNullOrWhiteSpace(layerName))
        {
            SortingLayer[] layers = SortingLayer.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].name == layerName)
                {
                    layerId = layers[i].id;
                    return true;
                }
            }
        }

        layerId = 0;
        return false;
    }
}
