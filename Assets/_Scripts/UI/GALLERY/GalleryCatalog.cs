using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "GalleryCatalog",
    menuName = "BA Runner/Gallery/Gallery Catalog"
)]
public class GalleryCatalog : ScriptableObject
{
    [Header("Collections")]
    public List<GalleryCollectionDefinition> collections = new List<GalleryCollectionDefinition>();

    [Header("General Concept Archive")]
    [Tooltip("Optional standalone concept, character and production artwork. Entries can reuse the same temporary image until final art is assigned.")]
    public List<GalleryArtworkEntry> conceptArchive = new List<GalleryArtworkEntry>();

    [Header("Fallback")]
    [Tooltip("Optional global placeholder. If empty, each level's winLevelImage is used where possible.")]
    public Sprite placeholderImage;
}
