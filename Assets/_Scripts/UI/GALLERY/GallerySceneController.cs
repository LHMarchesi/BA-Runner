using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Mobile-first prototype controller for the standalone BA RUNNER Art Archive.
/// All content is read from GalleryCatalog / GalleryCollectionDefinition and the
/// linked Level_Scriptable / EnvironmentProfile assets. This controller never
/// writes to ProgressionManager or modifies gameplay EnvironmentProfiles.
/// </summary>
public class GallerySceneController : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private GalleryCatalog catalog;
    [SerializeField] private GalleryTheme theme;

    [Header("Scene Flow")]
    [SerializeField] private string menuSceneName = "Menu";
    [SerializeField] private bool showAllCollectionsWhenProgressionIsUnavailable = true;

    private enum GalleryView
    {
        Home,
        Collection,
        Artwork,
        Environment,
        Process,
        Concepts
    }

    private GalleryView currentView = GalleryView.Home;
    private GalleryCollectionDefinition selectedCollection;
    private GalleryArtworkEntry selectedArtwork;
    private GalleryEnvironmentPresentation selectedEnvironmentPresentation;
    private EnvironmentProfile selectedEnvironmentProfile;
    private int selectedLayerIndex;
    private List<GalleryArtworkEntry> selectedArtworkList = new List<GalleryArtworkEntry>();
    private List<GalleryProcessStep> selectedProcessSteps = new List<GalleryProcessStep>();
    private readonly List<Sprite> generatedSprites = new List<Sprite>();

    private Canvas canvas;
    private RectTransform bodyRoot;
    private TMP_Text headerTitle;
    private TMP_Text headerSubtitle;
    private TMP_Text headerProgress;
    private TMP_Text backButtonText;
    private Button headerBackButton;
    private GameObject fullscreenViewerPanel;
    private Image fullscreenViewerImage;
    private TMP_Text fullscreenViewerTitle;
    private GalleryImageZoom fullscreenViewerZoom;
    private GalleryImageZoom environmentPreviewZoom;
    private GameObject homePanel;
    private GameObject collectionPanel;
    private GameObject artworkPanel;
    private GameObject environmentPanel;
    private GameObject processPanel;
    private GameObject conceptsPanel;

    private const float HeaderHeight = 142f;

    private Color Background => theme != null ? theme.background : new Color32(10, 13, 19, 255);
    private Color Panel => theme != null ? theme.panel : new Color32(20, 27, 36, 255);
    private Color PanelRaised => theme != null ? theme.panelRaised : new Color32(29, 39, 51, 255);
    private Color PrimaryText => theme != null ? theme.primaryText : new Color32(239, 240, 235, 255);
    private Color SecondaryText => theme != null ? theme.secondaryText : new Color32(157, 169, 181, 255);
    private Color Red => theme != null ? theme.redAccent : new Color32(228, 48, 56, 255);
    private Color Cyan => theme != null ? theme.cyanAccent : new Color32(39, 205, 204, 255);
    private Color Amber => theme != null ? theme.amberAccent : new Color32(231, 177, 70, 255);

    private void Awake()
    {
        if (catalog == null)
            catalog = Resources.Load<GalleryCatalog>("GalleryCatalog");
        if (theme == null)
            theme = Resources.Load<GalleryTheme>("GalleryTheme");

        EnsureEventSystem();
        BuildInterface();
        ShowHome();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < generatedSprites.Count; i++)
        {
            if (generatedSprites[i] != null)
                Destroy(generatedSprites[i]);
        }
        generatedSprites.Clear();
    }

    private void EnsureEventSystem()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

        Type inputSystemModule = Type.GetType(
            "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (inputSystemModule == null)
        {
            Debug.LogError(
                "[Gallery] InputSystemUIInputModule was not found. Install/enable the Input System package " +
                "and make sure its UI input module is available in the project.", this);
            return;
        }

        if (eventSystem.GetComponent(inputSystemModule) != null)
            return;

        // Replace any legacy UI module on a persistent EventSystem. This scene
        // follows the project's Input System-only configuration.
        BaseInputModule[] existingModules = eventSystem.GetComponents<BaseInputModule>();
        foreach (BaseInputModule existingModule in existingModules)
            Destroy(existingModule);

        Component module = eventSystem.gameObject.AddComponent(inputSystemModule);
        var assignDefaults = inputSystemModule.GetMethod("AssignDefaultActions");
        if (assignDefaults != null)
            assignDefaults.Invoke(module, null);
    }

    private void BuildInterface()
    {
        if (catalog == null)
            Debug.LogWarning("[Gallery] GalleryCatalog was not assigned or found in Resources.", this);

        GameObject canvasObject = new GameObject(
            "GalleryCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        Image background = CreateImage("ArchiveBackground", canvasObject.transform, Background);
        Stretch(background.rectTransform, 0f, 0f, 0f, 0f);
        background.raycastTarget = false;

        CreateDecorativeAccents(canvasObject.transform);
        CreateHeader(canvasObject.transform);

        bodyRoot = CreateSetRect("BodyRoot", canvasObject.transform);
        Stretch(bodyRoot, 54f, 28f, -54f, -HeaderHeight - 16f);

        homePanel = CreateSetRect("ArchiveHomePanel", bodyRoot).gameObject;
        collectionPanel = CreateSetRect("CollectionDetailPanel", bodyRoot).gameObject;
        artworkPanel = CreateSetRect("ArtworkViewerPanel", bodyRoot).gameObject;
        environmentPanel = CreateSetRect("EnvironmentInspectorPanel", bodyRoot).gameObject;
        processPanel = CreateSetRect("ProcessViewerPanel", bodyRoot).gameObject;
        conceptsPanel = CreateSetRect("ConceptArchivePanel", bodyRoot).gameObject;

        Stretch(homePanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        Stretch(collectionPanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        Stretch(artworkPanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        Stretch(environmentPanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        Stretch(processPanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        Stretch(conceptsPanel.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        BuildHomePanel(homePanel.transform);
        BuildCollectionPanel(collectionPanel.transform);
        BuildArtworkPanel(artworkPanel.transform);
        BuildEnvironmentPanel(environmentPanel.transform);
        BuildProcessPanel(processPanel.transform);
        BuildConceptsPanel(conceptsPanel.transform);
        BuildFullscreenViewer(canvasObject.transform);
    }

    private void CreateDecorativeAccents(Transform parent)
    {
        Image topRule = CreateImage("TopRedRule", parent, Red);
        SetRect(topRule.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -4f), new Vector2(0f, -1f));

        Image cyanMark = CreateImage("CyanArchiveMark", parent, Cyan);
        SetRect(cyanMark.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(54f, -34f), new Vector2(60f, -29f));
        cyanMark.raycastTarget = false;
    }

    private void CreateHeader(Transform parent)
    {
        Image header = CreateImage("HeaderPanel", parent, new Color(Panel.r, Panel.g, Panel.b, 0.96f));
        SetRect(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -HeaderHeight));

        headerTitle = CreateText("HeaderTitle", header.transform, "ART ARCHIVE", 42f, PrimaryText,
            TextAlignmentOptions.Left, true);
        SetRect(headerTitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(86f, 12f), new Vector2(760f, 68f));

        headerSubtitle = CreateText("HeaderSubtitle", header.transform,
            "BUNKER 26  /  EXPLORE THE WORLD BEHIND THE RACE", 17f, SecondaryText,
            TextAlignmentOptions.Left, false);
        SetRect(headerSubtitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(88f, -34f), new Vector2(900f, 27f));

        headerProgress = CreateText("HeaderProgress", header.transform, "0 / 0 COLLECTIONS", 16f, Amber,
            TextAlignmentOptions.Right, true);
        SetRect(headerProgress.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-500f, -22f), new Vector2(-270f, 22f));

        headerBackButton = CreateButton("BackButton", header.transform, "EXIT TO MENU", Red, Red, OnBackPressed);
        SetRect(headerBackButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-250f, -36f), new Vector2(-18f, 36f));
        backButtonText = headerBackButton.GetComponentInChildren<TMP_Text>();
        if (backButtonText != null)
            backButtonText.fontSize = 17f;

        Image buttonImage = headerBackButton.GetComponent<Image>();
        if (buttonImage != null)
            buttonImage.color = Red;
    }

    private void BuildHomePanel(Transform parent)
    {
        TMP_Text intro = CreateText("ArchiveIntro", parent,
            "LOCATION COLLECTIONS\nExplore the places, visual assets and environments of BA RUNNER.",
            24f, PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(intro.rectTransform, new Vector2(0f, 1f), new Vector2(0.65f, 1f),
            new Vector2(12f, -14f), new Vector2(-8f, -100f));

        Button locationsButton = CreateButton("LocationsTab", parent, "LOCATIONS", Cyan, PanelRaised,
            () => ShowHome());
        SetRect(locationsButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-340f, -28f), new Vector2(-170f, -90f));

        Button conceptsButton = CreateButton("ConceptArchiveTab", parent, "CONCEPT ARCHIVE", Red, PanelRaised,
            ShowConceptArchive);
        SetRect(conceptsButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-155f, -28f), new Vector2(-4f, -90f));

        ScrollRect scroll = CreateScrollView("CollectionGridScroll", parent);
        SetRect(scroll.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -125f));
        scroll.content.gameObject.AddComponent<GridLayoutGroup>();
        GridLayoutGroup grid = scroll.content.GetComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(530f, 300f);
        grid.spacing = new Vector2(26f, 24f);
        grid.padding = new RectOffset(8, 8, 8, 24);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.childAlignment = TextAnchor.UpperLeft;
        ContentSizeFitter fitter = scroll.content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
    }

    private void BuildCollectionPanel(Transform parent)
    {
        TMP_Text collectionHeading = CreateText("CollectionHeading", parent, "COLLECTION", 28f, PrimaryText,
            TextAlignmentOptions.Left, true);
        SetRect(collectionHeading.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, -10f), new Vector2(-12f, -60f));

        TMP_Text collectionDescription = CreateText("CollectionDescription", parent, "", 18f, SecondaryText,
            TextAlignmentOptions.Left, false);
        SetRect(collectionDescription.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, -64f), new Vector2(-12f, -112f));

        ScrollRect scroll = CreateScrollView("CollectionContentScroll", parent);
        SetRect(scroll.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -130f));
        VerticalLayoutGroup layout = scroll.content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 18f;
        layout.padding = new RectOffset(8, 8, 8, 30);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = scroll.content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.horizontal = false;
        scroll.vertical = true;
    }

    private void BuildArtworkPanel(Transform parent)
    {
        Image previewFrame = CreateImage("ArtworkPreviewFrame", parent, Panel);
        previewFrame.gameObject.AddComponent<RectMask2D>();
        SetRect(previewFrame.rectTransform, new Vector2(0f, 0f), new Vector2(0.72f, 1f),
            new Vector2(0f, 0f), new Vector2(-18f, 0f));

        Image artwork = CreateImage("FullArtwork", previewFrame.transform, Color.white);
        artwork.preserveAspect = true;
        artwork.raycastTarget = true;
        Stretch(artwork.rectTransform, 18f, 18f, -18f, -18f);
        GalleryImageZoom artworkZoom = artwork.gameObject.AddComponent<GalleryImageZoom>();
        CreateImageViewerToolbar(previewFrame.transform, "ArtworkImageToolbar", artworkZoom,
            () => OpenFullscreenViewer(artwork.sprite, selectedArtwork != null ? selectedArtwork.title : "ARTWORK"));

        RectTransform info = CreateSetRect("ArtworkInformation", parent);
        SetRect(info, new Vector2(0.74f, 0f), new Vector2(1f, 1f),
            new Vector2(10f, 0f), new Vector2(0f, 0f));

        TMP_Text title = CreateText("ArtworkTitle", info, "ARTWORK TITLE", 30f, PrimaryText,
            TextAlignmentOptions.Left, true);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -10f), new Vector2(0f, -70f));

        TMP_Text category = CreateText("ArtworkCategory", info, "KEY ART", 16f, Cyan,
            TextAlignmentOptions.Left, true);
        SetRect(category.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -78f), new Vector2(0f, -112f));

        TMP_Text description = CreateText("ArtworkDescription", info, "", 19f, SecondaryText,
            TextAlignmentOptions.TopLeft, false);
        SetRect(description.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 0.56f),
            new Vector2(0f, -130f), new Vector2(0f, 0f));

        Button process = CreateButton("BehindTheArtButton", info, "BEHIND THE ART", Amber, PanelRaised,
            ShowProcessViewer);
        SetRect(process.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(0f, 28f), new Vector2(0f, 92f));
    }

    private void BuildEnvironmentPanel(Transform parent)
    {
        Image previewFrame = CreateImage("EnvironmentPreviewFrame", parent, Panel);
        previewFrame.gameObject.AddComponent<RectMask2D>();
        SetRect(previewFrame.rectTransform, new Vector2(0f, 0f), new Vector2(0.67f, 1f),
            new Vector2(0f, 0f), new Vector2(-20f, 0f));

        Image preview = CreateImage("EnvironmentLayerPreview", previewFrame.transform, Color.white);
        preview.preserveAspect = true;
        preview.raycastTarget = true;
        Stretch(preview.rectTransform, 14f, 14f, -14f, -14f);
        environmentPreviewZoom = preview.gameObject.AddComponent<GalleryImageZoom>();
        CreateImageViewerToolbar(previewFrame.transform, "EnvironmentImageToolbar", environmentPreviewZoom,
            () => OpenFullscreenViewer(preview.sprite,
                selectedEnvironmentProfile != null ? selectedEnvironmentProfile.name : "ENVIRONMENT"));

        RectTransform detail = CreateSetRect("EnvironmentDetails", parent);
        SetRect(detail, new Vector2(0.69f, 0f), new Vector2(1f, 1f),
            new Vector2(8f, 0f), new Vector2(0f, 0f));

        TMP_Text title = CreateText("EnvironmentTitle", detail, "ENVIRONMENT PROFILE", 27f,
            PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -8f), new Vector2(0f, -64f));

        TMP_Text metadata = CreateText("EnvironmentMetadata", detail, "", 16f, SecondaryText,
            TextAlignmentOptions.TopLeft, false);
        SetRect(metadata.rectTransform, new Vector2(0f, 0.37f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -78f));

        string[] layerNames = { "FINAL COMPOSITE", "BACKGROUND", "LAYER 01", "LAYER 02", "LAYER 03" };
        for (int i = 0; i < 5; i++)
        {
            int capturedLayer = i - 1;
            Button button = CreateButton("LayerButton_" + i, detail, layerNames[i], Cyan,
                PanelRaised, () => SelectEnvironmentLayer(capturedLayer));
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            float bottom = 10f + i * 58f;
            SetRect(button.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, bottom), new Vector2(0f, bottom + 48f));
        }
    }


    private void CreateImageViewerToolbar(Transform parent, string objectName,
        GalleryImageZoom zoom, Action openFullscreen, string finalButtonLabel = "FULL VIEW",
        bool includeFinalButton = true)
    {
        Image toolbar = CreateImage(objectName, parent, new Color(Panel.r, Panel.g, Panel.b, 0.96f));
        float halfWidth = includeFinalButton ? 252f : 180f;
        SetRect(toolbar.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(-halfWidth, 12f), new Vector2(halfWidth, 70f));
        toolbar.raycastTarget = false;

        Button fit = CreateButton("FitToScreenButton", toolbar.transform, "FIT", Cyan, PanelRaised,
            () => zoom?.ResetZoom());
        SetRect(fit.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(7f, 6f), new Vector2(113f, -6f));

        Button zoomOut = CreateButton("ZoomOutButton", toolbar.transform, "−", Cyan, PanelRaised,
            () => zoom?.ZoomOut());
        SetRect(zoomOut.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(121f, 6f), new Vector2(227f, -6f));

        Button zoomIn = CreateButton("ZoomInButton", toolbar.transform, "+", Cyan, PanelRaised,
            () => zoom?.ZoomIn());
        SetRect(zoomIn.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(235f, 6f), new Vector2(341f, -6f));

        if (includeFinalButton)
        {
            Button fullscreen = CreateButton("FullscreenButton", toolbar.transform, finalButtonLabel, Red, Red,
                () => openFullscreen?.Invoke());
            SetRect(fullscreen.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(349f, 6f), new Vector2(497f, -6f));
        }
    }

    private void BuildFullscreenViewer(Transform parent)
    {
        Image root = CreateImage("FullscreenViewerOverlay", parent, new Color(4f / 255f, 7f / 255f, 12f / 255f, 0.98f));
        fullscreenViewerPanel = root.gameObject;
        Stretch(root.rectTransform, 0f, 0f, 0f, 0f);

        Image topBar = CreateImage("FullscreenViewerTopBar", root.transform, new Color(Panel.r, Panel.g, Panel.b, 0.98f));
        SetRect(topBar.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -92f), Vector2.zero);

        fullscreenViewerTitle = CreateText("FullscreenViewerTitle", topBar.transform,
            "ARTWORK", 26f, PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(fullscreenViewerTitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(34f, -24f), new Vector2(1000f, 24f));

        Button close = CreateButton("CloseFullscreenButton", topBar.transform, "CLOSE  ✕", Red, Red,
            CloseFullscreenViewer);
        SetRect(close.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-220f, -32f), new Vector2(-20f, 32f));

        Image frame = CreateImage("FullscreenImageFrame", root.transform, Panel);
        frame.gameObject.AddComponent<RectMask2D>();
        SetRect(frame.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(24f, 92f), new Vector2(-24f, -108f));

        fullscreenViewerImage = CreateImage("FullscreenArtwork", frame.transform, Color.white);
        fullscreenViewerImage.preserveAspect = true;
        fullscreenViewerImage.raycastTarget = true;
        Stretch(fullscreenViewerImage.rectTransform, 14f, 14f, -14f, -14f);
        fullscreenViewerZoom = fullscreenViewerImage.gameObject.AddComponent<GalleryImageZoom>();

        CreateImageViewerToolbar(root.transform, "FullscreenImageToolbar", fullscreenViewerZoom,
            null, "", false);
        fullscreenViewerPanel.SetActive(false);
    }

    private void OpenFullscreenViewer(Sprite sprite, string title)
    {
        if (fullscreenViewerPanel == null || fullscreenViewerImage == null)
            return;

        fullscreenViewerImage.sprite = sprite;
        fullscreenViewerImage.color = sprite != null ? Color.white : new Color(0.18f, 0.20f, 0.24f, 1f);
        if (fullscreenViewerTitle != null)
            fullscreenViewerTitle.text = string.IsNullOrWhiteSpace(title) ? "ARTWORK" : title.ToUpperInvariant();

        fullscreenViewerPanel.SetActive(true);
        fullscreenViewerPanel.transform.SetAsLastSibling();
        fullscreenViewerZoom?.ResetZoom();
    }

    private void CloseFullscreenViewer()
    {
        if (fullscreenViewerPanel != null)
            fullscreenViewerPanel.SetActive(false);
        fullscreenViewerZoom?.ResetZoom();
    }

    private void BuildProcessPanel(Transform parent)
    {
        TMP_Text intro = CreateText("ProcessIntro", parent, "BEHIND THE ART", 30f, PrimaryText,
            TextAlignmentOptions.Left, true);
        SetRect(intro.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, -10f), new Vector2(-12f, -65f));

        ScrollRect scroll = CreateScrollView("ProcessStepsScroll", parent);
        SetRect(scroll.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -78f));
        VerticalLayoutGroup layout = scroll.content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 20f;
        layout.padding = new RectOffset(8, 8, 8, 28);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = scroll.content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.horizontal = false;
    }

    private void BuildConceptsPanel(Transform parent)
    {
        TMP_Text heading = CreateText("ConceptArchiveHeading", parent, "CONCEPT ARCHIVE", 32f,
            PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(heading.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, -10f), new Vector2(-12f, -74f));

        TMP_Text description = CreateText("ConceptArchiveDescription", parent,
            "Standalone concepts, character artwork and visual studies.", 18f, SecondaryText,
            TextAlignmentOptions.Left, false);
        SetRect(description.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, -80f), new Vector2(-12f, -118f));

        ScrollRect scroll = CreateScrollView("ConceptArchiveScroll", parent);
        SetRect(scroll.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -130f));
        scroll.content.gameObject.AddComponent<GridLayoutGroup>();
        GridLayoutGroup grid = scroll.content.GetComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(530f, 300f);
        grid.spacing = new Vector2(26f, 24f);
        grid.padding = new RectOffset(8, 8, 8, 24);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.childAlignment = TextAnchor.UpperLeft;
        ContentSizeFitter fitter = scroll.content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.horizontal = false;
    }

    private void ShowHome()
    {
        currentView = GalleryView.Home;
        selectedCollection = null;
        selectedArtwork = null;
        selectedEnvironmentProfile = null;
        SetActiveView(homePanel);
        SetHeader("ART ARCHIVE", "BUNKER 26  /  EXPLORE THE WORLD BEHIND THE RACE", "EXIT");
        RefreshProgressHeader();
        RefreshHomeCollections();
    }

    private void ShowConceptArchive()
    {
        currentView = GalleryView.Concepts;
        SetActiveView(conceptsPanel);
        SetHeader("CONCEPT ARCHIVE", "CHARACTERS  /  VISUAL STUDIES  /  ARTWORK", "BACK");
        Transform content = conceptsPanel.transform.Find("ConceptArchiveScroll/Viewport/Content");
        if (content == null)
            return;
        ClearChildren(content);

        List<GalleryArtworkEntry> entries = catalog != null && catalog.conceptArchive != null
            ? catalog.conceptArchive
            : new List<GalleryArtworkEntry>();

        if (entries.Count == 0)
        {
            CreateEmptyState(content, "CONCEPT ARCHIVE READY",
                "No standalone concepts assigned yet. Add artwork entries in GalleryCatalog > Concept Archive.");
            return;
        }

        int visibleCount = 0;
        foreach (GalleryArtworkEntry entry in entries)
        {
            if (entry == null || !IsConceptEntryVisible(entry))
                continue;
            CreateArtworkCard(content, entry, ResolveCover(null),
                () => OpenArtwork(entry, null));
            visibleCount++;
        }

        if (visibleCount == 0)
        {
            CreateEmptyState(content, "NO CONCEPTS UNLOCKED",
                "Concept entries linked to a level become available when their progression requirement is met.");
        }
    }

    private bool IsConceptEntryVisible(GalleryArtworkEntry entry)
    {
        if (entry == null || entry.relatedLevel == null || ProgressionManager.Instance == null)
            return true;

        bool discovered = ProgressionManager.Instance.IsLevelDiscovered(entry.relatedLevel);
        if (!discovered)
            return false;

        return entry.availableWhenLevelDiscovered ||
               ProgressionManager.Instance.IsLevelCompleted(entry.relatedLevel);
    }

    private void RefreshHomeCollections()
    {
        Transform content = homePanel.transform.Find("CollectionGridScroll/Viewport/Content");
        if (content == null)
            return;
        ClearChildren(content);

        List<GalleryCollectionDefinition> visible = GetVisibleCollections();
        if (visible.Count == 0)
        {
            CreateEmptyState(content, "NO COLLECTIONS DISCOVERED",
                "Discover a Story Mode level to reveal its art collection. If you opened Gallery directly for testing, make sure the catalog contains level collections.");
            return;
        }

        foreach (GalleryCollectionDefinition collection in visible)
        {
            CreateCollectionCard(content, collection);
        }
    }

    private List<GalleryCollectionDefinition> GetVisibleCollections()
    {
        List<GalleryCollectionDefinition> result = new List<GalleryCollectionDefinition>();
        if (catalog == null || catalog.collections == null)
            return result;

        ProgressionManager progression = ProgressionManager.Instance;
        foreach (GalleryCollectionDefinition collection in catalog.collections)
        {
            if (collection == null || collection.level == null || !collection.includeInArchive)
                continue;

            bool discovered = progression != null
                ? progression.IsLevelDiscovered(collection.level)
                : showAllCollectionsWhenProgressionIsUnavailable;

            if (discovered)
                result.Add(collection);
        }

        result.Sort((a, b) => a.sortOrder.CompareTo(b.sortOrder));
        return result;
    }

    private void CreateCollectionCard(Transform parent, GalleryCollectionDefinition collection)
    {
        Sprite cover = ResolveCover(collection);
        bool completed = IsCompleted(collection.level);
        int stars = GetStars(collection.level);

        Button card = CreateButton("CollectionCard_" + SafeName(collection.collectionId), parent,
            string.Empty, Cyan, Panel, () => OpenCollection(collection));
        card.navigation = new Navigation { mode = Navigation.Mode.None };
        LayoutElement element = card.gameObject.AddComponent<LayoutElement>();
        element.preferredWidth = 530f;
        element.preferredHeight = 300f;

        Image art = CreateImage("Cover", card.transform, new Color(1f, 1f, 1f, 0.95f));
        art.preserveAspect = true;
        art.sprite = cover;
        SetRect(art.rectTransform, new Vector2(0f, 0.30f), new Vector2(1f, 1f),
            new Vector2(10f, 0f), new Vector2(-10f, -10f));

        Image information = CreateImage("CardInformation", card.transform, PanelRaised);
        SetRect(information.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.30f),
            new Vector2(0f, 0f), new Vector2(0f, 0f));

        TMP_Text name = CreateText("CollectionName", information.transform,
            collection.displayName, 24f, PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.72f, 1f),
            new Vector2(18f, 0f), new Vector2(-4f, -8f));

        string state = stars >= 5 ? "MASTERED" : (completed ? "COMPLETED" : "DISCOVERED");
        TMP_Text status = CreateText("CollectionStatus", information.transform,
            state + "   /   " + stars + " ★", 16f, completed ? Amber : Cyan,
            TextAlignmentOptions.Right, true);
        SetRect(status.rectTransform, new Vector2(0.70f, 0.5f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(-16f, -8f));
    }

    private void OpenCollection(GalleryCollectionDefinition collection)
    {
        if (collection == null || collection.level == null)
            return;

        selectedCollection = collection;
        currentView = GalleryView.Collection;
        SetActiveView(collectionPanel);
        SetHeader(collection.displayName.ToUpperInvariant(), "LOCATION COLLECTION  /  ART ARCHIVE", "BACK");

        TMP_Text heading = collectionPanel.transform.Find("CollectionHeading")?.GetComponent<TMP_Text>();
        TMP_Text description = collectionPanel.transform.Find("CollectionDescription")?.GetComponent<TMP_Text>();
        if (heading != null)
            heading.text = collection.displayName.ToUpperInvariant() + "  /  ART COLLECTION";
        if (description != null)
        {
            string detail = !string.IsNullOrWhiteSpace(collection.collectionDescription)
                ? collection.collectionDescription
                : "Explore the key art, environment assets and production studies connected to this level.";
            string collectionState = GetStars(collection.level) >= 5
                ? "MASTERED"
                : (IsCompleted(collection.level) ? "COMPLETED" : "PREVIEW UNLOCKED");
            description.text = detail + "   |   " + collectionState;
        }

        Transform content = collectionPanel.transform.Find("CollectionContentScroll/Viewport/Content");
        if (content == null)
            return;
        ClearChildren(content);

        CreateSectionHeading(content, "KEY ART & CONCEPTS");
        selectedArtworkList = GetAvailableArtwork(collection);
        if (selectedArtworkList.Count == 0)
        {
            CreateEmptyState(content, "ARTWORK NOT ASSIGNED",
                "Assign artwork entries in this GalleryCollectionDefinition. The collection cover can use Level_Scriptable.winLevelImage as a temporary preview.");
        }
        else
        {
            CreateArtworkGrid(content, selectedArtworkList, collection);
        }

        CreateSectionHeading(content, "ENVIRONMENT STUDIES");
        if (!IsCompleted(collection.level))
        {
            CreateEmptyState(content, "ENVIRONMENT LAB LOCKED",
                "Complete this level to unlock detailed EnvironmentProfile and parallax layer inspection.");
        }
        else
        {
            List<GalleryEnvironmentPresentation> environments = GetEnvironmentPresentations(collection);
            if (environments.Count == 0)
            {
                CreateEmptyState(content, "NO ENVIRONMENT PROFILES",
                    "No EnvironmentProfile is referenced by the stages of this level yet.");
            }
            else
            {
                CreateEnvironmentGrid(content, environments, collection);
            }
        }
    }

    private List<GalleryArtworkEntry> GetAvailableArtwork(GalleryCollectionDefinition collection)
    {
        List<GalleryArtworkEntry> result = new List<GalleryArtworkEntry>();
        bool completed = IsCompleted(collection.level);

        if (collection.artworks != null)
        {
            foreach (GalleryArtworkEntry entry in collection.artworks)
            {
                if (entry == null)
                    continue;
                if (!completed && !entry.availableWhenLevelDiscovered)
                    continue;
                result.Add(entry);
            }
        }

        if (result.Count == 0)
        {
            Sprite fallback = ResolveCover(collection);
            if (fallback != null)
            {
                result.Add(new GalleryArtworkEntry
                {
                    artworkId = collection.collectionId + "_key_art_preview",
                    title = "LEVEL KEY ART",
                    category = GalleryArtworkCategory.KeyArt,
                    description = "Temporary preview sourced from this level's win image. Replace or expand it from the collection ScriptableObject when final gallery artwork is ready.",
                    thumbnail = fallback,
                    fullImage = fallback,
                    availableWhenLevelDiscovered = true
                });
            }
        }

        return result;
    }

    private void CreateArtworkGrid(Transform parent, List<GalleryArtworkEntry> entries,
        GalleryCollectionDefinition collection)
    {
        RectTransform gridRoot = CreateSetRect("ArtworkCardGrid", parent);
        LayoutElement rootLayout = gridRoot.gameObject.AddComponent<LayoutElement>();
        rootLayout.preferredHeight = Mathf.Max(300f, Mathf.Ceil(entries.Count / 3f) * 270f);
        GridLayoutGroup grid = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(530f, 250f);
        grid.spacing = new Vector2(24f, 20f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        foreach (GalleryArtworkEntry entry in entries)
        {
            GalleryArtworkEntry captured = entry;
            CreateArtworkCard(gridRoot, entry, ResolveCover(collection), () => OpenArtwork(captured, collection));
        }
    }

    private void CreateArtworkCard(Transform parent, GalleryArtworkEntry entry, Sprite fallback, Action clicked)
    {
        Button card = CreateButton("ArtworkCard_" + SafeName(entry.artworkId), parent,
            string.Empty, Cyan, PanelRaised, clicked);
        card.navigation = new Navigation { mode = Navigation.Mode.None };
        LayoutElement layout = card.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = 530f;
        layout.preferredHeight = 260f;

        Image art = CreateImage("ArtworkThumbnail", card.transform, Color.white);
        art.sprite = entry.thumbnail != null ? entry.thumbnail :
            (entry.fullImage != null ? entry.fullImage : fallback);
        art.preserveAspect = true;
        SetRect(art.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 1f),
            new Vector2(8f, 0f), new Vector2(-8f, -8f));

        TMP_Text title = CreateText("ArtworkName", card.transform,
            string.IsNullOrWhiteSpace(entry.title) ? "UNTITLED ARTWORK" : entry.title.ToUpperInvariant(),
            20f, PrimaryText, TextAlignmentOptions.Left, true);
        SetRect(title.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.27f),
            new Vector2(16f, 2f), new Vector2(-16f, -2f));

        TMP_Text category = CreateText("ArtworkCategory", card.transform,
            entry.category.ToString().ToUpperInvariant(), 13f, Cyan, TextAlignmentOptions.Right, true);
        SetRect(category.rectTransform, new Vector2(0.62f, 0f), new Vector2(1f, 0.27f),
            new Vector2(0f, 2f), new Vector2(-16f, -2f));
    }

    private void CreateSectionHeading(Transform parent, string label)
    {
        TMP_Text heading = CreateText("Section_" + SafeName(label), parent, label, 24f,
            Red, TextAlignmentOptions.Left, true);
        LayoutElement layout = heading.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 48f;
        layout.minHeight = 48f;
    }

    private List<GalleryEnvironmentPresentation> GetEnvironmentPresentations(
        GalleryCollectionDefinition collection)
    {
        List<GalleryEnvironmentPresentation> result = new List<GalleryEnvironmentPresentation>();
        if (collection == null || collection.level == null || collection.level.stages == null)
            return result;

        HashSet<EnvironmentProfile> seen = new HashSet<EnvironmentProfile>();
        for (int i = 0; i < collection.level.stages.Count; i++)
        {
            LevelStage stage = collection.level.stages[i];
            if (stage == null || stage.environment == null || !seen.Add(stage.environment))
                continue;

            GalleryEnvironmentPresentation presentation = FindEnvironmentPresentation(
                collection, stage.environment);
            if (presentation == null)
            {
                presentation = new GalleryEnvironmentPresentation
                {
                    displayName = stage.environment.name,
                    environmentProfile = stage.environment
                };
            }
            result.Add(presentation);
        }

        if (collection.environmentPresentations != null)
        {
            foreach (GalleryEnvironmentPresentation presentation in collection.environmentPresentations)
            {
                if (presentation == null || presentation.environmentProfile == null ||
                    !seen.Add(presentation.environmentProfile))
                    continue;
                result.Add(presentation);
            }
        }

        return result;
    }

    private GalleryEnvironmentPresentation FindEnvironmentPresentation(
        GalleryCollectionDefinition collection, EnvironmentProfile profile)
    {
        if (collection == null || collection.environmentPresentations == null || profile == null)
            return null;

        return collection.environmentPresentations.FirstOrDefault(
            item => item != null && item.environmentProfile == profile);
    }

    private void CreateEnvironmentGrid(Transform parent,
        List<GalleryEnvironmentPresentation> environments,
        GalleryCollectionDefinition collection)
    {
        RectTransform gridRoot = CreateSetRect("EnvironmentCardGrid", parent);
        LayoutElement rootLayout = gridRoot.gameObject.AddComponent<LayoutElement>();
        rootLayout.preferredHeight = Mathf.Max(240f, Mathf.Ceil(environments.Count / 3f) * 240f);
        GridLayoutGroup grid = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(530f, 220f);
        grid.spacing = new Vector2(24f, 20f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;

        foreach (GalleryEnvironmentPresentation environment in environments)
        {
            GalleryEnvironmentPresentation captured = environment;
            Button card = CreateButton("EnvironmentCard", gridRoot, string.Empty,
                Cyan, PanelRaised, () => OpenEnvironment(collection, captured));
            card.navigation = new Navigation { mode = Navigation.Mode.None };
            LayoutElement layout = card.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = 530f;
            layout.preferredHeight = 220f;

            Sprite cover = captured.compositeImage != null
                ? captured.compositeImage
                : ResolveCover(collection);
            Image image = CreateImage("EnvironmentPreview", card.transform, Color.white);
            image.sprite = cover;
            image.preserveAspect = true;
            SetRect(image.rectTransform, new Vector2(0f, 0f), new Vector2(0.47f, 1f),
                new Vector2(8f, 8f), new Vector2(-4f, -8f));

            string titleText = !string.IsNullOrWhiteSpace(captured.displayName)
                ? captured.displayName
                : (captured.environmentProfile != null ? captured.environmentProfile.name : "ENVIRONMENT");
            TMP_Text title = CreateText("EnvironmentName", card.transform,
                titleText.ToUpperInvariant(), 20f, PrimaryText, TextAlignmentOptions.Left, true);
            SetRect(title.rectTransform, new Vector2(0.50f, 0.5f), new Vector2(1f, 1f),
                new Vector2(8f, 0f), new Vector2(-12f, -8f));
            TMP_Text action = CreateText("EnvironmentAction", card.transform,
                "INSPECT LAYERS  →", 14f, Cyan, TextAlignmentOptions.Left, true);
            SetRect(action.rectTransform, new Vector2(0.50f, 0f), new Vector2(1f, 0.5f),
                new Vector2(8f, 8f), new Vector2(-12f, 0f));
        }
    }

    private void OpenArtwork(GalleryArtworkEntry entry, GalleryCollectionDefinition collection)
    {
        if (entry == null)
            return;

        selectedArtwork = entry;
        selectedCollection = collection;
        selectedProcessSteps = entry.processSteps ?? new List<GalleryProcessStep>();
        currentView = GalleryView.Artwork;
        SetActiveView(artworkPanel);
        SetHeader(entry.title.ToUpperInvariant(), "ARTWORK VIEWER  /  INSPECT THE IMAGE", "BACK");

        Image image = artworkPanel.transform.Find("ArtworkPreviewFrame/FullArtwork")?.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = entry.fullImage != null ? entry.fullImage :
                (entry.thumbnail != null ? entry.thumbnail : ResolveCover(collection));
            image.preserveAspect = true;
            image.color = image.sprite != null ? Color.white : new Color(0.18f, 0.20f, 0.24f, 1f);
        }

        TMP_Text title = artworkPanel.transform.Find("ArtworkInformation/ArtworkTitle")?.GetComponent<TMP_Text>();
        TMP_Text category = artworkPanel.transform.Find("ArtworkInformation/ArtworkCategory")?.GetComponent<TMP_Text>();
        TMP_Text description = artworkPanel.transform.Find("ArtworkInformation/ArtworkDescription")?.GetComponent<TMP_Text>();
        if (title != null) title.text = entry.title;
        if (category != null) category.text = entry.category.ToString().ToUpperInvariant();
        if (description != null)
        {
            string copy = string.IsNullOrWhiteSpace(entry.description)
                ? "Artwork information can be added to this entry in its Gallery ScriptableObject."
                : entry.description;
            description.text = copy;
        }

        Transform processButton = artworkPanel.transform.Find("ArtworkInformation/BehindTheArtButton");
        if (processButton != null)
            processButton.gameObject.SetActive(selectedProcessSteps.Count > 0);

        GalleryImageZoom zoom = image != null ? image.GetComponent<GalleryImageZoom>() : null;
        if (zoom != null)
            zoom.ResetZoom();
    }

    private void OpenEnvironment(GalleryCollectionDefinition collection,
        GalleryEnvironmentPresentation presentation)
    {
        if (collection == null || presentation == null || presentation.environmentProfile == null)
            return;
        if (!IsCompleted(collection.level))
            return;

        selectedCollection = collection;
        selectedEnvironmentPresentation = presentation;
        selectedEnvironmentProfile = presentation.environmentProfile;
        selectedLayerIndex = -1;
        currentView = GalleryView.Environment;
        SetActiveView(environmentPanel);
        SetHeader("ENVIRONMENT LAB", collection.displayName.ToUpperInvariant() + "  /  PARALLAX STUDY", "BACK");
        RefreshEnvironmentLayer();
    }

    private void SelectEnvironmentLayer(int layerIndex)
    {
        selectedLayerIndex = Mathf.Clamp(layerIndex, -1, 3);
        RefreshEnvironmentLayer();
    }

    private void RefreshEnvironmentLayer()
    {
        if (selectedEnvironmentProfile == null || selectedEnvironmentPresentation == null)
            return;

        EnvironmentLayerConfig config = GetEnvironmentLayer(selectedEnvironmentProfile, selectedLayerIndex);
        Sprite previewSprite = GetEnvironmentLayerSprite(selectedEnvironmentPresentation, selectedLayerIndex);
        bool usingCollectionFallback = false;
        if (previewSprite == null && config != null)
            previewSprite = TryCreateSpriteFromFirstMaterial(config);
        if (previewSprite == null)
        {
            previewSprite = ResolveCover(selectedCollection);
            usingCollectionFallback = true;
        }

        Image image = environmentPanel.transform.Find("EnvironmentPreviewFrame/EnvironmentLayerPreview")?.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = previewSprite;
            image.preserveAspect = true;
            image.color = previewSprite != null ? Color.white : new Color(0.12f, 0.16f, 0.21f, 1f);
        }
        environmentPreviewZoom?.ResetZoom();
        RefreshEnvironmentLayerButtons();

        TMP_Text title = environmentPanel.transform.Find("EnvironmentDetails/EnvironmentTitle")?.GetComponent<TMP_Text>();
        TMP_Text metadata = environmentPanel.transform.Find("EnvironmentDetails/EnvironmentMetadata")?.GetComponent<TMP_Text>();
        string[] layerTitles = { "FINAL COMPOSITE", "BACKGROUND", "PARALLAX LAYER 01", "PARALLAX LAYER 02", "PARALLAX LAYER 03" };
        if (title != null)
            title.text = selectedEnvironmentProfile.name.ToUpperInvariant() + "  /  " + layerTitles[selectedLayerIndex + 1];

        if (metadata != null)
        {
            string materials = selectedLayerIndex < 0
                ? "The final composed environment image."
                : (config != null && config.materials != null && config.materials.Length > 0
                    ? string.Join("\n", config.materials.Where(m => m != null).Select(m => "• " + m.name))
                    : "No materials assigned to this layer.");
            string speed = config != null ? config.speed.ToString("0.00") : "N/A";
            string direction = config != null ? config.direction.ToString() : "N/A";
            string note = !string.IsNullOrWhiteSpace(selectedEnvironmentPresentation.curatorNote)
                ? "\n\n" + selectedEnvironmentPresentation.curatorNote
                : "";
            metadata.text = "PREVIEW STATUS  " + GetEnvironmentLayerStatus(selectedLayerIndex) +
                "\n\nMATERIAL SEQUENCE\n" + materials +
                "\n\nSCROLL SPEED  " + speed +
                "\nDIRECTION  " + direction + note +
                (usingCollectionFallback
                    ? "\n\nPREVIEW PLACEHOLDER — assign a layer Sprite in GalleryCollectionDefinition."
                    : "");
        }
    }


    private void RefreshEnvironmentLayerButtons()
    {
        string[] names = { "FINAL COMPOSITE", "BACKGROUND", "LAYER 01", "LAYER 02", "LAYER 03" };
        for (int buttonIndex = 0; buttonIndex < 5; buttonIndex++)
        {
            int layerIndex = buttonIndex - 1;
            Button button = environmentPanel.transform.Find("EnvironmentDetails/LayerButton_" + buttonIndex)
                ?.GetComponent<Button>();
            if (button == null)
                continue;

            string status = GetEnvironmentLayerStatus(layerIndex);
            bool hasData = layerIndex < 0 ||
                GetEnvironmentLayer(selectedEnvironmentProfile, layerIndex) != null ||
                GetEnvironmentLayerSprite(selectedEnvironmentPresentation, layerIndex) != null;
            button.interactable = hasData;

            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                label.text = names[buttonIndex] + "  /  " + status;
                label.fontSize = 14f;
                label.color = !hasData ? SecondaryText :
                    (selectedLayerIndex == layerIndex ? Background : PrimaryText);
            }

            Image buttonImage = button.GetComponent<Image>();
            if (buttonImage != null)
                buttonImage.color = Color.white;

            Color normalColor = selectedLayerIndex == layerIndex ? Cyan : PanelRaised;
            Color highlightedColor = selectedLayerIndex == layerIndex
                ? new Color(Mathf.Clamp01(Cyan.r + 0.08f), Mathf.Clamp01(Cyan.g + 0.08f), Mathf.Clamp01(Cyan.b + 0.08f), 1f)
                : new Color(Mathf.Clamp01(PanelRaised.r + 0.08f), Mathf.Clamp01(PanelRaised.g + 0.08f), Mathf.Clamp01(PanelRaised.b + 0.08f), 1f);
            ColorBlock colors = button.colors;
            colors.normalColor = normalColor;
            colors.highlightedColor = highlightedColor;
            colors.selectedColor = highlightedColor;
            colors.pressedColor = Red;
            colors.disabledColor = new Color(PanelRaised.r, PanelRaised.g, PanelRaised.b, 0.45f);
            button.colors = colors;
        }
    }

    private string GetEnvironmentLayerStatus(int layerIndex)
    {
        if (layerIndex < 0)
            return selectedEnvironmentPresentation != null && selectedEnvironmentPresentation.compositeImage != null
                ? "IMAGE"
                : (ResolveCover(selectedCollection) != null ? "LEVEL PREVIEW" : "NO IMAGE");

        Sprite overrideSprite = GetEnvironmentLayerSprite(selectedEnvironmentPresentation, layerIndex);
        if (overrideSprite != null)
            return "IMAGE READY";

        EnvironmentLayerConfig config = GetEnvironmentLayer(selectedEnvironmentProfile, layerIndex);
        if (config == null)
            return "NOT CONFIGURED";

        int materialCount = config.materials != null ? config.materials.Count(m => m != null) : 0;
        if (materialCount == 0)
            return "NO MATERIALS";

        bool hasTexture = config.materials.Any(m => m != null && m.mainTexture is Texture2D);
        return hasTexture ? materialCount + (materialCount == 1 ? " MATERIAL" : " MATERIALS") : "DATA ONLY";
    }

    private EnvironmentLayerConfig GetEnvironmentLayer(EnvironmentProfile profile, int index)
    {
        if (profile == null || index < 0)
            return null;
        switch (index)
        {
            case 0: return profile.background;
            case 1: return profile.layer1;
            case 2: return profile.layer2;
            default: return profile.layer3;
        }
    }

    private Sprite GetEnvironmentLayerSprite(GalleryEnvironmentPresentation presentation, int index)
    {
        if (presentation == null)
            return null;
        if (index < 0)
            return presentation.compositeImage;
        switch (index)
        {
            case 0: return presentation.backgroundImage;
            case 1: return presentation.layer1Image;
            case 2: return presentation.layer2Image;
            default: return presentation.layer3Image;
        }
    }

    private Sprite TryCreateSpriteFromFirstMaterial(EnvironmentLayerConfig config)
    {
        if (config == null || config.materials == null || config.materials.Length == 0)
            return null;

        for (int i = 0; i < config.materials.Length; i++)
        {
            Material material = config.materials[i];
            Texture2D texture = material != null ? material.mainTexture as Texture2D : null;
            if (texture == null)
                continue;

            Sprite sprite = Sprite.Create(texture, new UnityEngine.Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100f);
            generatedSprites.Add(sprite);
            return sprite;
        }
        return null;
    }

    private void ShowProcessViewer()
    {
        if (selectedArtwork == null || selectedProcessSteps == null || selectedProcessSteps.Count == 0)
            return;

        currentView = GalleryView.Process;
        SetActiveView(processPanel);
        SetHeader("BEHIND THE ART", selectedArtwork.title.ToUpperInvariant() + "  /  PRODUCTION NOTES", "BACK");

        Transform content = processPanel.transform.Find("ProcessStepsScroll/Viewport/Content");
        if (content == null)
            return;
        ClearChildren(content);

        foreach (GalleryProcessStep step in selectedProcessSteps)
        {
            if (step == null)
                continue;
            CreateProcessStepCard(content, step);
        }
    }

    private void CreateProcessStepCard(Transform parent, GalleryProcessStep step)
    {
        Image card = CreateImage("ProcessStepCard", parent, Panel);
        LayoutElement cardLayout = card.gameObject.AddComponent<LayoutElement>();
        cardLayout.preferredHeight = 250f;
        cardLayout.minHeight = 220f;

        if (step.image != null)
        {
            Image image = CreateImage("StepImage", card.transform, Color.white);
            image.sprite = step.image;
            image.preserveAspect = true;
            SetRect(image.rectTransform, new Vector2(0f, 0f), new Vector2(0.38f, 1f),
                new Vector2(8f, 8f), new Vector2(-6f, -8f));
        }

        RectTransform textRoot = CreateSetRect("StepText", card.transform);
        SetRect(textRoot, new Vector2(step.image != null ? 0.40f : 0.04f, 0f), new Vector2(1f, 1f),
            new Vector2(8f, 12f), new Vector2(-16f, -12f));
        TMP_Text stage = CreateText("StepStage", textRoot,
            step.stage.ToString().Replace("InGame", "In-Game").ToUpperInvariant(), 15f,
            Cyan, TextAlignmentOptions.Left, true);
        SetRect(stage.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -4f), new Vector2(0f, -34f));
        TMP_Text title = CreateText("StepTitle", textRoot, step.title, 24f, PrimaryText,
            TextAlignmentOptions.Left, true);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -38f), new Vector2(0f, -82f));
        TMP_Text description = CreateText("StepDescription", textRoot, step.description, 17f,
            SecondaryText, TextAlignmentOptions.TopLeft, false);
        SetRect(description.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -90f));
    }

    private void CreateEmptyState(Transform parent, string title, string description)
    {
        Image box = CreateImage("EmptyState", parent, Panel);
        LayoutElement layout = box.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 190f;
        layout.minHeight = 150f;
        TMP_Text titleText = CreateText("EmptyTitle", box.transform, title, 22f, Amber,
            TextAlignmentOptions.Center, true);
        SetRect(titleText.rectTransform, new Vector2(0.05f, 0.5f), new Vector2(0.95f, 1f),
            new Vector2(0f, 0f), new Vector2(0f, -65f));
        TMP_Text descriptionText = CreateText("EmptyDescription", box.transform, description, 16f,
            SecondaryText, TextAlignmentOptions.Center, false);
        SetRect(descriptionText.rectTransform, new Vector2(0.05f, 0f), new Vector2(0.95f, 0.5f),
            new Vector2(0f, 8f), new Vector2(0f, -4f));
    }

    private void SetActiveView(GameObject active)
    {
        homePanel.SetActive(active == homePanel);
        collectionPanel.SetActive(active == collectionPanel);
        artworkPanel.SetActive(active == artworkPanel);
        environmentPanel.SetActive(active == environmentPanel);
        processPanel.SetActive(active == processPanel);
        conceptsPanel.SetActive(active == conceptsPanel);
    }

    private void SetHeader(string title, string subtitle, string backLabel)
    {
        if (headerTitle != null) headerTitle.text = title;
        if (headerSubtitle != null) headerSubtitle.text = subtitle;
        if (backButtonText != null)
        {
            backButtonText.text = string.Equals(backLabel, "EXIT", StringComparison.OrdinalIgnoreCase)
                ? "EXIT TO MENU"
                : "←  BACK";
            backButtonText.fontSize = string.Equals(backLabel, "EXIT", StringComparison.OrdinalIgnoreCase) ? 16f : 19f;
        }
        if (headerBackButton != null)
        {
            Image image = headerBackButton.GetComponent<Image>();
            if (image != null)
                image.color = Red;
            headerBackButton.interactable = true;
        }
    }

    private void RefreshProgressHeader()
    {
        if (headerProgress == null)
            return;
        int total = catalog != null && catalog.collections != null
            ? catalog.collections.Count(c => c != null && c.includeInArchive && c.level != null)
            : 0;
        int discovered = GetVisibleCollections().Count;
        headerProgress.text = discovered + " / " + total + " COLLECTIONS";
    }

    private void OnBackPressed()
    {
        if (fullscreenViewerPanel != null && fullscreenViewerPanel.activeSelf)
        {
            CloseFullscreenViewer();
            return;
        }

        switch (currentView)
        {
            case GalleryView.Home:
                ReturnToMenu();
                break;
            case GalleryView.Collection:
            case GalleryView.Concepts:
                ShowHome();
                break;
            case GalleryView.Artwork:
                if (selectedCollection != null)
                    OpenCollection(selectedCollection);
                else
                    ShowConceptArchive();
                break;
            case GalleryView.Environment:
                if (selectedCollection != null)
                    OpenCollection(selectedCollection);
                else
                    ShowHome();
                break;
            case GalleryView.Process:
                if (selectedArtwork != null)
                    OpenArtwork(selectedArtwork, selectedCollection);
                else
                    ShowHome();
                break;
        }
    }

    private bool isReturningToMenu;

    public void ReturnToMenu()
    {
        if (isReturningToMenu)
            return;

        if (string.IsNullOrWhiteSpace(menuSceneName))
        {
            Debug.LogError("[Gallery] Menu scene name is empty.", this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(menuSceneName))
        {
            Debug.LogError($"[Gallery] Menu scene '{menuSceneName}' is not in Build Settings.", this);
            return;
        }

        isReturningToMenu = true;

        // Reuse the project's established game-flow exit. This requests the
        // MainMenu_UiHandler to skip the initial splash and restore mode selection.
        if (GameManager.Instance != null)
        {
            Debug.Log(
                "[Gallery] Returning through GameManager. The mode-selection menu will be restored.",
                this);
            GameManager.Instance.ExitToMainMenu();
            return;
        }

        // Defensive fallback for tests that launch Gallery without the game bootstrap.
        // In that unusual case the main menu may show its initial Press Any Key flow.
        Debug.LogWarning(
            "[Gallery] GameManager.Instance was not found. Loading Menu directly; " +
            "the initial Press Any Key flow may be shown.",
            this);
        SceneManager.LoadScene(menuSceneName);
    }

    private bool IsCompleted(Level_Scriptable level)
    {
        return level != null && ProgressionManager.Instance != null &&
            ProgressionManager.Instance.IsLevelCompleted(level);
    }

    private int GetStars(Level_Scriptable level)
    {
        return level != null && ProgressionManager.Instance != null
            ? ProgressionManager.Instance.GetStarsForLevel(level)
            : 0;
    }

    private Sprite ResolveCover(GalleryCollectionDefinition collection)
    {
        if (collection != null)
            return collection.ResolveCover(catalog != null ? catalog.placeholderImage : null);

        if (catalog != null && catalog.placeholderImage != null)
            return catalog.placeholderImage;

        // Reuse an existing level preview as a global temporary placeholder when no
        // dedicated catalog placeholder has been assigned yet.
        if (catalog != null && catalog.collections != null)
        {
            foreach (GalleryCollectionDefinition item in catalog.collections)
            {
                if (item != null && item.level != null && item.level.winLevelImage != null)
                    return item.level.winLevelImage;
            }
        }
        return null;
    }

    private void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            Destroy(parent.GetChild(i).gameObject);
    }

    private static string SafeName(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "Entry";
        return value.Replace(" ", "_").Replace("/", "_").Replace("\\", "_");
    }

    // ---------------------------------------------------------------------
    // UI helpers
    // ---------------------------------------------------------------------

    private RectTransform CreateSetRect(string objectName, Transform parent)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private Image CreateImage(string objectName, Transform parent, Color color)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private TMP_Text CreateText(string objectName, Transform parent, string value, float size,
        Color color, TextAlignmentOptions alignment, bool display)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        TMP_FontAsset font = null;
        if (theme != null)
            font = display ? theme.displayFont : theme.bodyFont;
        if (font != null)
            text.font = font;
        return text;
    }

    private Button CreateButton(string objectName, Transform parent, string label,
        Color accent, Color background, Action action)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = background;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = background;
        colors.highlightedColor = new Color(
            Mathf.Clamp01(background.r + 0.08f),
            Mathf.Clamp01(background.g + 0.08f),
            Mathf.Clamp01(background.b + 0.08f), 1f);
        colors.pressedColor = accent;
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(background.r, background.g, background.b, 0.45f);
        colors.colorMultiplier = 1f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        if (action != null)
            button.onClick.AddListener(() => action());

        if (!string.IsNullOrEmpty(label))
        {
            TMP_Text text = CreateText("Label", go.transform, label, 18f, PrimaryText,
                TextAlignmentOptions.Center, true);
            Stretch(text.rectTransform, 8f, 4f, -8f, -4f);
            text.fontSize = 18f;
            text.color = PrimaryText;
        }
        return button;
    }

    private ScrollRect CreateScrollView(string objectName, Transform parent)
    {
        GameObject root = new GameObject(objectName, typeof(RectTransform), typeof(ScrollRect));
        root.transform.SetParent(parent, false);
        ScrollRect scroll = root.GetComponent<ScrollRect>();

        GameObject viewportObject = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewportObject.transform.SetParent(root.transform, false);
        RectTransform viewport = viewportObject.GetComponent<RectTransform>();
        Stretch(viewport, 0f, 0f, 0f, 0f);
        viewportObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);

        RectTransform content = CreateSetRect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, 0f);

        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        return scroll;
    }

    private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(right, top);
    }

    private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
