using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public sealed class ReinforcedBumperTierData
{
    [Min(1)] public int level = 1;
    [Min(0)] public int absorptions = 1;
}

[CreateAssetMenu(fileName = "ReinforcedBumperDefinition", menuName = "BA Runner/Survival Shop/Equipment/Reinforced Bumper")]
public sealed class ReinforcedBumperDefinition : SurvivalEquipmentDefinition
{
    [Header("Reinforced Bumper Tiers")]
    public List<ReinforcedBumperTierData> bumperTiers = new List<ReinforcedBumperTierData>();

    public override int MaxLevel => Mathf.Min(3, bumperTiers != null ? bumperTiers.Count : 0);

    public ReinforcedBumperTierData GetTier(int level)
    {
        if (bumperTiers == null || level < 1 || level > bumperTiers.Count || level > 3)
            return null;
        return bumperTiers[level - 1];
    }
}
