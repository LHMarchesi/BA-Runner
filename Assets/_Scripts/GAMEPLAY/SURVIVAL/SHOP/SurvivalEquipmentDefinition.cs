using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Presentation copy for one purchasable equipment level.
/// Index 0 in the parent definition represents MK I, index 1 MK II, etc.
/// Gameplay numbers remain in the concrete equipment tier data.
/// </summary>
[System.Serializable]
public sealed class SurvivalEquipmentTierPresentation
{
    [TextArea(2, 4)]
    public string description;
}

/// <summary>
/// Legacy tier payload retained only to support importing old shared-definition
/// assets. New equipment assets use one dedicated tier type per product.
/// </summary>
[System.Serializable]
public sealed class SurvivalEquipmentTierData
{
    [Min(1)] public int level = 1;

    [Header("Legacy Turbo Ignition")]
    [Min(0f)] public float turboDurationSeconds;
    [Min(1f)] public float turboWorldSpeedMultiplier = 1f;
    public bool grantsInvulnerability;

    [Header("Legacy Nitro Reserve")]
    [Min(0f)] public float nitroDurationSeconds;
    [Min(1f)] public float nitroWorldSpeedMultiplier = 1f;
    [Min(0)] public int nitroMaxCharges;
    [Min(0f)] public float nitroRechargeSeconds;

    [Header("Legacy Overcharge Engine")]
    [Min(1f)] public float distanceMultiplier = 1f;

    [Header("Legacy Reinforced Bumper")]
    [Min(0)] public int bumperAbsorptions;

    [Header("Legacy Score Multiplier")]
    [Min(1f)] public float scoreMultiplier = 1f;
}

/// <summary>
/// Shared identity, presentation and economy data. The Shop UI reads all
/// product-facing content from these ScriptableObjects; PlayerPrefs only store
/// the player's purchases, upgrades and equipped selections.
/// Gameplay fields live in dedicated ScriptableObject subclasses.
/// </summary>
public class SurvivalEquipmentDefinition : ScriptableObject
{
    [Header("Identity")]
    public SurvivalEquipmentId equipmentId;
    public string displayName;
    [TextArea(2, 5)] public string description;
    public SurvivalEquipmentSlot slot;

    [Header("Shop Visual")]
    [Tooltip("Shared product image used by every equipment card. Assign one Sprite per equipment asset.")]
    public Sprite icon;

    [Header("Shop Tier Presentation")]
    [Tooltip("One presentation entry per gameplay tier: index 0 = MK I, index 1 = MK II, index 2 = MK III.")]
    public List<SurvivalEquipmentTierPresentation> tierPresentation =
        new List<SurvivalEquipmentTierPresentation>();

    [Header("Economy")]
    [Tooltip("Index 0 = unlock MK I, index 1 = upgrade to MK II, index 2 = upgrade to MK III.")]
    [Min(0)] public List<int> upgradePrices = new List<int> { 4, 3, 5 };

    // Hidden legacy data supports migration of previous shared-definition assets.
    [HideInInspector] public List<SurvivalEquipmentTierData> tiers = new List<SurvivalEquipmentTierData>();

    public virtual int MaxLevel => 0;

    public string GetTierDescription(int level)
    {
        int index = level - 1;
        if (tierPresentation == null ||
            index < 0 ||
            index >= tierPresentation.Count ||
            tierPresentation[index] == null)
            return string.Empty;

        return tierPresentation[index].description ?? string.Empty;
    }

    public int GetUpgradePrice(int currentOwnedLevel)
    {
        if (upgradePrices == null || currentOwnedLevel < 0 ||
            currentOwnedLevel >= upgradePrices.Count ||
            currentOwnedLevel >= MaxLevel)
            return -1;

        return Mathf.Max(0, upgradePrices[currentOwnedLevel]);
    }
}
