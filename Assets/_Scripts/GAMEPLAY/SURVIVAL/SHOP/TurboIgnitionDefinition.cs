using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public sealed class TurboIgnitionTierData
{
    [Min(1)] public int level = 1;
    [Min(0f)] public float durationSeconds = 3f;
    [Min(1f)] public float worldSpeedMultiplier = 4.5f;
    public bool grantsInvulnerability = true;
    [Min(0f)] public float postTurboInvulnerabilitySeconds = 0.75f;
}

[CreateAssetMenu(fileName = "TurboIgnitionDefinition", menuName = "BA Runner/Survival Shop/Equipment/Turbo Ignition")]
public sealed class TurboIgnitionDefinition : SurvivalEquipmentDefinition
{
    [Header("Turbo Ignition Tiers")]
    public List<TurboIgnitionTierData> turboTiers = new List<TurboIgnitionTierData>();

    public override int MaxLevel => Mathf.Min(3, turboTiers != null ? turboTiers.Count : 0);

    public TurboIgnitionTierData GetTier(int level)
    {
        if (turboTiers == null || level < 1 || level > turboTiers.Count || level > 3)
            return null;
        return turboTiers[level - 1];
    }
}
