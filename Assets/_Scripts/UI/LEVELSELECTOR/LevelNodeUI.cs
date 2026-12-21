using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum LevelNodeState
{
    Hidden,
    Unlocked,
    Completed,
    Current
}

public class LevelNodeUI : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private Level_Scriptable level;

    public Level_Scriptable Level => level;
    public Button InteractionButton => button;
    public bool IsMobileInteractable =>
        gameObject.activeInHierarchy &&
        button != null && button.isActiveAndEnabled && button.IsInteractable() &&
        currentState != LevelNodeState.Hidden;

    [Header("Background")]
    [Tooltip("Imagen de fondo que se muestra al seleccionar este nivel.")]
    [SerializeField] private Sprite backgroundSprite;
    public Sprite BackgroundSprite => backgroundSprite;

    [Header("UI")]
    [SerializeField] private Button button;
    [SerializeField] private TextMeshProUGUI levelNameText;
    [Tooltip("Opcional: borde o indicador visual que se activa cuando este nodo está seleccionado.")]
    [SerializeField] private GameObject selectionVisual;

    [Header("State Visuals")]
    [SerializeField] private Image currentVisual;
    [SerializeField] private Image completedVisual;

    [Header("Completion Time")]
    [SerializeField] private GameObject bestTimeRoot;
    [SerializeField] private TextMeshProUGUI bestTimeText;
    [SerializeField] private string bestTimePrefix = "BEST ";

    [Header("Stars")]
    [SerializeField] private GameObject starsRoot;
    [SerializeField] private List<Image> starImages = new List<Image>();
    [SerializeField] private Sprite fullStarSprite;
    [SerializeField] private Sprite emptyStarSprite;
    [Tooltip("Opcional. Si queda vacío, se utiliza Full Star (o el sprite original de cada estrella) con el tinte violeta.")]
    [SerializeField] private Sprite newGamePlusFullStarSprite;
    [SerializeField] private Color normalStarColor = Color.white;
    [SerializeField] private Color newGamePlusStarColor = new Color(0.66f, 0.39f, 0.96f, 1f);
    [SerializeField] private Color emptyStarColor = Color.white;

    [Header("New Game+ Star Overlay (Runtime Generated When Empty)")]
    [Tooltip("Opcional: asigná overlays manuales si preferís controlar su jerarquía desde el Inspector. Si está vacío, se crean como hijos de las estrellas doradas.")]
    [SerializeField] private List<Image> newGamePlusStarOverlayImages = new List<Image>();

    private readonly List<Sprite> originalStarSprites = new List<Sprite>();
    private LevelSelectManager manager;
    private LevelNodeState currentState;
    private CampaignMode displayedCampaignMode = CampaignMode.Story;
    private bool showNewGamePlusOverlay;

    private void Reset()
    {
        button = GetComponent<Button>();
        if (button == null)
            button = GetComponentInChildren<Button>(true);
    }

    public void Initialize(LevelSelectManager levelSelectManager)
    {
        manager = levelSelectManager;

        if (button == null)
            button = GetComponent<Button>();
        if (button == null)
            button = GetComponentInChildren<Button>(true);

        if (button != null)
        {
            button.onClick.RemoveListener(OnPressed);
            button.onClick.AddListener(OnPressed);
        }

        if (levelNameText != null && level != null)
            levelNameText.text = level.LevelID;

        CacheStarImagesIfNeeded();
        CacheNewGamePlusOverlayImagesIfNeeded();
        SetSelected(false);
        RefreshProgress(displayedCampaignMode, false);
    }

    /// <summary>Compatibility overload for callers that do not pass a campaign explicitly.</summary>
    public void SetState(LevelNodeState state)
    {
        CampaignMode mode = ProgressionManager.Instance != null
            ? ProgressionManager.Instance.ActiveCampaignMode
            : CampaignMode.Story;
        SetState(state, mode, mode == CampaignMode.NewGamePlus);
    }

    public void SetState(LevelNodeState state, CampaignMode campaignMode, bool showNgPlusOverlay)
    {
        currentState = state;
        displayedCampaignMode = campaignMode;
        showNewGamePlusOverlay = showNgPlusOverlay;

        bool isHidden = state == LevelNodeState.Hidden;
        gameObject.SetActive(!isHidden);

        if (isHidden)
        {
            SetSelected(false);
            SetOverlayVisibility();
            return;
        }

        if (button != null)
        {
            button.interactable =
                state == LevelNodeState.Unlocked ||
                state == LevelNodeState.Completed ||
                state == LevelNodeState.Current;
        }

        if (currentVisual != null)
        {
            currentVisual.enabled =
                state == LevelNodeState.Current ||
                state == LevelNodeState.Completed ||
                state == LevelNodeState.Unlocked;
        }

        if (completedVisual != null)
            completedVisual.enabled = state == LevelNodeState.Completed;

        RefreshProgress(campaignMode, showNgPlusOverlay);
    }

    public void SetSelected(bool selected)
    {
        if (selectionVisual != null)
            selectionVisual.SetActive(selected);

        // Keep the existing node artwork unchanged. Selection uses selectionVisual.
    }

    public void RefreshProgress()
    {
        RefreshProgress(displayedCampaignMode, showNewGamePlusOverlay);
    }

    public void RefreshProgress(CampaignMode campaignMode, bool showNgPlusOverlay)
    {
        displayedCampaignMode = campaignMode;
        showNewGamePlusOverlay = showNgPlusOverlay;

        if (level == null || ProgressionManager.Instance == null)
        {
            SetStars(0, 0, showNgPlusOverlay);
            SetBestTimeVisible(false);
            return;
        }

        ProgressionManager progression = ProgressionManager.Instance;
        bool storyCompleted = progression.IsLevelCompleted(level, CampaignMode.Story);
        bool newGamePlusCompleted = progression.IsLevelCompleted(level, CampaignMode.NewGamePlus);

        int normalBestStars = storyCompleted
            ? progression.GetStarsForCampaign(level, CampaignMode.Story)
            : 0;
        int newGamePlusBestStars = newGamePlusCompleted
            ? progression.GetStarsForCampaign(level, CampaignMode.NewGamePlus)
            : 0;

        // Gold is always the base layer. Violet is an additional overlay and only appears
        // while the player is browsing the NG+ campaign.
        SetStars(normalBestStars, newGamePlusBestStars, showNgPlusOverlay);
        SetBestTimeVisible(false);
    }

    private void CacheStarImagesIfNeeded()
    {
        if (starImages == null)
            starImages = new List<Image>();

        starImages.RemoveAll(image => image == null);
        if (starImages.Count == 0 && starsRoot != null)
        {
            // The existing LevelSelector scene has five direct Star children under each StarsRoot.
            for (int i = 0; i < starsRoot.transform.childCount; i++)
            {
                Transform child = starsRoot.transform.GetChild(i);
                if (child.name == "NewGamePlusOverlay")
                    continue;

                Image image = child.GetComponent<Image>();
                if (image == null)
                    image = child.GetComponentInChildren<Image>(true);

                if (image != null && !starImages.Contains(image))
                    starImages.Add(image);
            }

            if (starImages.Count == 0)
            {
                Image[] nestedImages = starsRoot.GetComponentsInChildren<Image>(true);
                foreach (Image image in nestedImages)
                {
                    if (image != null && image.transform.parent == starsRoot.transform && !starImages.Contains(image))
                        starImages.Add(image);
                }
            }
        }

        originalStarSprites.Clear();
        foreach (Image star in starImages)
            originalStarSprites.Add(star != null ? star.sprite : null);

        if (starImages.Count > 0)
        {
            Debug.Log(
                $"[LevelNodeUI] {level?.LevelID ?? name}: detectadas " +
                $"{starImages.Count} imágenes de estrellas.", this);
        }
        else
        {
            Debug.LogWarning(
                $"[LevelNodeUI] {level?.LevelID ?? name}: no se encontraron imágenes bajo StarsRoot.", this);
        }
    }

    private void CacheNewGamePlusOverlayImagesIfNeeded()
    {
        if (newGamePlusStarOverlayImages == null)
            newGamePlusStarOverlayImages = new List<Image>();

        while (newGamePlusStarOverlayImages.Count < starImages.Count)
            newGamePlusStarOverlayImages.Add(null);

        for (int i = 0; i < starImages.Count; i++)
        {
            Image baseStar = starImages[i];
            if (baseStar == null)
            {
                newGamePlusStarOverlayImages[i] = null;
                continue;
            }

            Image overlay = newGamePlusStarOverlayImages[i];
            if (overlay == null)
            {
                Transform existing = baseStar.transform.Find("NewGamePlusOverlay");
                if (existing != null)
                    overlay = existing.GetComponent<Image>();
            }

            if (overlay == null)
            {
                GameObject overlayObject = new GameObject(
                    "NewGamePlusOverlay",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image));
                overlayObject.transform.SetParent(baseStar.transform, false);
                overlayObject.transform.SetAsLastSibling();
                overlay = overlayObject.GetComponent<Image>();
            }

            if (overlay != null)
            {
                RectTransform rect = overlay.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;

                overlay.raycastTarget = false;
                overlay.preserveAspect = baseStar.preserveAspect;
                overlay.type = baseStar.type;
                overlay.fillMethod = baseStar.fillMethod;
                overlay.fillOrigin = baseStar.fillOrigin;
                overlay.fillClockwise = baseStar.fillClockwise;
                overlay.fillAmount = baseStar.fillAmount;
                overlay.sprite = GetFullStarSprite(i);
                overlay.color = newGamePlusStarColor;
                overlay.gameObject.SetActive(false);
            }

            newGamePlusStarOverlayImages[i] = overlay;
        }

        while (newGamePlusStarOverlayImages.Count > starImages.Count)
            newGamePlusStarOverlayImages.RemoveAt(newGamePlusStarOverlayImages.Count - 1);
    }

    private Sprite GetFullStarSprite(int index)
    {
        if (newGamePlusFullStarSprite != null)
            return newGamePlusFullStarSprite;
        if (fullStarSprite != null)
            return fullStarSprite;
        if (index >= 0 && index < originalStarSprites.Count)
            return originalStarSprites[index];
        return null;
    }

    private void SetStars(int normalStarCount, int newGamePlusStarCount, bool showNgPlusOverlay)
    {
        CacheStarImagesIfNeeded();
        CacheNewGamePlusOverlayImagesIfNeeded();

        if (starsRoot != null && !starsRoot.activeSelf)
            starsRoot.SetActive(true);

        int normalCount = Mathf.Clamp(normalStarCount, 0, starImages.Count);
        int newGamePlusCount = Mathf.Clamp(newGamePlusStarCount, 0, starImages.Count);

        for (int i = 0; i < starImages.Count; i++)
        {
            Image starImage = starImages[i];
            if (starImage == null)
                continue;

            bool earnedNormally = i < normalCount;
            starImage.gameObject.SetActive(true);

            if (fullStarSprite != null && emptyStarSprite != null)
            {
                starImage.sprite = earnedNormally ? fullStarSprite : emptyStarSprite;
                starImage.color = earnedNormally ? normalStarColor : emptyStarColor;
            }
            else if (earnedNormally)
            {
                starImage.sprite = GetFullStarSprite(i);
                starImage.color = normalStarColor;
            }
            else
            {
                starImage.gameObject.SetActive(false);
            }

            if (i < newGamePlusStarOverlayImages.Count)
            {
                Image overlay = newGamePlusStarOverlayImages[i];
                if (overlay != null)
                {
                    bool showViolet = showNgPlusOverlay && i < newGamePlusCount;
                    overlay.sprite = GetFullStarSprite(i);
                    overlay.color = newGamePlusStarColor;
                    overlay.gameObject.SetActive(showViolet);
                }
            }
        }
    }

    private void SetOverlayVisibility()
    {
        if (newGamePlusStarOverlayImages == null)
            return;

        foreach (Image overlay in newGamePlusStarOverlayImages)
            if (overlay != null)
                overlay.gameObject.SetActive(false);
    }

    private void RefreshBestTime(bool isCompleted)
    {
        if (!isCompleted || level == null || ProgressionManager.Instance == null)
        {
            SetBestTimeVisible(false);
            return;
        }

        if (!ProgressionManager.Instance.TryGetBestLevelTime(level, out float bestTime))
        {
            SetBestTimeVisible(false);
            return;
        }

        SetBestTimeVisible(true);
        if (bestTimeText != null)
            bestTimeText.text = bestTimePrefix + FormatTime(bestTime);
    }

    private void SetBestTimeVisible(bool visible)
    {
        if (bestTimeRoot != null)
        {
            bestTimeRoot.SetActive(visible);
            return;
        }

        if (bestTimeText != null)
            bestTimeText.gameObject.SetActive(visible);
    }

    private string FormatTime(float totalSeconds)
    {
        totalSeconds = Mathf.Max(0f, totalSeconds);
        int minutes = Mathf.FloorToInt(totalSeconds / 60f);
        int seconds = Mathf.FloorToInt(totalSeconds % 60f);
        int centiseconds = Mathf.FloorToInt(totalSeconds * 100f) % 100;
        return string.Format("{0:00}:{1:00}.{2:00}", minutes, seconds, centiseconds);
    }

    private void OnPressed()
    {
        if (level == null || manager == null)
            return;

        manager.SelectLevelForPreview(this);
    }
}
