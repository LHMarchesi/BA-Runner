using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public sealed class ScoreMultiplierTierData
{
    [Min(1)] public int level = 1;
    [Min(1f)] public float multiplier = 1.5f;
}

[CreateAssetMenu(fileName = "ScoreMultiplierDefinition", menuName = "BA Runner/Survival Shop/Equipment/Score Multiplier")]
public sealed class ScoreMultiplierDefinition : SurvivalEquipmentDefinition
{
    [Header("Score Multiplier Tiers")]
    public List<ScoreMultiplierTierData> scoreTiers = new List<ScoreMultiplierTierData>();

    public override int MaxLevel => Mathf.Min(3, scoreTiers != null ? scoreTiers.Count : 0);

    public ScoreMultiplierTierData GetTier(int level)
    {
        if (scoreTiers == null || level < 1 || level > scoreTiers.Count || level > 3)
            return null;
        return scoreTiers[level - 1];
    }
}
