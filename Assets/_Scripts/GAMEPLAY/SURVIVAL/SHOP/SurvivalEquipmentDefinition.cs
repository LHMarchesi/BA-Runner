using System.Collections.Generic;
using UnityEngine;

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
/// Shared identity and economy data. Gameplay fields live only in dedicated
/// ScriptableObject subclasses, so each asset shows only its own statistics.
/// </summary>
public class SurvivalEquipmentDefinition : ScriptableObject
{
    [Header("Identity")]
    public SurvivalEquipmentId equipmentId;
    public string displayName;
    [TextArea(2, 5)] public string description;
    public SurvivalEquipmentSlot slot;
    public Sprite icon;

    [Header("Economy")]
    [Tooltip("Index 0 = unlock MK I, index 1 = upgrade to MK II, index 2 = upgrade to MK III.")]
    [Min(0)] public List<int> upgradePrices = new List<int> { 4, 3, 5 };

    // Hidden legacy data supports migration of previous shared-definition assets.
    [HideInInspector] public List<SurvivalEquipmentTierData> tiers = new List<SurvivalEquipmentTierData>();

    public virtual int MaxLevel => 0;

    public int GetUpgradePrice(int currentOwnedLevel)
    {
        if (upgradePrices == null || currentOwnedLevel < 0 ||
            currentOwnedLevel >= upgradePrices.Count ||
            currentOwnedLevel >= MaxLevel)
            return -1;

        return Mathf.Max(0, upgradePrices[currentOwnedLevel]);
    }
}
