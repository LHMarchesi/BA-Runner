using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public sealed class OverchargeEngineTierData
{
    [Min(1)] public int level = 1;
    [Min(1f)] public float distanceMultiplier = 1.1f;
}

[CreateAssetMenu(fileName = "OverchargeEngineDefinition", menuName = "BA Runner/Survival Shop/Equipment/Overcharge Engine")]
public sealed class OverchargeEngineDefinition : SurvivalEquipmentDefinition
{
    [Header("Overcharge Engine Tiers")]
    public List<OverchargeEngineTierData> overchargeTiers = new List<OverchargeEngineTierData>();

    public override int MaxLevel => Mathf.Min(3, overchargeTiers != null ? overchargeTiers.Count : 0);

    public OverchargeEngineTierData GetTier(int level)
    {
        if (overchargeTiers == null || level < 1 || level > overchargeTiers.Count || level > 3)
            return null;
        return overchargeTiers[level - 1];
    }
}
