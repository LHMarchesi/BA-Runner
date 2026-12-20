using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// Data-driven BA RUNNER Survival Shop.
/// Product identity, copy, icons, prices and tier presentation are read from
/// SurvivalShopCatalog ScriptableObjects. Player data is accessed only through
/// SurvivalShopManager and StarCurrencyManager.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalShopUIController : MonoBehaviour
{
    private enum ShopCategory { Engine, Defense, Utility, Garage }

    private static class Theme
    {
        public static readonly Color Overlay = Hex("05070B", 0.80f);
        public static readonly Color Frame = Hex("080B10", 0.97f);
        public static readonly Color Panel = Hex("111820", 0.98f);
        public static readonly Color PanelRaised = Hex("1A222B", 1f);
        public static readonly Color PanelSelected = Hex("202F38", 1f);
        public static readonly Color Border = Hex("59616A", 0.48f);
        public static readonly Color Red = Hex("F0202B");
        public static readonly Color RedDark = Hex("8F111C");
        public static readonly Color Cyan = Hex("22D3CF");
        public static readonly Color Amber = Hex("E9B94E");
        public static readonly Color White = Hex("F3F1EA");
        public static readonly Color Muted = Hex("A4ADB5");
        public static readonly Color Green = Hex("83D6A8");
        public static readonly Color Error = Hex("FF7777");

        private static Color Hex(string value, float alpha = 1f)
        {
            ColorUtility.TryParseHtmlString("#" + value, out Color color);
            color.a = alpha;
            return color;
        }
    }

    [Header("BA RUNNER Typography")]
    [SerializeField] private TMP_FontAsset jerseyFontAsset;
    [SerializeField] private TMP_FontAsset bodyFontAsset;

    private SurvivalShopManager shopManager;
    private StarCurrencyManager currencyManager;
    private TMP_FontAsset displayFont;
    private TMP_FontAsset readableFont;
    private bool built;

    private ShopCategory selectedCategory = ShopCategory.Engine;
    private SurvivalEquipmentId selectedEquipment = SurvivalEquipmentId.TurboIgnition;
    private SurvivalCarColorId selectedColor = SurvivalCarColorId.Original;
    private bool hasSelectedProduct;

    private RectTransform cardContent;
    private RectTransform cardViewport;
    private ScrollRect cardScrollRect;
    private TMP_Text listCountLabel;
    private TMP_Text balanceLabel;
    private TMP_Text detailTitle;
    private TMP_Text detailSubtitle;
    private TMP_Text detailOwned;
    private TMP_Text detailDescription;
    private TMP_Text tierHeading;
    private TMP_Text tierDescription;
    private TMP_Text priceLabel;
    private TMP_Text feedbackLabel;
    private TMP_Text detailIconFallback;
    private Image detailIconFrame;
    private Image detailIcon;
    private Button primaryActionButton;
    private TMP_Text primaryActionLabel;
    private Button equipActionButton;
    private TMP_Text equipActionLabel;
    private GameObject actionStatusRoot;
    private TMP_Text actionStatusLabel;
    private TMP_Text engineLoadoutLabel;
    private TMP_Text defenseLoadoutLabel;
    private TMP_Text utilityLoadoutLabel;

    private readonly List<Button> categoryButtons = new List<Button>();
    private readonly List<TMP_Text> categoryButtonLabels = new List<TMP_Text>();

    private const float CardHeight = 108f;
    private const float CardSpacing = 10f;

    private void Awake()
    {
        ResolveFonts();
        if (transform.Find("ShopFrame") != null)
        {
            BindGeneratedUI();
            built = true;
        }
        else
        {
            BuildUI();
        }
    }

    private void OnEnable()
    {
        EnsureManagers();
        Subscribe();
        RefreshAll();
    }

    private void OnDisable() => Unsubscribe();
    private void OnDestroy() => Unsubscribe();

    /// <summary>Editor installer calls this after replacing the generated hierarchy.</summary>
    public void BuildEditorLayout()
    {
        built = false;
        ResolveFonts();
        BuildUI();
    }

    public void FocusDefaultSelection()
    {
        if (EventSystem.current != null && categoryButtons.Count > 0 && categoryButtons[0] != null)
            EventSystem.current.SetSelectedGameObject(categoryButtons[0].gameObject);
    }

    public void RefreshAll()
    {
        if (!built)
            BuildUI();
        if (!built)
            return;

        EnsureManagers();
        EnsureSelectionForCategory();
        UpdateBalance();
        UpdateCategoryStyles();
        RefreshProductList();
        RefreshDetails();
        RefreshLoadout();
    }

    private void ResolveFonts()
    {
        if (bodyFontAsset == null)
            bodyFontAsset = TMP_Settings.defaultFontAsset;

        if (jerseyFontAsset == null)
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                if (fonts[i] != null && fonts[i].name.IndexOf("Jersey10", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    jerseyFontAsset = fonts[i];
                    break;
                }
            }
        }

        displayFont = jerseyFontAsset != null ? jerseyFontAsset : bodyFontAsset;
        readableFont = bodyFontAsset != null ? bodyFontAsset : displayFont;
    }

    private void EnsureManagers()
    {
        if (shopManager == null)
            shopManager = SurvivalShopManager.EnsureInstance();
        if (currencyManager == null)
            currencyManager = StarCurrencyManager.Instance;
    }

    private void Subscribe()
    {
        if (shopManager != null)
        {
            shopManager.ShopDataChanged -= OnShopDataChanged;
            shopManager.LoadoutChanged -= OnShopDataChanged;
            shopManager.CarColorChanged -= OnShopDataChanged;
            shopManager.ShopDataChanged += OnShopDataChanged;
            shopManager.LoadoutChanged += OnShopDataChanged;
            shopManager.CarColorChanged += OnShopDataChanged;
        }

        if (currencyManager != null)
        {
            currencyManager.BalanceChanged -= OnBalanceChanged;
            currencyManager.BalanceChanged += OnBalanceChanged;
        }
    }

    private void Unsubscribe()
    {
        if (shopManager != null)
        {
            shopManager.ShopDataChanged -= OnShopDataChanged;
            shopManager.LoadoutChanged -= OnShopDataChanged;
            shopManager.CarColorChanged -= OnShopDataChanged;
        }
        if (currencyManager != null)
            currencyManager.BalanceChanged -= OnBalanceChanged;
    }

    private void OnShopDataChanged() => RefreshAll();
    private void OnBalanceChanged(int value) => RefreshAll();

    // ---------------------------------------------------------------------
    // BA RUNNER visual construction
    // ---------------------------------------------------------------------

    private void BuildUI()
    {
        if (built)
            return;

        ResolveFonts();
        if (readableFont == null)
        {
            Debug.LogError("[Survival Shop UI] No TMP font asset was found. Import TMP Essential Resources or assign a body font.", this);
            return;
        }

        Image overlay = CreateImage("ScreenBackground", transform, Theme.Overlay,
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        overlay.raycastTarget = true;

        RectTransform frame = CreateImage("ShopFrame", transform, Theme.Frame,
            new Vector2(0.025f, 0.035f), new Vector2(0.975f, 0.965f),
            Vector2.zero, Vector2.zero).rectTransform;

        CreateImage("TopRedRail", frame, Theme.Red,
            new Vector2(0f, 0.985f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        CreateImage("LeftCyanRail", frame, Theme.Cyan,
            new Vector2(0f, 0.04f), new Vector2(0.0035f, 0.985f), Vector2.zero, Vector2.zero);
        CreateImage("HeaderDivider", frame, Theme.Border,
            new Vector2(0.025f, 0.875f), new Vector2(0.975f, 0.878f), Vector2.zero, Vector2.zero);

        BuildHeader(frame);
        BuildCategories(frame);
        BuildProductList(frame);
        BuildDetails(frame);
        BuildLoadoutFooter(frame);

        built = true;
        WireUIEvents();
    }

    private void BuildHeader(RectTransform parent)
    {
        CreateDisplayText("BrandLabel", parent, "BUNKER 26", 19, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.03f, 0.935f), new Vector2(0.20f, 0.985f));

        CreateDisplayText("ShopTitle", parent, "SURVIVAL GARAGE", 38, Theme.Red,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.03f, 0.885f), new Vector2(0.49f, 0.95f));

        CreateText("ShopSubtitle", parent, "EQUIPMENT / UPGRADES   //   FIELD SUPPLY", 12, Theme.Muted,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.50f, 0.90f), new Vector2(0.74f, 0.96f));

        RectTransform balance = CreateImage("BalancePill", parent, Hex("D8D5CE"),
            new Vector2(0.755f, 0.905f), new Vector2(0.90f, 0.975f),
            Vector2.zero, Vector2.zero).rectTransform;
        balanceLabel = CreateText("StarBalance", balance, "+  STARS: 0", 18, Theme.Frame,
            TextAlignmentOptions.Center, new Vector2(0.03f, 0f), new Vector2(0.97f, 1f));

        Button back = CreateButton("BackToSurvivalButton", parent, "BACK  ◀", Theme.Red,
            new Vector2(0.915f, 0.905f), new Vector2(0.975f, 0.975f), 18, Theme.White);
        back.onClick.AddListener(HandleBackPressed);
    }

    private void BuildCategories(RectTransform parent)
    {
        string[] labels = { "ENGINE", "DEFENSE", "UTILITY", "GARAGE" };
        ShopCategory[] categories = { ShopCategory.Engine, ShopCategory.Defense, ShopCategory.Utility, ShopCategory.Garage };
        const float gap = 0.012f;
        float width = (0.95f - gap * 3f) / 4f;

        for (int i = 0; i < labels.Length; i++)
        {
            float x = 0.025f + i * (width + gap);
            Button button = CreateButton("Category_" + labels[i], parent, labels[i], Theme.PanelRaised,
                new Vector2(x, 0.795f), new Vector2(x + width, 0.865f), 20, Theme.Muted);
            ShopCategory category = categories[i];
            button.onClick.AddListener(() => SetCategory(category));
            categoryButtons.Add(button);
            categoryButtonLabels.Add(button.GetComponentInChildren<TMP_Text>());
        }
    }

    private void BuildProductList(RectTransform parent)
    {
        RectTransform panel = CreateImage("ProductListPanel", parent, Theme.Panel,
            new Vector2(0.025f, 0.155f), new Vector2(0.355f, 0.775f),
            Vector2.zero, Vector2.zero).rectTransform;
        CreateImage("ListRedRail", panel, Theme.Red,
            new Vector2(0f, 0f), new Vector2(0.008f, 1f), Vector2.zero, Vector2.zero);
        CreateDisplayText("ProductListHeading", panel, "INVENTORY", 23, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.045f, 0.91f), new Vector2(0.72f, 0.99f));
        listCountLabel = CreateText("ProductCount", panel, "00 ITEMS", 12, Theme.Cyan,
            TextAlignmentOptions.MidlineRight,
            new Vector2(0.72f, 0.92f), new Vector2(0.96f, 0.985f));
        CreateImage("ListHeaderDivider", panel, Theme.Border,
            new Vector2(0.04f, 0.895f), new Vector2(0.96f, 0.899f), Vector2.zero, Vector2.zero);

        Image viewportImage = CreateImage("ProductViewport", panel, new Color(0, 0, 0, 0),
            new Vector2(0.035f, 0.035f), new Vector2(0.965f, 0.875f),
            Vector2.zero, Vector2.zero);
        viewportImage.raycastTarget = true;
        cardViewport = viewportImage.rectTransform;
        // RectMask2D clips the cards without relying on a transparent stencil Graphic.
        // This avoids the zero-alpha Mask mesh culling issue that can make the list appear empty.
        viewportImage.gameObject.AddComponent<RectMask2D>();

        cardContent = CreateRect("ProductContent", cardViewport,
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        cardContent.anchorMin = new Vector2(0f, 1f);
        cardContent.anchorMax = new Vector2(1f, 1f);
        cardContent.pivot = new Vector2(0.5f, 1f);
        cardContent.anchoredPosition = Vector2.zero;
        cardContent.sizeDelta = new Vector2(0f, 0f);

        cardScrollRect = viewportImage.gameObject.AddComponent<ScrollRect>();
        cardScrollRect.viewport = cardViewport;
        cardScrollRect.content = cardContent;
        cardScrollRect.horizontal = false;
        cardScrollRect.vertical = true;
        cardScrollRect.movementType = ScrollRect.MovementType.Clamped;
        cardScrollRect.scrollSensitivity = 42f;
    }

    private void BuildDetails(RectTransform parent)
    {
        RectTransform panel = CreateImage("ProductDetailsPanel", parent, Theme.PanelRaised,
            new Vector2(0.375f, 0.155f), new Vector2(0.975f, 0.775f),
            Vector2.zero, Vector2.zero).rectTransform;
        CreateImage("DetailCyanRail", panel, Theme.Cyan,
            new Vector2(0f, 0f), new Vector2(0.004f, 1f), Vector2.zero, Vector2.zero);

        RectTransform iconFrame = CreateImage("DetailIconFrame", panel, Theme.Panel,
            new Vector2(0.035f, 0.66f), new Vector2(0.245f, 0.96f),
            Vector2.zero, Vector2.zero).rectTransform;
        detailIconFrame = iconFrame.GetComponent<Image>();
        detailIcon = CreateImage("DetailIcon", iconFrame, Color.white,
            new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f),
            Vector2.zero, Vector2.zero);
        detailIcon.preserveAspect = true;
        detailIcon.raycastTarget = false;
        detailIconFallback = CreateDisplayText("DetailIconFallback", iconFrame, "—", 48, Theme.Cyan,
            TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
        detailIconFallback.raycastTarget = false;

        detailTitle = CreateDisplayText("DetailTitle", panel, "SELECT EQUIPMENT", 34, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.285f, 0.835f), new Vector2(0.965f, 0.97f));
        detailSubtitle = CreateText("DetailSubtitle", panel, "BUNKER 26 / EQUIPMENT", 14, Theme.Cyan,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.285f, 0.775f), new Vector2(0.965f, 0.85f));
        detailOwned = CreateDisplayText("DetailOwnedState", panel, "NOT OWNED", 18, Theme.Amber,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.285f, 0.705f), new Vector2(0.965f, 0.78f));

        CreateImage("DescriptionDivider", panel, Theme.Border,
            new Vector2(0.035f, 0.625f), new Vector2(0.965f, 0.629f), Vector2.zero, Vector2.zero);
        detailDescription = CreateText("ProductDescription", panel,
            "Select an item to inspect its description and upgrade path.", 17, Theme.White,
            TextAlignmentOptions.TopLeft,
            new Vector2(0.045f, 0.49f), new Vector2(0.955f, 0.615f));

        RectTransform tierPanel = CreateImage("NextTierPanel", panel, Theme.Panel,
            new Vector2(0.035f, 0.245f), new Vector2(0.965f, 0.455f),
            Vector2.zero, Vector2.zero).rectTransform;
        CreateImage("TierCyanAccent", tierPanel, Theme.Cyan,
            new Vector2(0f, 0f), new Vector2(0.006f, 1f), Vector2.zero, Vector2.zero);
        tierHeading = CreateDisplayText("NextTierHeading", tierPanel, "NEXT TIER / MK I", 20, Theme.Cyan,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.025f, 0.67f), new Vector2(0.97f, 0.97f));
        tierDescription = CreateText("NextTierDescription", tierPanel, "Tier description will appear here.",
            16, Theme.White, TextAlignmentOptions.TopLeft,
            new Vector2(0.025f, 0.08f), new Vector2(0.97f, 0.66f));

        priceLabel = CreateDisplayText("PriceLabel", panel, "NEXT UPGRADE: —", 18, Theme.Amber,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.045f, 0.16f), new Vector2(0.43f, 0.235f));
        feedbackLabel = CreateText("FeedbackLabel", panel, string.Empty, 13, Theme.Muted,
            TextAlignmentOptions.MidlineRight,
            new Vector2(0.45f, 0.16f), new Vector2(0.955f, 0.235f));

        primaryActionButton = CreateButton("PurchaseUpgradeButton", panel, "UNLOCK MK I", Theme.Red,
            new Vector2(0.045f, 0.035f), new Vector2(0.49f, 0.145f), 20, Theme.White);
        primaryActionLabel = primaryActionButton.GetComponentInChildren<TMP_Text>();
        equipActionButton = CreateButton("EquipButton", panel, "EQUIP", Theme.Cyan,
            new Vector2(0.51f, 0.035f), new Vector2(0.955f, 0.145f), 20, Theme.Frame);
        equipActionLabel = equipActionButton.GetComponentInChildren<TMP_Text>();

        actionStatusRoot = CreateImage("ActionStatus", panel, Theme.Panel,
            new Vector2(0.51f, 0.035f), new Vector2(0.955f, 0.145f),
            Vector2.zero, Vector2.zero).gameObject;
        actionStatusLabel = CreateDisplayText("ActionStatusLabel", actionStatusRoot.transform,
            "EQUIPPED", 20, Theme.Green, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
        actionStatusRoot.SetActive(false);
    }

    private void BuildLoadoutFooter(RectTransform parent)
    {
        RectTransform footer = CreateImage("CurrentLoadoutPanel", parent, Theme.Panel,
            new Vector2(0.025f, 0.035f), new Vector2(0.975f, 0.135f),
            Vector2.zero, Vector2.zero).rectTransform;
        CreateImage("LoadoutRedRail", footer, Theme.Red,
            new Vector2(0f, 0f), new Vector2(0.004f, 1f), Vector2.zero, Vector2.zero);
        CreateDisplayText("LoadoutHeading", footer, "ACTIVE LOADOUT", 18, Theme.Red,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.02f, 0.57f), new Vector2(0.16f, 0.95f));

        engineLoadoutLabel = CreateText("EngineLoadout", footer, "ENGINE / EMPTY", 14, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.18f, 0.14f), new Vector2(0.43f, 0.88f));
        defenseLoadoutLabel = CreateText("DefenseLoadout", footer, "DEFENSE / EMPTY", 14, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.46f, 0.14f), new Vector2(0.68f, 0.88f));
        utilityLoadoutLabel = CreateText("UtilityLoadout", footer, "UTILITY / EMPTY", 14, Theme.White,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.72f, 0.14f), new Vector2(0.98f, 0.88f));
    }

    // ---------------------------------------------------------------------
    // Bind persistent scene objects after opening Play Mode
    // ---------------------------------------------------------------------

    private void BindGeneratedUI()
    {
        ResolveFonts();
        Transform frame = transform.Find("ShopFrame");
        if (frame == null)
            return;

        balanceLabel = FindText(frame, "BalancePill/StarBalance");
        cardContent = FindRect(frame, "ProductListPanel/ProductViewport/ProductContent");
        Transform viewport = frame.Find("ProductListPanel/ProductViewport");
        cardViewport = viewport as RectTransform;
        cardScrollRect = viewport != null ? viewport.GetComponent<ScrollRect>() : null;
        listCountLabel = FindText(frame, "ProductListPanel/ProductCount");

        detailIconFrame = FindImage(frame, "ProductDetailsPanel/DetailIconFrame");
        detailIcon = FindImage(frame, "ProductDetailsPanel/DetailIconFrame/DetailIcon");
        detailIconFallback = FindText(frame, "ProductDetailsPanel/DetailIconFrame/DetailIconFallback");
        detailTitle = FindText(frame, "ProductDetailsPanel/DetailTitle");
        detailSubtitle = FindText(frame, "ProductDetailsPanel/DetailSubtitle");
        detailOwned = FindText(frame, "ProductDetailsPanel/DetailOwnedState");
        detailDescription = FindText(frame, "ProductDetailsPanel/ProductDescription");
        tierHeading = FindText(frame, "ProductDetailsPanel/NextTierPanel/NextTierHeading");
        tierDescription = FindText(frame, "ProductDetailsPanel/NextTierPanel/NextTierDescription");
        priceLabel = FindText(frame, "ProductDetailsPanel/PriceLabel");
        feedbackLabel = FindText(frame, "ProductDetailsPanel/FeedbackLabel");

        primaryActionButton = FindButton(frame, "ProductDetailsPanel/PurchaseUpgradeButton");
        primaryActionLabel = primaryActionButton != null ? primaryActionButton.GetComponentInChildren<TMP_Text>() : null;
        equipActionButton = FindButton(frame, "ProductDetailsPanel/EquipButton");
        equipActionLabel = equipActionButton != null ? equipActionButton.GetComponentInChildren<TMP_Text>() : null;
        Transform status = frame.Find("ProductDetailsPanel/ActionStatus");
        actionStatusRoot = status != null ? status.gameObject : null;
        actionStatusLabel = FindText(frame, "ProductDetailsPanel/ActionStatus/ActionStatusLabel");

        engineLoadoutLabel = FindText(frame, "CurrentLoadoutPanel/EngineLoadout");
        defenseLoadoutLabel = FindText(frame, "CurrentLoadoutPanel/DefenseLoadout");
        utilityLoadoutLabel = FindText(frame, "CurrentLoadoutPanel/UtilityLoadout");

        categoryButtons.Clear();
        categoryButtonLabels.Clear();
        string[] categoryNames = { "ENGINE", "DEFENSE", "UTILITY", "GARAGE" };
        for (int i = 0; i < categoryNames.Length; i++)
        {
            Button button = FindButton(frame, "Category_" + categoryNames[i]);
            if (button != null)
            {
                categoryButtons.Add(button);
                categoryButtonLabels.Add(button.GetComponentInChildren<TMP_Text>());
            }
        }

        WireUIEvents();
    }

    private void WireUIEvents()
    {
        Transform frame = transform.Find("ShopFrame");
        if (frame == null)
            return;

        Button back = FindButton(frame, "BackToSurvivalButton");
        if (back != null)
        {
            back.onClick.RemoveListener(HandleBackPressed);
            back.onClick.AddListener(HandleBackPressed);
        }

        ShopCategory[] categories = { ShopCategory.Engine, ShopCategory.Defense, ShopCategory.Utility, ShopCategory.Garage };
        for (int i = 0; i < categoryButtons.Count && i < categories.Length; i++)
        {
            ShopCategory category = categories[i];
            categoryButtons[i].onClick.RemoveAllListeners();
            categoryButtons[i].onClick.AddListener(() => SetCategory(category));
        }

        if (primaryActionButton != null)
        {
            primaryActionButton.onClick.RemoveAllListeners();
            primaryActionButton.onClick.AddListener(HandlePrimaryAction);
        }
        if (equipActionButton != null)
        {
            equipActionButton.onClick.RemoveAllListeners();
            equipActionButton.onClick.AddListener(HandleEquipAction);
        }
    }

    private void HandleBackPressed()
    {
        SurvivalShopScreenController flow = GetComponentInParent<SurvivalShopScreenController>();
        if (flow != null)
            flow.CloseShop();
    }

    // ---------------------------------------------------------------------
    // Category and product selection
    // ---------------------------------------------------------------------

    private void SetCategory(ShopCategory category)
    {
        selectedCategory = category;
        hasSelectedProduct = false;
        EnsureSelectionForCategory();
        RefreshAll();
        if (cardScrollRect != null)
            cardScrollRect.verticalNormalizedPosition = 1f;
    }

    private void EnsureSelectionForCategory()
    {
        if (shopManager == null || !shopManager.HasValidCatalog)
            return;

        if (selectedCategory == ShopCategory.Garage)
        {
            if (!hasSelectedProduct || shopManager.GetColorDefinition(selectedColor) == null)
            {
                SurvivalCarColorDefinition firstColor = FindFirstColor();
                if (firstColor != null)
                {
                    selectedColor = firstColor.colorId;
                    hasSelectedProduct = true;
                }
            }
            return;
        }

        SurvivalEquipmentDefinition current = hasSelectedProduct
            ? shopManager.GetEquipmentDefinition(selectedEquipment)
            : null;
        if (current == null || !MatchesCategory(current.slot))
        {
            SurvivalEquipmentDefinition first = FindFirstEquipmentInCategory();
            if (first != null)
            {
                selectedEquipment = first.equipmentId;
                hasSelectedProduct = true;
            }
            else
            {
                hasSelectedProduct = false;
            }
        }
    }

    private void UpdateCategoryStyles()
    {
        for (int i = 0; i < categoryButtons.Count; i++)
        {
            bool selected = i == (int)selectedCategory;
            Image image = categoryButtons[i].GetComponent<Image>();
            if (image != null)
                image.color = selected ? Theme.Red : Theme.PanelRaised;
            if (i < categoryButtonLabels.Count && categoryButtonLabels[i] != null)
                categoryButtonLabels[i].color = selected ? Theme.White : Theme.Muted;
        }
    }

    // ---------------------------------------------------------------------
    // Data-driven list rendering (manual card layout avoids ScrollRect layout
    // timing issues that could leave ProductContent at zero height).
    // ---------------------------------------------------------------------

    private void RefreshProductList()
    {
        if (cardContent == null)
            return;

        ClearChildren(cardContent);
        EnsureManagers();

        if (shopManager == null || !shopManager.HasValidCatalog)
        {
            SetListCount(0);
            CreateEmptyListMessage("SHOP DATA UNAVAILABLE", "Check SurvivalShopCatalog in Resources.");
            SetContentHeight(120f);
            return;
        }

        EnsureSelectionForCategory();
        int count = 0;
        if (selectedCategory == ShopCategory.Garage)
        {
            List<SurvivalCarColorDefinition> colors = shopManager.Catalog.carColors;
            if (colors != null)
            {
                for (int i = 0; i < colors.Count; i++)
                {
                    if (colors[i] == null) continue;
                    CreateColorCard(colors[i], count++);
                }
            }
        }
        else
        {
            List<SurvivalEquipmentDefinition> equipment = shopManager.Catalog.equipment;
            if (equipment != null)
            {
                for (int i = 0; i < equipment.Count; i++)
                {
                    SurvivalEquipmentDefinition definition = equipment[i];
                    if (definition == null || !MatchesCategory(definition.slot))
                        continue;
                    CreateEquipmentCard(definition, count++);
                }
            }
        }

        SetListCount(count);
        if (count == 0)
        {
            CreateEmptyListMessage("NO ITEMS IN THIS SECTION", "Add a matching definition to the Survival Shop catalog.");
            SetContentHeight(100f);
        }
        else
        {
            SetContentHeight(18f + count * CardHeight + Mathf.Max(0, count - 1) * CardSpacing);
        }

        cardContent.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        if (cardScrollRect != null)
        {
            cardScrollRect.StopMovement();
            cardScrollRect.verticalNormalizedPosition = 1f;
        }
        Debug.Log("[Survival Shop UI] Rendered " + count + " item(s) in " + selectedCategory + ".", this);
    }

    private void SetContentHeight(float height)
    {
        if (cardContent != null)
            cardContent.sizeDelta = new Vector2(0f, Mathf.Max(height, cardViewport != null ? cardViewport.rect.height : height));
    }

    private void SetListCount(int count)
    {
        if (listCountLabel != null)
            listCountLabel.text = count.ToString("00") + (selectedCategory == ShopCategory.Garage ? " PAINTS" : " ITEMS");
    }

    private void CreateEmptyListMessage(string title, string description)
    {
        TMP_Text heading = CreateDisplayText("EmptyListHeading", cardContent, title, 22, Theme.Red,
            TextAlignmentOptions.Center,
            new Vector2(0.06f, 0.58f), new Vector2(0.94f, 0.78f));
        TMP_Text body = CreateText("EmptyListDescription", cardContent, description, 14, Theme.Muted,
            TextAlignmentOptions.Center,
            new Vector2(0.06f, 0.32f), new Vector2(0.94f, 0.58f));
        heading.raycastTarget = false;
        body.raycastTarget = false;
        cardContent.sizeDelta = new Vector2(0f, 100f);
    }

    private void CreateEquipmentCard(SurvivalEquipmentDefinition definition, int index)
    {
        int ownedLevel = shopManager.GetOwnedLevel(definition.equipmentId);
        bool equipped = shopManager.IsEquipped(definition.equipmentId);
        int nextPrice = definition.GetUpgradePrice(ownedLevel);
        bool selected = hasSelectedProduct && selectedEquipment == definition.equipmentId;

        Button card = CreateCardButton("EquipmentCard_" + definition.equipmentId, index,
            selected ? Theme.PanelSelected : Theme.Panel,
            () => SelectEquipment(definition.equipmentId));
        CreateCardAccent(card.transform, selected ? Theme.Cyan : Theme.Red);
        CreateCardIcon(card.transform, definition.icon, definition.displayName, null);

        CreateDisplayText("ItemName", card.transform, SafeName(definition.displayName).ToUpperInvariant(), 22,
            Theme.White, TextAlignmentOptions.MidlineLeft,
            new Vector2(0.235f, 0.53f), new Vector2(0.78f, 0.94f));

        string state = equipped ? "ACTIVE LOADOUT  /  MK " + Roman(ownedLevel)
            : ownedLevel > 0 ? "OWNED  /  MK " + Roman(ownedLevel) : "AVAILABLE TO UNLOCK";
        CreateText("ItemState", card.transform, state, 13,
            equipped ? Theme.Green : ownedLevel > 0 ? Theme.Cyan : Theme.Muted,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.235f, 0.15f), new Vector2(0.77f, 0.50f));

        string price = nextPrice >= 0 ? (nextPrice == 0 ? "FREE" : nextPrice + " STARS") : "MAX";
        CreateDisplayText("ItemPrice", card.transform, price, 19,
            nextPrice >= 0 ? Theme.Amber : Theme.Green,
            TextAlignmentOptions.MidlineRight,
            new Vector2(0.78f, 0.15f), new Vector2(0.97f, 0.90f));
    }

    private void CreateColorCard(SurvivalCarColorDefinition definition, int index)
    {
        bool unlocked = shopManager.IsColorUnlocked(definition.colorId);
        bool equipped = shopManager.EquippedCarColor == definition.colorId;
        bool selected = hasSelectedProduct && selectedColor == definition.colorId;
        Button card = CreateCardButton("GarageCard_" + definition.colorId, index,
            selected ? Theme.PanelSelected : Theme.Panel,
            () => SelectColor(definition.colorId));
        CreateCardAccent(card.transform, selected ? Theme.Cyan : Theme.Red);
        CreateCardIcon(card.transform, definition.icon, definition.displayName, definition.tint);

        CreateDisplayText("ColorName", card.transform, SafeName(definition.displayName).ToUpperInvariant(), 22,
            Theme.White, TextAlignmentOptions.MidlineLeft,
            new Vector2(0.235f, 0.53f), new Vector2(0.78f, 0.94f));
        CreateText("ColorState", card.transform, equipped ? "ACTIVE VEHICLE PAINT" : unlocked ? "UNLOCKED" : "AVAILABLE TO UNLOCK",
            13, equipped ? Theme.Green : Theme.Muted,
            TextAlignmentOptions.MidlineLeft,
            new Vector2(0.235f, 0.15f), new Vector2(0.77f, 0.50f));

        string price = unlocked ? "OWNED" : definition.price == 0 ? "FREE" : definition.price + " STARS";
        CreateDisplayText("ColorPrice", card.transform, price, 19,
            unlocked ? Theme.Green : Theme.Amber,
            TextAlignmentOptions.MidlineRight,
            new Vector2(0.78f, 0.15f), new Vector2(0.97f, 0.90f));
    }

    private Button CreateCardButton(string name, int index, Color color, UnityEngine.Events.UnityAction onClick)
    {
        GameObject cardObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        cardObject.layer = cardContent.gameObject.layer;
        cardObject.transform.SetParent(cardContent, false);

        RectTransform rect = cardObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -9f - index * (CardHeight + CardSpacing));
        rect.sizeDelta = new Vector2(0f, CardHeight);

        Image image = cardObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;

        Button button = cardObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        button.transition = Selectable.Transition.ColorTint;
        button.colors = new ColorBlock
        {
            normalColor = color,
            highlightedColor = Theme.PanelSelected,
            pressedColor = Theme.RedDark,
            selectedColor = Theme.PanelSelected,
            disabledColor = color,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };
        button.onClick.AddListener(onClick);
        return button;
    }

    private void CreateCardAccent(Transform parent, Color color)
    {
        CreateImage("CardAccent", parent, color,
            new Vector2(0f, 0f), new Vector2(0.012f, 1f), Vector2.zero, Vector2.zero);
        CreateImage("CardDivider", parent, Theme.Border,
            new Vector2(0.235f, 0.50f), new Vector2(0.97f, 0.515f), Vector2.zero, Vector2.zero);
    }

    private void CreateCardIcon(Transform parent, Sprite sprite, string fallbackName, Color? fallbackColor)
    {
        RectTransform iconFrame = CreateImage("CardIconFrame", parent,
            fallbackColor ?? Theme.PanelRaised,
            new Vector2(0.035f, 0.12f), new Vector2(0.205f, 0.88f),
            Vector2.zero, Vector2.zero).rectTransform;
        Image icon = CreateImage("CardIcon", iconFrame, Color.white,
            new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), Vector2.zero, Vector2.zero);
        icon.sprite = sprite;
        icon.preserveAspect = true;
        icon.enabled = sprite != null;
        if (sprite == null)
        {
            TMP_Text fallback = CreateDisplayText("IconFallback", iconFrame, GetInitials(fallbackName), 30,
                fallbackColor.HasValue ? ContrastText(fallbackColor.Value) : Theme.Cyan,
                TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
            fallback.raycastTarget = false;
        }
    }

    private void RefreshDetails()
    {
        if (detailTitle == null)
            return;

        EnsureManagers();
        if (shopManager == null || !shopManager.HasValidCatalog)
        {
            ShowNoSelection("SHOP DATA UNAVAILABLE", "The SurvivalShopCatalog could not be loaded or failed validation.");
            return;
        }

        EnsureSelectionForCategory();
        if (selectedCategory == ShopCategory.Garage)
        {
            SurvivalCarColorDefinition color = hasSelectedProduct ? shopManager.GetColorDefinition(selectedColor) : FindFirstColor();
            if (color == null) ShowNoSelection("NO GARAGE ITEMS", "No paint definitions are registered in the catalog.");
            else ApplyColorDetails(color);
        }
        else
        {
            SurvivalEquipmentDefinition definition = hasSelectedProduct ? shopManager.GetEquipmentDefinition(selectedEquipment) : FindFirstEquipmentInCategory();
            if (definition == null || !MatchesCategory(definition.slot))
                ShowNoSelection("NO ITEMS IN THIS SLOT", "No equipment definition matches this category.");
            else
                ApplyEquipmentDetails(definition);
        }
    }

    private void ApplyEquipmentDetails(SurvivalEquipmentDefinition definition)
    {
        int ownedLevel = shopManager.GetOwnedLevel(definition.equipmentId);
        bool equipped = shopManager.IsEquipped(definition.equipmentId);
        int nextLevel = ownedLevel + 1;
        int nextPrice = definition.GetUpgradePrice(ownedLevel);

        SetDetailIcon(definition.icon, definition.displayName, null);
        detailTitle.text = SafeName(definition.displayName).ToUpperInvariant();
        detailSubtitle.text = "BUNKER 26  /  " + definition.slot.ToString().ToUpperInvariant() + " EQUIPMENT";
        detailOwned.text = ownedLevel <= 0 ? "NOT OWNED" :
            equipped ? "ACTIVE LOADOUT  /  MK " + Roman(ownedLevel) : "OWNED  /  MK " + Roman(ownedLevel);
        detailOwned.color = equipped ? Theme.Green : ownedLevel > 0 ? Theme.Cyan : Theme.Amber;
        detailDescription.text = string.IsNullOrWhiteSpace(definition.description)
            ? "No description has been configured for this equipment."
            : definition.description;

        bool canUpgrade = nextLevel <= definition.MaxLevel && nextPrice >= 0;
        if (canUpgrade)
        {
            tierHeading.text = "NEXT TIER  /  MK " + Roman(nextLevel);
            string copy = definition.GetTierDescription(nextLevel);
            tierDescription.text = string.IsNullOrWhiteSpace(copy)
                ? "Tier presentation is not configured in this ScriptableObject."
                : copy;
            priceLabel.text = nextPrice == 0 ? "NEXT UPGRADE: FREE" : "NEXT UPGRADE: " + nextPrice + " STARS";
            primaryActionButton.gameObject.SetActive(true);
            primaryActionLabel.text = ownedLevel <= 0 ? "UNLOCK MK I" : "UPGRADE TO MK " + Roman(nextLevel);
        }
        else
        {
            tierHeading.text = "MAXIMUM LEVEL REACHED";
            string copy = definition.GetTierDescription(definition.MaxLevel);
            tierDescription.text = string.IsNullOrWhiteSpace(copy) ? "This equipment has reached its maximum upgrade level." : copy;
            priceLabel.text = "UPGRADE COMPLETE";
            primaryActionButton.gameObject.SetActive(false);
        }

        bool canEquip = ownedLevel > 0 && !equipped;
        equipActionButton.gameObject.SetActive(canEquip);
        if (canEquip)
            equipActionLabel.text = "EQUIP";

        bool showStatus = equipped || (!canUpgrade && !canEquip);
        actionStatusRoot.SetActive(showStatus);
        if (showStatus)
            actionStatusLabel.text = equipped ? "CURRENTLY EQUIPPED" : "MAX LEVEL";

        ArrangeActions(canUpgrade, canEquip, showStatus);
        ClearIfNoActionMessage();
    }

    private void ApplyColorDetails(SurvivalCarColorDefinition definition)
    {
        bool unlocked = shopManager.IsColorUnlocked(definition.colorId);
        bool equipped = shopManager.EquippedCarColor == definition.colorId;

        SetDetailIcon(definition.icon, definition.displayName, definition.tint);
        detailTitle.text = SafeName(definition.displayName).ToUpperInvariant();
        detailSubtitle.text = "BUNKER 26  /  GARAGE PAINT";
        detailOwned.text = equipped ? "ACTIVE VEHICLE PAINT" : unlocked ? "OWNED" : "NOT OWNED";
        detailOwned.color = equipped ? Theme.Green : unlocked ? Theme.Cyan : Theme.Amber;
        detailDescription.text = string.IsNullOrWhiteSpace(definition.description) ? "Vehicle paint color." : definition.description;
        tierHeading.text = "PAINT CONFIGURATION";
        tierDescription.text = "TINT  /  " + ColorUtility.ToHtmlStringRGB(definition.tint) +
            "\nMATERIAL  /  " + (definition.optionalMaterial != null ? definition.optionalMaterial.name : "DEFAULT VEHICLE MATERIAL") +
            "\nApplied when a new Survival run initializes.";

        bool canPurchase = !unlocked;
        bool canEquip = unlocked && !equipped;
        primaryActionButton.gameObject.SetActive(canPurchase);
        if (canPurchase)
        {
            priceLabel.text = definition.price == 0 ? "UNLOCK: FREE" : "UNLOCK: " + definition.price + " STARS";
            primaryActionLabel.text = "UNLOCK PAINT";
        }
        else
        {
            priceLabel.text = "PAINT OWNED";
        }

        equipActionButton.gameObject.SetActive(canEquip);
        if (canEquip)
            equipActionLabel.text = "APPLY PAINT";

        bool showStatus = equipped || (unlocked && !canEquip);
        actionStatusRoot.SetActive(showStatus);
        if (showStatus)
            actionStatusLabel.text = equipped ? "CURRENT PAINT" : "UNLOCKED";

        ArrangeActions(canPurchase, canEquip, showStatus);
        ClearIfNoActionMessage();
    }

    private void ArrangeActions(bool showPrimary, bool showEquip, bool showStatus)
    {
        RectTransform primary = primaryActionButton.GetComponent<RectTransform>();
        RectTransform equip = equipActionButton.GetComponent<RectTransform>();
        RectTransform status = actionStatusRoot.GetComponent<RectTransform>();
        if (showPrimary && showEquip)
        {
            SetHorizontalRange(primary, 0.045f, 0.49f);
            SetHorizontalRange(equip, 0.51f, 0.955f);
        }
        else if (showPrimary && showStatus)
        {
            SetHorizontalRange(primary, 0.045f, 0.49f);
            SetHorizontalRange(status, 0.51f, 0.955f);
        }
        else if (showPrimary)
        {
            SetHorizontalRange(primary, 0.045f, 0.955f);
        }
        else if (showEquip)
        {
            SetHorizontalRange(equip, 0.045f, 0.955f);
        }
        else if (showStatus)
        {
            SetHorizontalRange(status, 0.045f, 0.955f);
        }
    }

    private static void SetHorizontalRange(RectTransform rect, float min, float max)
    {
        rect.anchorMin = new Vector2(min, rect.anchorMin.y);
        rect.anchorMax = new Vector2(max, rect.anchorMax.y);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void ClearIfNoActionMessage()
    {
        if (feedbackLabel != null && string.IsNullOrWhiteSpace(feedbackLabel.text))
            feedbackLabel.text = string.Empty;
    }

    private void RefreshLoadout()
    {
        if (shopManager == null || !shopManager.HasValidCatalog)
            return;
        if (engineLoadoutLabel != null) engineLoadoutLabel.text = BuildLoadoutLabel(SurvivalEquipmentSlot.Engine);
        if (defenseLoadoutLabel != null) defenseLoadoutLabel.text = BuildLoadoutLabel(SurvivalEquipmentSlot.Defense);
        if (utilityLoadoutLabel != null) utilityLoadoutLabel.text = BuildLoadoutLabel(SurvivalEquipmentSlot.Utility);
    }

    private string BuildLoadoutLabel(SurvivalEquipmentSlot slot)
    {
        SurvivalEquipmentId item = shopManager.GetEquippedItem(slot);
        if (!Enum.IsDefined(typeof(SurvivalEquipmentId), item))
            return slot.ToString().ToUpperInvariant() + "  /  EMPTY";
        return slot.ToString().ToUpperInvariant() + "  /  " + shopManager.GetEquipmentDisplayName(item).ToUpperInvariant() +
            "  MK " + Roman(shopManager.GetOwnedLevel(item));
    }

    private void UpdateBalance()
    {
        if (balanceLabel == null)
            return;
        int balance = currencyManager != null ? currencyManager.Balance : 0;
        balanceLabel.text = "+  STARS: " + balance.ToString("N0");
    }

    private void SetDetailIcon(Sprite sprite, string displayName, Color? fallbackColor)
    {
        if (detailIcon == null || detailIconFallback == null)
            return;
        detailIcon.sprite = sprite;
        detailIcon.enabled = sprite != null;
        detailIconFallback.gameObject.SetActive(sprite == null);
        detailIconFallback.text = GetInitials(displayName);
        if (detailIconFrame != null)
            detailIconFrame.color = sprite == null && fallbackColor.HasValue ? fallbackColor.Value : Theme.Panel;
        detailIconFallback.color = fallbackColor.HasValue ? ContrastText(fallbackColor.Value) : Theme.Cyan;
    }

    private void ShowNoSelection(string title, string description)
    {
        SetDetailIcon(null, "", null);
        detailIconFallback.text = "—";
        detailTitle.text = title;
        detailSubtitle.text = string.Empty;
        detailOwned.text = string.Empty;
        detailDescription.text = description;
        tierHeading.text = string.Empty;
        tierDescription.text = string.Empty;
        priceLabel.text = string.Empty;
        feedbackLabel.text = string.Empty;
        primaryActionButton.gameObject.SetActive(false);
        equipActionButton.gameObject.SetActive(false);
        actionStatusRoot.SetActive(false);
    }

    // ---------------------------------------------------------------------
    // Purchase / equip actions
    // ---------------------------------------------------------------------

    private void HandlePrimaryAction()
    {
        EnsureManagers();
        if (shopManager == null || !shopManager.HasValidCatalog)
        {
            ShowFeedback("SHOP CATALOG UNAVAILABLE", Theme.Error);
            return;
        }

        bool success;
        string message;
        if (selectedCategory == ShopCategory.Garage)
            success = shopManager.TryPurchaseColor(selectedColor, out message);
        else
            success = shopManager.TryPurchaseUpgrade(selectedEquipment, out message);

        ShowFeedback(message, success ? Theme.Green : Theme.Error);
        RefreshAll();
    }

    private void HandleEquipAction()
    {
        EnsureManagers();
        if (shopManager == null || !shopManager.HasValidCatalog)
            return;

        bool success;
        string message;
        if (selectedCategory == ShopCategory.Garage)
            success = shopManager.TryEquipColor(selectedColor, out message);
        else
            success = shopManager.TryEquip(selectedEquipment, out message);

        ShowFeedback(message, success ? Theme.Green : Theme.Error);
        RefreshAll();
    }

    private void ShowFeedback(string message, Color color)
    {
        if (feedbackLabel == null)
            return;
        string copy = message ?? string.Empty;
        copy = copy.Replace("coins", "stars").Replace("coin(s)", "star(s)");
        feedbackLabel.text = copy.ToUpperInvariant();
        feedbackLabel.color = color;
    }

    private void SelectEquipment(SurvivalEquipmentId item)
    {
        selectedEquipment = item;
        hasSelectedProduct = true;
        ClearFeedback();
        RefreshAll();
    }

    private void SelectColor(SurvivalCarColorId color)
    {
        selectedColor = color;
        hasSelectedProduct = true;
        ClearFeedback();
        RefreshAll();
    }

    private void ClearFeedback()
    {
        if (feedbackLabel != null)
        {
            feedbackLabel.text = string.Empty;
            feedbackLabel.color = Theme.Muted;
        }
    }

    // ---------------------------------------------------------------------
    // Data lookup and visual utilities
    // ---------------------------------------------------------------------

    private bool MatchesCategory(SurvivalEquipmentSlot slot)
    {
        switch (selectedCategory)
        {
            case ShopCategory.Engine: return slot == SurvivalEquipmentSlot.Engine;
            case ShopCategory.Defense: return slot == SurvivalEquipmentSlot.Defense;
            case ShopCategory.Utility: return slot == SurvivalEquipmentSlot.Utility;
            default: return false;
        }
    }

    private SurvivalEquipmentDefinition FindFirstEquipmentInCategory()
    {
        if (shopManager == null || !shopManager.HasValidCatalog || shopManager.Catalog.equipment == null)
            return null;
        for (int i = 0; i < shopManager.Catalog.equipment.Count; i++)
        {
            SurvivalEquipmentDefinition definition = shopManager.Catalog.equipment[i];
            if (definition != null && MatchesCategory(definition.slot))
                return definition;
        }
        return null;
    }

    private SurvivalCarColorDefinition FindFirstColor()
    {
        if (shopManager == null || !shopManager.HasValidCatalog || shopManager.Catalog.carColors == null)
            return null;
        for (int i = 0; i < shopManager.Catalog.carColors.Count; i++)
            if (shopManager.Catalog.carColors[i] != null)
                return shopManager.Catalog.carColors[i];
        return null;
    }

  

    private TMP_Text CreateDisplayText(string name, Transform parent, string value, float size, Color color,
        TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax)
    {
        TMP_Text text = CreateText(name, parent, value, size, color, alignment, anchorMin, anchorMax);
        if (displayFont != null)
            text.font = displayFont;
        text.fontStyle = FontStyles.Bold;
        return text;
    }

    private TMP_Text CreateText(string name, Transform parent, string value, float size, Color color,
        TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform rect = CreateRect(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
        rect.gameObject.AddComponent<CanvasRenderer>();
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = readableFont != null ? readableFont : displayFont;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    private Button CreateButton(string name, Transform parent, string label, Color background,
        Vector2 anchorMin, Vector2 anchorMax, float fontSize, Color textColor)
    {
        RectTransform rect = CreateImage(name, parent, background, anchorMin, anchorMax,
            Vector2.zero, Vector2.zero).rectTransform;
        Image image = rect.GetComponent<Image>();
        image.raycastTarget = true;
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        button.transition = Selectable.Transition.ColorTint;
        button.colors = new ColorBlock
        {
            normalColor = background,
            highlightedColor = Color.Lerp(background, Theme.White, 0.15f),
            pressedColor = Theme.RedDark,
            selectedColor = Color.Lerp(background, Theme.Cyan, 0.18f),
            disabledColor = background,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };
        TMP_Text text = CreateDisplayText("Label", rect, label, fontSize, textColor,
            TextAlignmentOptions.Center, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));
        text.raycastTarget = false;
        return button;
    }

    private Image CreateImage(string name, Transform parent, Color color,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = CreateRect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax);
        rect.gameObject.AddComponent<CanvasRenderer>();
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private RectTransform CreateRect(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.layer = parent != null ? parent.gameObject.layer : 5;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        rect.localScale = Vector3.one;
        return rect;
    }

    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            GameObject child = parent.GetChild(i).gameObject;
            if (Application.isPlaying) Destroy(child);
            else DestroyImmediate(child);
        }
    }

    private static TMP_Text FindText(Transform root, string path)
    {
        Transform target = root != null ? root.Find(path) : null;
        return target != null ? target.GetComponent<TMP_Text>() : null;
    }

    private static Image FindImage(Transform root, string path)
    {
        Transform target = root != null ? root.Find(path) : null;
        return target != null ? target.GetComponent<Image>() : null;
    }

    private static Button FindButton(Transform root, string path)
    {
        Transform target = root != null ? root.Find(path) : null;
        return target != null ? target.GetComponent<Button>() : null;
    }

    private static RectTransform FindRect(Transform root, string path)
    {
        Transform target = root != null ? root.Find(path) : null;
        return target as RectTransform;
    }

    private static Color ContrastText(Color background)
        => background.grayscale > 0.58f ? Theme.Frame : Theme.White;

    private static Color Hex(string value)
    {
        ColorUtility.TryParseHtmlString("#" + value, out Color color);
        return color;
    }

    private static string SafeName(string value)
        => string.IsNullOrWhiteSpace(value) ? "UNNAMED ITEM" : value.Trim();

    private static string GetInitials(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "?";
        string[] words = value.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1) return words[0].Substring(0, Mathf.Min(2, words[0].Length)).ToUpperInvariant();
        return (words[0][0].ToString() + words[1][0]).ToUpperInvariant();
    }

    private static string Roman(int value)
    {
        switch (value)
        {
            case 1: return "I";
            case 2: return "II";
            case 3: return "III";
            default: return value.ToString();
        }
    }
}
