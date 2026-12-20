using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Temporary in-run equipment feedback while the final Survival UI is being designed.
/// Creates a Nitro touch button plus persistent equipment status and active-ability feedback.
/// It is initialized automatically by SurvivalManager in Solo Survival.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalEquipmentHUD : MonoBehaviour
{
    private SurvivalManager survivalManager;
    private PlayerController player;
    private SurvivalEquipmentRuntime equipment;
    private SurvivalShopManager shop;

    private GameObject root;
    private GameObject statusPanel;
    private GameObject turboPanel;
    private GameObject bumperHitPanel;
    private GameObject nitroPanel;
    private GameObject nitroButtonObject;

    private TextMeshProUGUI overchargeText;
    private TextMeshProUGUI scoreMultiplierText;
    private TextMeshProUGUI bumperText;
    private TextMeshProUGUI turboText;
    private TextMeshProUGUI bumperHitText;
    private TextMeshProUGUI nitroButtonText;
    private TextMeshProUGUI nitroFeedbackText;

    private Image turboProgressFill;
    private Image nitroProgressFill;
    private Image nitroButtonImage;
    private Button nitroButton;

    private Tween turboPulseTween;
    private Tween bumperPulseTween;
    private Tween nitroPulseTween;
    private Tween nitroButtonPulseTween;
    private readonly List<RectTransform> nitroSpeedLineRects = new List<RectTransform>();
    private readonly List<Tween> nitroSpeedLineTweens = new List<Tween>();
    private float bumperMessageRemaining;
    private bool initialized;
    private int playerIndex;
    private int playerCount = 1;
    private Canvas ownedCanvas;
    private bool previousTurboActive;
    private bool previousNitroActive;
    private bool nitroSpeedLinesPlaying;
    private bool hasObservedBumperCount;
    private int previousBumperRemaining = -1;

    private static readonly Color PanelColor = new Color(0.025f, 0.04f, 0.065f, 0.86f);
    private static readonly Color GoldColor = new Color(1f, 0.78f, 0.25f, 1f);
    private static readonly Color BlueColor = new Color(0.25f, 0.72f, 1f, 1f);
    private static readonly Color RedColor = new Color(1f, 0.26f, 0.22f, 1f);
    private static readonly Color GreenColor = new Color(0.22f, 0.88f, 0.52f, 1f);

    public void Initialize(
        SurvivalManager manager,
        PlayerController playerController,
        SurvivalEquipmentRuntime equipmentRuntime,
        SurvivalShopManager shopManager,
        int rigIndex = 0,
        int rigCount = 1)
    {
        survivalManager = manager;
        playerIndex = Mathf.Max(0, rigIndex);
        playerCount = Mathf.Max(1, rigCount);
        player = playerController;
        equipment = equipmentRuntime;
        shop = shopManager;

        BuildInterface();
        initialized = true;
        previousTurboActive = false;
        previousNitroActive = false;

        // Bumper state is polled from PlayerController so this HUD remains
        // compatible with project variants that expose the remaining count
        // but do not expose a public event/capacity property.
        hasObservedBumperCount = false;
        previousBumperRemaining = -1;

        RefreshAll();
    }

    private void Update()
    {
        if (!initialized || root == null)
            return;

        // The player alive-state is the authoritative run-lifecycle signal
        // available across the current SurvivalManager variants.
        if (player == null || !player.IsAlive)
        {
            StopNitroFeedback();
            root.SetActive(false);
            return;
        }

        RefreshAll();

        bool turboActive = equipment != null && equipment.IsTurboIgnitionActive;
        if (turboActive && !previousTurboActive)
            PlayTurboPulse();
        previousTurboActive = turboActive;

        if (bumperMessageRemaining > 0f)
        {
            bumperMessageRemaining -= Time.unscaledDeltaTime;
            if (bumperMessageRemaining <= 0f && bumperHitPanel != null)
                bumperHitPanel.SetActive(false);
        }
    }

    private void BuildInterface()
    {
        Canvas canvas = FindGameplayCanvas();
        if (canvas == null)
            canvas = CreateFallbackCanvas();

        if (UnityEngine.EventSystems.EventSystem.current == null)
            Debug.LogWarning("[Survival Equipment HUD] No EventSystem found. Nitro button will be visible but cannot receive touch input.", this);

        TMP_FontAsset font = FindFontAsset();

        root = new GameObject("[BA Runner] Survival Equipment Feedback HUD", typeof(RectTransform));
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.SetParent(canvas.transform, false);
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        root.transform.SetAsLastSibling();

        BuildNitroSpeedLines(rootRect);
        BuildStatusPanel(rootRect, font);
        BuildTurboPanel(rootRect, font);
        BuildNitroFeedbackPanel(rootRect, font);
        BuildBumperHitPanel(rootRect, font);
        BuildNitroButton(rootRect, font);
    }

    private void BuildStatusPanel(RectTransform parent, TMP_FontAsset font)
    {
        statusPanel = new GameObject("Equipment Status Panel", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
        RectTransform rect = statusPanel.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -142f);
        rect.sizeDelta = new Vector2(690f, 58f);

        Image background = statusPanel.GetComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = false;

        HorizontalLayoutGroup layout = statusPanel.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(9, 9, 7, 7);
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        overchargeText = CreateStatusChip(statusPanel.transform, "Overcharge Status", font, GoldColor);
        scoreMultiplierText = CreateStatusChip(statusPanel.transform, "Score Multiplier Status", font, BlueColor);
        bumperText = CreateStatusChip(statusPanel.transform, "Bumper Status", font, GreenColor);
    }

    private TextMeshProUGUI CreateStatusChip(Transform parent, string name, TMP_FontAsset font, Color color)
    {
        GameObject chip = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        chip.transform.SetParent(parent, false);
        chip.GetComponent<Image>().color = new Color(color.r * 0.18f, color.g * 0.18f, color.b * 0.18f, 0.95f);
        chip.GetComponent<Image>().raycastTarget = false;
        LayoutElement layout = chip.GetComponent<LayoutElement>();
        layout.minWidth = 160f;
        layout.preferredWidth = 220f;
        layout.flexibleWidth = 1f;

        GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.SetParent(chip.transform, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(5f, 0f);
        textRect.offsetMax = new Vector2(-5f, 0f);

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = 22f;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = 22f;
        text.raycastTarget = false;
        return text;
    }

    private void BuildTurboPanel(RectTransform parent, TMP_FontAsset font)
    {
        turboPanel = new GameObject("Turbo Ignition Feedback", typeof(RectTransform), typeof(Image));
        RectTransform rect = turboPanel.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.68f);
        rect.anchorMax = new Vector2(0.5f, 0.68f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(430f, 82f);
        Image turboBackground = turboPanel.GetComponent<Image>();
        turboBackground.color = new Color(0.12f, 0.045f, 0.015f, 0.88f);
        turboBackground.raycastTarget = false;
        turboPanel.SetActive(false);

        turboText = CreateText(turboPanel.transform, "Turbo Label", font, 26f, GoldColor, TextAlignmentOptions.Center);
        RectTransform labelRect = turboText.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 0.35f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.offsetMin = new Vector2(8f, 0f);
        labelRect.offsetMax = new Vector2(-8f, -4f);

        GameObject barBack = new GameObject("Turbo Duration Bar", typeof(RectTransform), typeof(Image));
        RectTransform barRect = barBack.GetComponent<RectTransform>();
        barRect.SetParent(turboPanel.transform, false);
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(1f, 0f);
        barRect.pivot = new Vector2(0.5f, 0f);
        barRect.anchoredPosition = new Vector2(0f, 10f);
        barRect.sizeDelta = new Vector2(-28f, 10f);
        Image barBackImage = barBack.GetComponent<Image>();
        barBackImage.color = new Color(0f, 0f, 0f, 0.6f);
        barBackImage.raycastTarget = false;

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        fillRect.SetParent(barBack.transform, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        turboProgressFill = fill.GetComponent<Image>();
        turboProgressFill.color = GoldColor;
        turboProgressFill.raycastTarget = false;
        turboProgressFill.type = Image.Type.Filled;
        turboProgressFill.fillMethod = Image.FillMethod.Horizontal;
        turboProgressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        turboProgressFill.fillAmount = 1f;
    }

    private void BuildNitroFeedbackPanel(RectTransform parent, TMP_FontAsset font)
    {
        nitroPanel = new GameObject("Nitro Boost Feedback", typeof(RectTransform), typeof(Image));
        RectTransform rect = nitroPanel.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.68f);
        rect.anchorMax = new Vector2(0.5f, 0.68f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(460f, 82f);

        Image background = nitroPanel.GetComponent<Image>();
        background.color = new Color(0.015f, 0.12f, 0.22f, 0.92f);
        background.raycastTarget = false;

        nitroFeedbackText = CreateText(
            nitroPanel.transform,
            "Nitro Active Label",
            font,
            27f,
            new Color(0.55f, 0.9f, 1f, 1f),
            TextAlignmentOptions.Center);

        nitroFeedbackText.rectTransform.anchorMin = new Vector2(0f, 0.35f);
        nitroFeedbackText.rectTransform.anchorMax = new Vector2(1f, 1f);
        nitroFeedbackText.rectTransform.offsetMin = new Vector2(8f, 0f);
        nitroFeedbackText.rectTransform.offsetMax = new Vector2(-8f, -4f);

        GameObject barBack = new GameObject("Nitro Duration Bar", typeof(RectTransform), typeof(Image));
        RectTransform barRect = barBack.GetComponent<RectTransform>();
        barRect.SetParent(nitroPanel.transform, false);
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(1f, 0f);
        barRect.pivot = new Vector2(0.5f, 0f);
        barRect.anchoredPosition = new Vector2(0f, 10f);
        barRect.sizeDelta = new Vector2(-28f, 10f);
        Image barBackImage = barBack.GetComponent<Image>();
        barBackImage.color = new Color(0f, 0f, 0f, 0.62f);
        barBackImage.raycastTarget = false;

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        fillRect.SetParent(barBack.transform, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        nitroProgressFill = fill.GetComponent<Image>();
        nitroProgressFill.color = new Color(0.18f, 0.82f, 1f, 1f);
        nitroProgressFill.raycastTarget = false;
        nitroProgressFill.type = Image.Type.Filled;
        nitroProgressFill.fillMethod = Image.FillMethod.Horizontal;
        nitroProgressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        nitroProgressFill.fillAmount = 1f;

        nitroPanel.SetActive(false);
    }

    private void BuildNitroSpeedLines(RectTransform parent)
    {
        // Lightweight UI streaks communicate acceleration without new art assets.
        float[] yPositions = { 0.82f, 0.74f, 0.30f, 0.22f, 0.60f, 0.42f };
        float[] widths = { 230f, 150f, 280f, 190f, 130f, 210f };

        for (int i = 0; i < yPositions.Length; i++)
        {
            GameObject line = new GameObject(
                "Nitro Speed Streak " + i,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));

            RectTransform rect = line.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, yPositions[i]);
            rect.anchorMax = new Vector2(0.5f, yPositions[i]);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(1250f + (i * 110f), 0f);
            rect.sizeDelta = new Vector2(widths[i], i % 2 == 0 ? 5f : 3f);
            rect.localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? -1f : 1f) * 2.5f);

            Image image = line.GetComponent<Image>();
            image.color = new Color(0.38f, 0.83f, 1f, i % 2 == 0 ? 0.36f : 0.24f);
            image.raycastTarget = false;
            image.maskable = false;

            line.SetActive(false);
            nitroSpeedLineRects.Add(rect);
        }
    }

    private void PlayNitroFeedback()
    {
        if (nitroPanel != null)
        {
            nitroPanel.SetActive(true);
            nitroPanel.transform.DOKill();
            nitroPanel.transform.localScale = Vector3.one;
            nitroPulseTween = nitroPanel.transform
                .DOPunchScale(Vector3.one * 0.16f, 0.3f, 6, 0.75f)
                .SetUpdate(true);
        }

        if (nitroButton != null)
        {
            nitroButton.transform.DOKill();
            nitroButton.transform.localScale = Vector3.one;
            nitroButtonPulseTween = nitroButton.transform
                .DOScale(1.08f, 0.18f)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        if (nitroSpeedLinesPlaying)
            return;

        nitroSpeedLinesPlaying = true;
        for (int i = 0; i < nitroSpeedLineRects.Count; i++)
        {
            RectTransform line = nitroSpeedLineRects[i];
            if (line == null)
                continue;

            line.gameObject.SetActive(true);
            float duration = 0.36f + (i * 0.045f);
            float startX = 1250f + (i * 110f);
            line.anchoredPosition = new Vector2(startX, line.anchoredPosition.y);

            Tween tween = line
                .DOAnchorPosX(-1250f, duration)
                .SetEase(Ease.Linear)
                .SetLoops(-1, LoopType.Restart);
            nitroSpeedLineTweens.Add(tween);
        }
    }

    private void StopNitroFeedback()
    {
        nitroPanel?.SetActive(false);

        nitroPulseTween?.Kill();
        nitroPulseTween = null;
        nitroButtonPulseTween?.Kill();
        nitroButtonPulseTween = null;

        if (nitroButton != null)
        {
            nitroButton.transform.DOKill();
            nitroButton.transform.localScale = Vector3.one;
        }

        for (int i = 0; i < nitroSpeedLineTweens.Count; i++)
            nitroSpeedLineTweens[i]?.Kill();
        nitroSpeedLineTweens.Clear();

        for (int i = 0; i < nitroSpeedLineRects.Count; i++)
        {
            RectTransform line = nitroSpeedLineRects[i];
            if (line == null)
                continue;
            line.DOKill();
            line.gameObject.SetActive(false);
        }

        nitroSpeedLinesPlaying = false;
    }

    private void BuildBumperHitPanel(RectTransform parent, TMP_FontAsset font)
    {
        bumperHitPanel = new GameObject("Bumper Impact Feedback", typeof(RectTransform), typeof(Image));
        RectTransform rect = bumperHitPanel.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.56f);
        rect.anchorMax = new Vector2(0.5f, 0.56f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(470f, 66f);
        Image bumperBackground = bumperHitPanel.GetComponent<Image>();
        bumperBackground.color = new Color(0.02f, 0.12f, 0.06f, 0.9f);
        bumperBackground.raycastTarget = false;
        bumperHitText = CreateText(bumperHitPanel.transform, "Bumper Impact Label", font, 25f, GreenColor, TextAlignmentOptions.Center);
        bumperHitText.rectTransform.anchorMin = Vector2.zero;
        bumperHitText.rectTransform.anchorMax = Vector2.one;
        bumperHitText.rectTransform.offsetMin = new Vector2(8f, 2f);
        bumperHitText.rectTransform.offsetMax = new Vector2(-8f, -2f);
        bumperHitPanel.SetActive(false);
    }

    private void BuildNitroButton(RectTransform parent, TMP_FontAsset font)
    {
        nitroButtonObject = new GameObject("Nitro Reserve Touch Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rect = nitroButtonObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(1f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        // Place the temporary test button inside the visible bottom-right safe area.
        // Split-screen rigs receive separate horizontal offsets.
        rect.anchoredPosition = new Vector2(-38f - (playerIndex * 230f), 36f);
        rect.sizeDelta = new Vector2(205f, 92f);

        nitroButtonImage = nitroButtonObject.GetComponent<Image>();
        nitroButtonImage.color = new Color(0.06f, 0.28f, 0.52f, 0.94f);
        nitroButtonImage.raycastTarget = true;

        nitroButton = nitroButtonObject.GetComponent<Button>();
        nitroButton.targetGraphic = nitroButtonImage;
        nitroButton.transition = Selectable.Transition.None;
        nitroButton.onClick.AddListener(OnNitroPressed);

        nitroButtonText = CreateText(nitroButtonObject.transform, "Nitro Button Label", font, 24f, Color.white, TextAlignmentOptions.Center);
        nitroButtonText.rectTransform.anchorMin = Vector2.zero;
        nitroButtonText.rectTransform.anchorMax = Vector2.one;
        nitroButtonText.rectTransform.offsetMin = new Vector2(8f, 5f);
        nitroButtonText.rectTransform.offsetMax = new Vector2(-8f, -5f);

        ColorBlock colors = nitroButton.colors;
        colors.normalColor = new Color(0.15f, 0.48f, 0.82f, 1f);
        colors.highlightedColor = new Color(0.24f, 0.62f, 1f, 1f);
        colors.pressedColor = new Color(0.08f, 0.3f, 0.55f, 1f);
        colors.disabledColor = new Color(0.18f, 0.2f, 0.23f, 0.8f);
        nitroButton.colors = colors;

        nitroButtonObject.SetActive(false);
    }

    private void RefreshAll()
    {
        if (equipment == null || shop == null)
            return;

        RefreshStaticEquipmentStatus();
        RefreshTurboStatus();
        RefreshNitroButton();
        RefreshNitroFeedback();
    }

    private void RefreshStaticEquipmentStatus()
    {
        int overchargeLevel = equipment.EquippedEngine == SurvivalEquipmentId.OverchargeEngine
            ? shop.GetOwnedLevel(SurvivalEquipmentId.OverchargeEngine)
            : 0;
        bool hasOvercharge = overchargeLevel > 0 && equipment.AppliedDistanceMultiplier > 1f;
        overchargeText.transform.parent.gameObject.SetActive(hasOvercharge);
        if (hasOvercharge)
        {
            int percent = Mathf.RoundToInt((equipment.AppliedDistanceMultiplier - 1f) * 100f);
            overchargeText.text = $"OVERCHARGE +{percent}% DISTANCE";
        }

        int scoreLevel = shop.GetEquippedItem(SurvivalEquipmentSlot.Utility) == SurvivalEquipmentId.ScoreMultiplier
            ? shop.GetOwnedLevel(SurvivalEquipmentId.ScoreMultiplier)
            : 0;
        bool hasScoreMultiplier = scoreLevel > 0 && equipment.AppliedScoreMultiplier > 1f;
        scoreMultiplierText.transform.parent.gameObject.SetActive(hasScoreMultiplier);
        if (hasScoreMultiplier)
            scoreMultiplierText.text = $"SCORE x{equipment.AppliedScoreMultiplier:0.##}";

        int bumperMax = GetEquippedBumperCapacity();
        int bumperRemaining = player != null
            ? Mathf.Clamp(player.BumperAbsorptionsRemaining, 0, bumperMax)
            : 0;

        bool hasBumper = bumperMax > 0 && player != null;
        bumperText.transform.parent.gameObject.SetActive(hasBumper);
        if (hasBumper)
        {
            bumperText.text = $"BUMPER {bumperRemaining}/{bumperMax}";
            bumperText.color = bumperRemaining > 0 ? GreenColor : new Color(1f, 0.35f, 0.3f, 1f);

            // Detect consumed charges without requiring a PlayerController event.
            if (!hasObservedBumperCount)
            {
                previousBumperRemaining = bumperRemaining;
                hasObservedBumperCount = true;
            }
            else if (bumperRemaining < previousBumperRemaining)
            {
                OnBumperAbsorptionChanged(bumperRemaining, bumperMax);
                previousBumperRemaining = bumperRemaining;
            }
            else
            {
                previousBumperRemaining = bumperRemaining;
            }
        }
        else
        {
            hasObservedBumperCount = false;
            previousBumperRemaining = -1;
        }

        statusPanel.SetActive(hasOvercharge || hasScoreMultiplier || hasBumper);
    }

    private void RefreshTurboStatus()
    {
        bool turboActive = equipment != null && equipment.IsTurboIgnitionActive;
        bool exitProtection = equipment != null && equipment.IsTurboExitProtectionActive;
        turboPanel.SetActive(turboActive || exitProtection);

        if (turboActive)
        {
            float remaining = equipment.TurboRemaining;
            float multiplier = equipment.TurboSpeedMultiplier;
            turboText.text = $"TURBO IGNITION  x{multiplier:0.0}   {remaining:0.0}s";
            turboProgressFill.fillAmount = equipment.TurboProgress;
            turboProgressFill.color = GoldColor;
        }
        else if (exitProtection)
        {
            turboText.text = $"TURBO PROTECTION  {equipment.TurboExitProtectionRemaining:0.0}s";
            turboProgressFill.fillAmount = equipment.TurboExitProtectionProgress;
            turboProgressFill.color = GreenColor;
        }
    }

    private void RefreshNitroButton()
    {
        bool hasNitro = equipment != null && equipment.HasNitroEquipped;
        nitroButtonObject.SetActive(hasNitro);
        if (!hasNitro)
            return;

        bool turboActive = equipment.IsTurboIgnitionActive;
        bool turboProtection = equipment.IsTurboExitProtectionActive;
        bool nitroActive = equipment.IsNitroActive;
        int charges = equipment.NitroChargesRemaining;
        int maxCharges = equipment.NitroMaxCharges;
        float recharge = equipment.NitroRechargeRemaining;

        nitroButton.interactable = equipment != null && equipment.CanActivateNitro;

        if (turboActive)
            nitroButtonText.text = "NITRO LOCKED\nTURBO ACTIVE";
        else if (turboProtection)
            nitroButtonText.text = $"NITRO LOCKED\nPROTECTED {equipment.TurboExitProtectionRemaining:0.0}s";
        else if (nitroActive)
            nitroButtonText.text = $"WORLD SPEED x{equipment.NitroSpeedMultiplier:0.00}\n{equipment.NitroRemaining:0.0}s";
        else if (charges > 0)
            nitroButtonText.text = $"NITRO RESERVE\n{charges}/{maxCharges}  ·  TAP";
        else if (recharge > 0f)
            nitroButtonText.text = $"RECHARGING\n{recharge:0}s";
        else
            nitroButtonText.text = "NO NITRO\nCHARGES";

        if (turboActive || turboProtection)
            nitroButtonImage.color = new Color(0.32f, 0.24f, 0.06f, 0.96f);
        else if (nitroActive)
            nitroButtonImage.color = new Color(0.04f, 0.44f, 0.68f, 0.96f);
        else if (charges <= 0)
            nitroButtonImage.color = new Color(0.16f, 0.18f, 0.22f, 0.9f);
        else
            nitroButtonImage.color = new Color(0.06f, 0.28f, 0.52f, 0.94f);
    }

    private void RefreshNitroFeedback()
    {
        bool active = equipment != null && equipment.IsNitroActive;
        if (nitroPanel != null)
            nitroPanel.SetActive(active);

        if (active)
        {
            nitroFeedbackText.text =
                $"NITRO: WORLD SPEED  x{equipment.NitroSpeedMultiplier:0.00}   {equipment.NitroRemaining:0.0}s";
            nitroProgressFill.fillAmount = equipment.NitroProgress;
        }

        if (active && !previousNitroActive)
            PlayNitroFeedback();
        else if (!active && previousNitroActive)
            StopNitroFeedback();

        previousNitroActive = active;
    }

    private void OnNitroPressed()
    {
        if (survivalManager == null)
            return;

        bool activated = equipment != null && equipment.TryActivateNitro();
        if (activated && nitroButtonText != null)
        {
            nitroButton.transform.DOKill();
            nitroButton.transform.localScale = Vector3.one;
            nitroButton.transform.DOPunchScale(Vector3.one * 0.12f, 0.22f).SetUpdate(true);
        }
    }

    private void OnBumperAbsorptionChanged(int remaining, int capacity)
    {
        if (capacity <= 0 || bumperHitPanel == null)
            return;

        bumperHitPanel.SetActive(true);
        bumperHitText.text = remaining > 0 ? $"IMPACT ABSORBED!  BUMPER {remaining}/{capacity}" : "BUMPER DESTROYED!";
        bumperMessageRemaining = 1.15f;

        if (bumperPulseTween != null)
            bumperPulseTween.Kill();
        bumperHitPanel.transform.localScale = Vector3.one;
        bumperPulseTween = bumperHitPanel.transform
            .DOPunchScale(Vector3.one * 0.14f, 0.28f, 5, 0.7f)
            .SetUpdate(true);
    }

    private void PlayTurboPulse()
    {
        if (turboPanel == null)
            return;

        turboPanel.transform.DOKill();
        turboPanel.transform.localScale = Vector3.one;
        turboPulseTween = turboPanel.transform
            .DOPunchScale(Vector3.one * 0.12f, 0.28f, 5, 0.7f)
            .SetUpdate(true);
    }

    private int GetEquippedBumperCapacity()
    {
        if (shop == null || !shop.HasValidCatalog ||
            shop.GetEquippedItem(SurvivalEquipmentSlot.Defense) != SurvivalEquipmentId.ReinforcedBumper)
            return 0;

        int level = shop.GetOwnedLevel(SurvivalEquipmentId.ReinforcedBumper);
        if (level <= 0)
            return 0;

        ReinforcedBumperTierData tier = shop.GetReinforcedBumperTier(level);
        return tier != null ? Mathf.Max(0, tier.absorptions) : 0;
    }

    private void OnDestroy()
    {
        turboPulseTween?.Kill();
        bumperPulseTween?.Kill();
        nitroPulseTween?.Kill();
        nitroButtonPulseTween?.Kill();
        StopNitroFeedback();

        if (nitroButton != null)
            nitroButton.onClick.RemoveListener(OnNitroPressed);

        if (root != null)
            Destroy(root);
        if (ownedCanvas != null)
            Destroy(ownedCanvas.gameObject);
    }

    private Canvas CreateFallbackCanvas()
    {
        GameObject canvasObject = new GameObject(
            "[BA Runner] Survival Equipment Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        ownedCanvas = canvas;
        return canvas;
    }

    private static Canvas FindGameplayCanvas()
    {
        Canvas[] canvases = FindObjectsOfType<Canvas>(true);
        Canvas fallback = null;

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null)
                continue;

            if (canvas.gameObject.name == "GameplayCanvas")
                return canvas;

            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay &&
                !canvas.gameObject.name.Contains("Pause") &&
                (fallback == null || canvas.sortingOrder > fallback.sortingOrder))
            {
                fallback = canvas;
            }
        }

        return fallback;
    }

    private static TMP_FontAsset FindFontAsset()
    {
        if (TMP_Settings.defaultFontAsset != null)
            return TMP_Settings.defaultFontAsset;

        TextMeshProUGUI[] texts = FindObjectsOfType<TextMeshProUGUI>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && texts[i].font != null)
                return texts[i].font;
        }

        return null;
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string name,
        TMP_FontAsset font,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.alignment = alignment;
        text.enableAutoSizing = true;
        text.fontSizeMin = Mathf.Max(12f, fontSize * 0.65f);
        text.fontSizeMax = fontSize;
        text.raycastTarget = false;
        text.text = string.Empty;
        return text;
    }
}
