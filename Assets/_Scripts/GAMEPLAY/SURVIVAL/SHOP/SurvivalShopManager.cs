using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Persistent offline Survival Shop profile. ScriptableObjects are the single
/// source of product tuning; PlayerPrefs store purchases, upgrades, loadout and paint.
/// Survival never awards stars: purchases only spend Story Mode currency.
/// </summary>
[DefaultExecutionOrder(-9000)]
public sealed class SurvivalShopManager : MonoBehaviour
{
    public static SurvivalShopManager Instance { get; private set; }

    public event Action ShopDataChanged;
    public event Action LoadoutChanged;
    public event Action CarColorChanged;

    private const string KeyPrefix = "BA.SurvivalShop.v1.";
    private const int MaxEquipmentLevel = 3;
    private const int Unequipped = -1;
    private const string CatalogResourceName = "SurvivalShopCatalog";
    private const float DuplicateActionGuardSeconds = 0.42f;

    private readonly Dictionary<string, float> recentActionTimes = new Dictionary<string, float>();
    private SurvivalShopCatalog catalog;
    private bool catalogIsValid;

    public SurvivalShopCatalog Catalog => catalog;
    public bool HasValidCatalog => catalog != null && catalogIsValid;
    public int CurrencyBalance => StarCurrencyManager.Instance != null ? StarCurrencyManager.Instance.Balance : 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static SurvivalShopManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        GameObject root = new GameObject("[BA Runner] Survival Shop");
        return root.AddComponent<SurvivalShopManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        LoadCatalog();

        // Never sanitize saved data when catalog references are incomplete.
        // This prevents a missing asset from zeroing previous purchases.
        if (catalogIsValid)
            SanitizeData();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void LoadCatalog()
    {
        catalog = Resources.Load<SurvivalShopCatalog>(CatalogResourceName);
        if (catalog == null)
        {
            catalogIsValid = false;
            Debug.LogError(
                "[Survival Shop] Resources/SurvivalShopCatalog.asset was not found. " +
                "Run BA Runner > Survival Shop > Create or Repair Default Catalog.",
                this);
            return;
        }

        catalogIsValid = catalog.ValidateCatalog(out string report);
        if (catalogIsValid)
            Debug.Log("[Survival Shop] " + report, catalog);
        else
            Debug.LogError("[Survival Shop] " + report + " Existing shop PlayerPrefs were left untouched.", catalog);
    }

    // ---------------------------------------------------------------------
    // Catalogue API for Survival runtime and future Shop UI
    // ---------------------------------------------------------------------

    public SurvivalEquipmentDefinition GetEquipmentDefinition(SurvivalEquipmentId item)
        => HasValidCatalog ? catalog.FindEquipment(item) : null;

    public SurvivalCarColorDefinition GetColorDefinition(SurvivalCarColorId color)
        => HasValidCatalog ? catalog.FindColor(color) : null;

    public int GetOwnedLevel(SurvivalEquipmentId item)
        => Mathf.Clamp(PlayerPrefs.GetInt(GetItemLevelKey(item), 0), 0, MaxEquipmentLevel);

    public int GetNextUpgradePrice(SurvivalEquipmentId item)
    {
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        return definition != null ? definition.GetUpgradePrice(GetOwnedLevel(item)) : -1;
    }

    public SurvivalEquipmentSlot GetSlotForItem(SurvivalEquipmentId item)
    {
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        return definition != null ? definition.slot : SurvivalEquipmentSlot.Engine;
    }

    public SurvivalEquipmentId GetEquippedItem(SurvivalEquipmentSlot slot)
    {
        int raw = PlayerPrefs.GetInt(GetSlotKey(slot), Unequipped);
        if (!Enum.IsDefined(typeof(SurvivalEquipmentId), raw))
            return (SurvivalEquipmentId)Unequipped;

        SurvivalEquipmentId item = (SurvivalEquipmentId)raw;
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        if (definition == null || definition.slot != slot || GetOwnedLevel(item) <= 0)
            return (SurvivalEquipmentId)Unequipped;

        return item;
    }

    public bool IsEquipped(SurvivalEquipmentId item)
        => GetEquippedItem(GetSlotForItem(item)) == item;

    public string GetEquipmentDisplayName(SurvivalEquipmentId item)
    {
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        return definition != null && !string.IsNullOrWhiteSpace(definition.displayName)
            ? definition.displayName
            : item.ToString();
    }

    public TurboIgnitionTierData GetTurboIgnitionTier(int level)
    {
        TurboIgnitionDefinition definition = GetEquipmentDefinition(SurvivalEquipmentId.TurboIgnition) as TurboIgnitionDefinition;
        return definition != null ? definition.GetTier(level) : null;
    }

    public NitroReserveTierData GetNitroReserveTier(int level)
    {
        NitroReserveDefinition definition = GetEquipmentDefinition(SurvivalEquipmentId.NitroReserve) as NitroReserveDefinition;
        return definition != null ? definition.GetTier(level) : null;
    }

    public OverchargeEngineTierData GetOverchargeEngineTier(int level)
    {
        OverchargeEngineDefinition definition = GetEquipmentDefinition(SurvivalEquipmentId.OverchargeEngine) as OverchargeEngineDefinition;
        return definition != null ? definition.GetTier(level) : null;
    }

    public ReinforcedBumperTierData GetReinforcedBumperTier(int level)
    {
        ReinforcedBumperDefinition definition = GetEquipmentDefinition(SurvivalEquipmentId.ReinforcedBumper) as ReinforcedBumperDefinition;
        return definition != null ? definition.GetTier(level) : null;
    }

    public ScoreMultiplierTierData GetScoreMultiplierTier(int level)
    {
        ScoreMultiplierDefinition definition = GetEquipmentDefinition(SurvivalEquipmentId.ScoreMultiplier) as ScoreMultiplierDefinition;
        return definition != null ? definition.GetTier(level) : null;
    }

    public SurvivalCarColorId EquippedCarColor
    {
        get
        {
            int raw = PlayerPrefs.GetInt(KeyPrefix + "EquippedColor", (int)SurvivalCarColorId.Original);
            if (!Enum.IsDefined(typeof(SurvivalCarColorId), raw))
                return SurvivalCarColorId.Original;

            SurvivalCarColorId color = (SurvivalCarColorId)raw;
            return GetColorDefinition(color) != null ? color : SurvivalCarColorId.Original;
        }
    }

    public Color GetEquippedCarTint()
    {
        SurvivalCarColorDefinition definition = GetColorDefinition(EquippedCarColor);
        return definition != null ? definition.tint : Color.white;
    }

    // ---------------------------------------------------------------------
    // Purchase / equip
    // ---------------------------------------------------------------------

    public bool TryPurchaseUpgrade(SurvivalEquipmentId item, out string message)
    {
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        if (definition == null)
        {
            message = "Missing or invalid ScriptableObject definition for " + item + ".";
            return false;
        }

        int currentLevel = GetOwnedLevel(item);
        int price = definition.GetUpgradePrice(currentLevel);
        if (price < 0)
        {
            message = definition.displayName + " is already at its maximum level.";
            return false;
        }

        string actionKey = "PURCHASE_EQUIPMENT_" + item;
        if (!TryAcquireActionGuard(actionKey, out message))
            return false;

        int nextLevel = currentLevel + 1;
        string reason = "Survival Shop: " + definition.displayName + " MK " + ToRoman(nextLevel);
        if (price > 0)
        {
            if (StarCurrencyManager.Instance == null)
            {
                ReleaseActionGuard(actionKey);
                message = "Currency manager is not available.";
                return false;
            }

            if (!StarCurrencyManager.Instance.TrySpend(price, reason))
            {
                ReleaseActionGuard(actionKey);
                message = "Not enough stars. Required: " + price + ", available: " + CurrencyBalance + ".";
                return false;
            }
        }

        PlayerPrefs.SetInt(GetItemLevelKey(item), nextLevel);

        // First purchase equips the item automatically only when its slot is empty.
        SurvivalEquipmentSlot slot = definition.slot;
        if (PlayerPrefs.GetInt(GetSlotKey(slot), Unequipped) == Unequipped)
            PlayerPrefs.SetInt(GetSlotKey(slot), (int)item);

        PlayerPrefs.Save();
        ShopDataChanged?.Invoke();
        LoadoutChanged?.Invoke();

        message = definition.displayName + " upgraded to MK " + ToRoman(nextLevel) + ".";
        Debug.Log("[Survival Shop] " + message + " Cost: " + price + " stars.");
        return true;
    }

    public bool TryEquip(SurvivalEquipmentId item, out string message)
    {
        SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
        if (definition == null)
        {
            message = "Missing or invalid ScriptableObject definition for " + item + ".";
            return false;
        }

        if (GetOwnedLevel(item) <= 0)
        {
            message = "Purchase " + definition.displayName + " before equipping it.";
            return false;
        }

        if (IsEquipped(item))
        {
            message = definition.displayName + " is already equipped.";
            return false;
        }

        if (!TryAcquireActionGuard("EQUIP_EQUIPMENT_" + item, out message))
            return false;

        PlayerPrefs.SetInt(GetSlotKey(definition.slot), (int)item);
        PlayerPrefs.Save();
        LoadoutChanged?.Invoke();

        message = definition.displayName + " equipped in " + definition.slot + ". It will apply on the next Survival run.";
        Debug.Log("[Survival Shop] " + message);
        return true;
    }

    public void Unequip(SurvivalEquipmentSlot slot)
    {
        PlayerPrefs.SetInt(GetSlotKey(slot), Unequipped);
        PlayerPrefs.Save();
        LoadoutChanged?.Invoke();
    }

    // ---------------------------------------------------------------------
    // Garage
    // ---------------------------------------------------------------------

    public bool IsColorUnlocked(SurvivalCarColorId color)
    {
        SurvivalCarColorDefinition definition = GetColorDefinition(color);
        if (definition == null) return false;
        if (definition.unlockedByDefault) return true;
        return PlayerPrefs.GetInt(GetColorOwnedKey(color), 0) == 1;
    }

    public int GetColorPrice(SurvivalCarColorId color)
    {
        SurvivalCarColorDefinition definition = GetColorDefinition(color);
        return definition != null ? Mathf.Max(0, definition.price) : -1;
    }

    public bool TryPurchaseColor(SurvivalCarColorId color, out string message)
    {
        SurvivalCarColorDefinition definition = GetColorDefinition(color);
        if (definition == null)
        {
            message = "Missing ScriptableObject color definition for " + color + ".";
            return false;
        }

        if (IsColorUnlocked(color))
        {
            message = definition.displayName + " paint is already unlocked.";
            return false;
        }

        string actionKey = "PURCHASE_COLOR_" + color;
        if (!TryAcquireActionGuard(actionKey, out message))
            return false;

        int price = Mathf.Max(0, definition.price);
        if (price > 0 &&
            (StarCurrencyManager.Instance == null ||
             !StarCurrencyManager.Instance.TrySpend(price, "Survival Shop: " + definition.displayName + " paint")))
        {
            ReleaseActionGuard(actionKey);
            message = "Not enough stars to unlock " + definition.displayName + " paint.";
            return false;
        }

        PlayerPrefs.SetInt(GetColorOwnedKey(color), 1);
        PlayerPrefs.Save();
        ShopDataChanged?.Invoke();

        message = definition.displayName + " paint unlocked.";
        Debug.Log("[Survival Shop] " + message);
        return true;
    }

    public bool TryEquipColor(SurvivalCarColorId color, out string message)
    {
        SurvivalCarColorDefinition definition = GetColorDefinition(color);
        if (definition == null)
        {
            message = "Missing ScriptableObject color definition for " + color + ".";
            return false;
        }

        if (!IsColorUnlocked(color))
        {
            message = "Unlock " + definition.displayName + " paint before equipping it.";
            return false;
        }

        if (EquippedCarColor == color)
        {
            message = definition.displayName + " paint is already equipped.";
            return false;
        }

        if (!TryAcquireActionGuard("EQUIP_COLOR_" + color, out message))
            return false;

        PlayerPrefs.SetInt(KeyPrefix + "EquippedColor", (int)color);
        PlayerPrefs.Save();
        CarColorChanged?.Invoke();

        message = definition.displayName + " paint equipped. It will apply on the next Survival run.";
        return true;
    }

    private void ReleaseActionGuard(string actionKey)
    {
        if (!string.IsNullOrEmpty(actionKey))
            recentActionTimes.Remove(actionKey);
    }

    private bool TryAcquireActionGuard(string actionKey, out string message)
    {
        float now = Time.unscaledTime;
        if (recentActionTimes.TryGetValue(actionKey, out float lastActionTime) &&
            now - lastActionTime < DuplicateActionGuardSeconds)
        {
            message = "This action was already received. Please wait a moment.";
            return false;
        }

        recentActionTimes[actionKey] = now;
        message = string.Empty;
        return true;
    }

    // ---------------------------------------------------------------------
    // Save management / developer tools
    // ---------------------------------------------------------------------

    public void ResetForNewProfile()
    {
        recentActionTimes.Clear();

        foreach (SurvivalEquipmentId item in Enum.GetValues(typeof(SurvivalEquipmentId)))
            PlayerPrefs.DeleteKey(GetItemLevelKey(item));

        foreach (SurvivalEquipmentSlot slot in Enum.GetValues(typeof(SurvivalEquipmentSlot)))
            PlayerPrefs.DeleteKey(GetSlotKey(slot));

        foreach (SurvivalCarColorId color in Enum.GetValues(typeof(SurvivalCarColorId)))
            PlayerPrefs.DeleteKey(GetColorOwnedKey(color));

        PlayerPrefs.DeleteKey(KeyPrefix + "EquippedColor");
        PlayerPrefs.Save();

        ShopDataChanged?.Invoke();
        LoadoutChanged?.Invoke();
        CarColorChanged?.Invoke();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public void DeveloperSetAllEquipmentLevels(int level)
    {
        int safeLevel = Mathf.Clamp(level, 0, MaxEquipmentLevel);
        foreach (SurvivalEquipmentId item in Enum.GetValues(typeof(SurvivalEquipmentId)))
            PlayerPrefs.SetInt(GetItemLevelKey(item), safeLevel);

        PlayerPrefs.SetInt(GetSlotKey(SurvivalEquipmentSlot.Engine), (int)SurvivalEquipmentId.TurboIgnition);
        PlayerPrefs.SetInt(GetSlotKey(SurvivalEquipmentSlot.Defense), (int)SurvivalEquipmentId.ReinforcedBumper);
        PlayerPrefs.SetInt(GetSlotKey(SurvivalEquipmentSlot.Utility), (int)SurvivalEquipmentId.ScoreMultiplier);
        PlayerPrefs.Save();

        ShopDataChanged?.Invoke();
        LoadoutChanged?.Invoke();
        Debug.Log("[Survival Shop] Developer set all equipment to MK " + safeLevel + ".");
    }
#endif

    private void SanitizeData()
    {
        foreach (SurvivalEquipmentId item in Enum.GetValues(typeof(SurvivalEquipmentId)))
        {
            int value = Mathf.Clamp(PlayerPrefs.GetInt(GetItemLevelKey(item), 0), 0, MaxEquipmentLevel);
            SurvivalEquipmentDefinition definition = GetEquipmentDefinition(item);
            if (definition != null)
                value = Mathf.Min(value, definition.MaxLevel);
            else
                value = 0;

            PlayerPrefs.SetInt(GetItemLevelKey(item), value);
        }

        foreach (SurvivalEquipmentSlot slot in Enum.GetValues(typeof(SurvivalEquipmentSlot)))
        {
            string key = GetSlotKey(slot);
            if (!PlayerPrefs.HasKey(key))
                PlayerPrefs.SetInt(key, Unequipped);

            SurvivalEquipmentId equipped = GetEquippedItem(slot);
            if ((int)equipped == Unequipped || GetOwnedLevel(equipped) <= 0)
                PlayerPrefs.SetInt(key, Unequipped);
        }

        foreach (SurvivalCarColorId color in Enum.GetValues(typeof(SurvivalCarColorId)))
        {
            SurvivalCarColorDefinition definition = GetColorDefinition(color);
            if (definition != null && definition.unlockedByDefault)
                PlayerPrefs.SetInt(GetColorOwnedKey(color), 1);
        }

        SurvivalCarColorId equippedColor = EquippedCarColor;
        if (!IsColorUnlocked(equippedColor))
            PlayerPrefs.SetInt(KeyPrefix + "EquippedColor", (int)SurvivalCarColorId.Original);

        PlayerPrefs.Save();
    }

    private static string GetItemLevelKey(SurvivalEquipmentId item)
        => KeyPrefix + "Equipment." + item + ".Level";

    private static string GetSlotKey(SurvivalEquipmentSlot slot)
        => KeyPrefix + "Loadout." + slot;

    private static string GetColorOwnedKey(SurvivalCarColorId color)
        => KeyPrefix + "Color." + color + ".Owned";

    private static string ToRoman(int value)
    {
        switch (value)
        {
            case 1: return "I";
            case 2: return "II";
            default: return "III";
        }
    }
}
