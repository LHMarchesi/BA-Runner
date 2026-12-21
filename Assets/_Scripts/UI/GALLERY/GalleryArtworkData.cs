using System;
using System.Collections.Generic;
using UnityEngine;

public enum GalleryArtworkCategory
{
    KeyArt,
    Concept,
    Character,
    Environment,
    AssetStudy,
    Other
}

public enum GalleryProcessStage
{
    InitialExploration,
    Composition,
    Refinement,
    VisualTreatment,
    InGameIntegration
}

[Serializable]
public class GalleryProcessStep
{
    public GalleryProcessStage stage;
    public string title;
    [TextArea(2, 5)] public string description;
    public Sprite image;
}

[Serializable]
public class GalleryArtworkEntry
{
    [Tooltip("Stable ID for this artwork. Keep it unique inside its collection.")]
    public string artworkId;
    public string title;
    public GalleryArtworkCategory category = GalleryArtworkCategory.KeyArt;
    [Tooltip("Optional progression link for concept archive entries. Leave empty for general project artwork.")]
    public Level_Scriptable relatedLevel;
    [TextArea(2, 5)] public string description;
    [Tooltip("Optional thumbnail. If empty, Gallery falls back to the full image or collection cover.")]
    public Sprite thumbnail;
    [Tooltip("Optional high-resolution image shown in the artwork viewer.")]
    public Sprite fullImage;
    [Tooltip("When enabled, this artwork is visible as soon as its level is discovered. Otherwise it requires level completion.")]
    public bool availableWhenLevelDiscovered;
    public List<GalleryProcessStep> processSteps = new List<GalleryProcessStep>();
}

[Serializable]
public class GalleryEnvironmentPresentation
{
    public string displayName;
    public EnvironmentProfile environmentProfile;
    [Tooltip("Optional preview of the final environment composition.")]
    public Sprite compositeImage;
    [Tooltip("Optional previews for the EnvironmentProfile layers. Leave empty to use the level key art as a temporary preview.")]
    public Sprite backgroundImage;
    public Sprite layer1Image;
    public Sprite layer2Image;
    public Sprite layer3Image;
    [TextArea(2, 5)] public string curatorNote;
}
