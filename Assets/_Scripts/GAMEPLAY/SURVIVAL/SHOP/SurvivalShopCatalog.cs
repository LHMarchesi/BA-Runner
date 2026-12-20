using System.Collections.Generic;
using UnityEngine;

/// <summary>Central product catalogue used by the runtime manager and future Shop UI.</summary>
[CreateAssetMenu(fileName = "SurvivalShopCatalog", menuName = "BA Runner/Survival Shop/Shop Catalog")]
public sealed class SurvivalShopCatalog : ScriptableObject
{
    [Header("Equipment")]
    public List<SurvivalEquipmentDefinition> equipment = new List<SurvivalEquipmentDefinition>();

    [Header("Garage Colors")]
    public List<SurvivalCarColorDefinition> carColors = new List<SurvivalCarColorDefinition>();

    public SurvivalEquipmentDefinition FindEquipment(SurvivalEquipmentId id)
    {
        if (equipment == null) return null;
        for (int i = 0; i < equipment.Count; i++)
        {
            SurvivalEquipmentDefinition definition = equipment[i];
            if (definition != null && definition.equipmentId == id)
                return definition;
        }
        return null;
    }

    public SurvivalCarColorDefinition FindColor(SurvivalCarColorId id)
    {
        if (carColors == null) return null;
        for (int i = 0; i < carColors.Count; i++)
        {
            SurvivalCarColorDefinition definition = carColors[i];
            if (definition != null && definition.colorId == id)
                return definition;
        }
        return null;
    }

    public bool ValidateCatalog(out string report)
    {
        List<string> issues = new List<string>();
        SurvivalEquipmentId[] equipmentIds = (SurvivalEquipmentId[])System.Enum.GetValues(typeof(SurvivalEquipmentId));

        if (equipment == null || equipment.Count != equipmentIds.Length)
            issues.Add("Equipment list must contain exactly " + equipmentIds.Length + " definitions.");

        for (int i = 0; i < equipmentIds.Length; i++)
        {
            SurvivalEquipmentId id = equipmentIds[i];
            SurvivalEquipmentDefinition definition = FindEquipment(id);
            if (definition == null)
            {
                issues.Add("Missing equipment definition: " + id);
                continue;
            }

            if (!HasDedicatedType(id, definition))
            {
                issues.Add(definition.displayName + " is not using its dedicated ScriptableObject type.");
                continue;
            }

            if (definition.MaxLevel != 3)
                issues.Add(definition.displayName + " must have exactly 3 upgrade tiers.");

            if (definition.upgradePrices == null || definition.upgradePrices.Count < 3)
                issues.Add(definition.displayName + " must define 3 upgrade prices.");

            if (definition.tierPresentation == null ||
                definition.tierPresentation.Count != definition.MaxLevel)
            {
                issues.Add(definition.displayName + " must define one Shop presentation description per gameplay tier.");
            }
            else
            {
                for (int level = 1; level <= definition.MaxLevel; level++)
                {
                    string tierDescription = definition.GetTierDescription(level);
                    if (string.IsNullOrWhiteSpace(tierDescription))
                        issues.Add(definition.displayName + " MK " + level + " is missing its Shop presentation description.");
                }
            }

            if (HasMissingTier(id, definition))
                issues.Add(definition.displayName + " has a null or empty MK I / MK II / MK III tier.");
        }

        SurvivalCarColorId[] colorIds = (SurvivalCarColorId[])System.Enum.GetValues(typeof(SurvivalCarColorId));
        if (carColors == null || carColors.Count != colorIds.Length)
            issues.Add("Garage Colors list must contain exactly " + colorIds.Length + " definitions.");

        for (int i = 0; i < colorIds.Length; i++)
            if (FindColor(colorIds[i]) == null)
                issues.Add("Missing car color definition: " + colorIds[i]);

        report = issues.Count == 0
            ? "Survival Shop catalog is valid. All 5 equipment assets and all garage colors are configured."
            : "Survival Shop catalog has " + issues.Count + " issue(s):\n- " + string.Join("\n- ", issues);

        return issues.Count == 0;
    }

    private static bool HasMissingTier(SurvivalEquipmentId id, SurvivalEquipmentDefinition definition)
    {
        for (int level = 1; level <= 3; level++)
        {
            switch (id)
            {
                case SurvivalEquipmentId.TurboIgnition:
                    if (((TurboIgnitionDefinition)definition).GetTier(level) == null) return true;
                    break;
                case SurvivalEquipmentId.NitroReserve:
                    if (((NitroReserveDefinition)definition).GetTier(level) == null) return true;
                    break;
                case SurvivalEquipmentId.OverchargeEngine:
                    if (((OverchargeEngineDefinition)definition).GetTier(level) == null) return true;
                    break;
                case SurvivalEquipmentId.ReinforcedBumper:
                    if (((ReinforcedBumperDefinition)definition).GetTier(level) == null) return true;
                    break;
                case SurvivalEquipmentId.ScoreMultiplier:
                    if (((ScoreMultiplierDefinition)definition).GetTier(level) == null) return true;
                    break;
            }
        }
        return false;
    }

    public static bool HasDedicatedType(SurvivalEquipmentId id, SurvivalEquipmentDefinition definition)
    {
        if (definition == null) return false;
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition: return definition is TurboIgnitionDefinition;
            case SurvivalEquipmentId.NitroReserve: return definition is NitroReserveDefinition;
            case SurvivalEquipmentId.OverchargeEngine: return definition is OverchargeEngineDefinition;
            case SurvivalEquipmentId.ReinforcedBumper: return definition is ReinforcedBumperDefinition;
            case SurvivalEquipmentId.ScoreMultiplier: return definition is ScoreMultiplierDefinition;
            default: return false;
        }
    }
}
