using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "GalleryCollection",
    menuName = "BA Runner/Gallery/Collection Definition"
)]
public class GalleryCollectionDefinition : ScriptableObject
{
    [Header("Identity")]
    public string collectionId;
    public string displayName;
    [Min(0)] public int sortOrder;
    public bool includeInArchive = true;
    public Level_Scriptable level;

    [Header("Artwork")]
    [Tooltip("Optional override. If empty, the linked Level_Scriptable.winLevelImage is used.")]
    public Sprite coverImage;
    [TextArea(2, 5)] public string collectionDescription;
    public List<GalleryArtworkEntry> artworks = new List<GalleryArtworkEntry>();

    [Header("Environment Studies")]
    [Tooltip("Optional image and annotation overrides for the EnvironmentProfiles referenced by this level's stages. EnvironmentProfile gameplay assets are never modified by Gallery.")]
    public List<GalleryEnvironmentPresentation> environmentPresentations = new List<GalleryEnvironmentPresentation>();

    public Sprite ResolveCover(Sprite catalogFallback = null)
    {
        if (coverImage != null)
            return coverImage;

        if (level != null && level.winLevelImage != null)
            return level.winLevelImage;

        return catalogFallback;
    }
}
