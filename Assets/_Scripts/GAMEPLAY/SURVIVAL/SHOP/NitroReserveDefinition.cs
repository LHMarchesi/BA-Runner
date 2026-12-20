using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public sealed class NitroReserveTierData
{
    [Min(1)] public int level = 1;
    [Min(0f)] public float durationSeconds = 3f;
    [Min(1f)] public float worldSpeedMultiplier = 1.35f;
    [Min(0)] public int maxCharges = 1;
    [Min(0f)] public float rechargeSeconds;
}

[CreateAssetMenu(fileName = "NitroReserveDefinition", menuName = "BA Runner/Survival Shop/Equipment/Nitro Reserve")]
public sealed class NitroReserveDefinition : SurvivalEquipmentDefinition
{
    [Header("Nitro Reserve Tiers")]
    public List<NitroReserveTierData> nitroTiers = new List<NitroReserveTierData>();

    public override int MaxLevel => Mathf.Min(3, nitroTiers != null ? nitroTiers.Count : 0);

    public NitroReserveTierData GetTier(int level)
    {
        if (nitroTiers == null || level < 1 || level > nitroTiers.Count || level > 3)
            return null;
        return nitroTiers[level - 1];
    }
}
