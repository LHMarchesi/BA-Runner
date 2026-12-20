using UnityEngine;

/// <summary>
/// Tuning for Nitro-only vehicle overtakes and near-miss rewards.
/// Keep the feature Nitro-gated in the first test version; the flag is exposed
/// so it can be opened to normal Survival later without rewriting the detector.
/// </summary>
[CreateAssetMenu(
    fileName = "SurvivalOvertakeDefinition",
    menuName = "BA Runner/Survival Shop/Overtake Definition")]
public sealed class SurvivalOvertakeDefinition : ScriptableObject
{
    [Header("Activation")]
    [Tooltip("When enabled, vehicle passes only score while Nitro Reserve is active.")]
    public bool requireNitro = true;

    [Header("Base Rewards")]
    [Min(0)] public int overtakeBaseScore = 100;
    [Min(0)] public int nearMissBonus = 75;

    [Header("Near Miss Detection")]
    [Tooltip("The closest vertical edge-to-edge gap between the player and vehicle, in world units, that qualifies as a near miss.")]
    [Min(0f)] public float nearMissMinimumSideGap = 0.02f;
    [Min(0f)] public float nearMissMaximumSideGap = 0.75f;

    [Header("Combo")]
    [Min(0.1f)] public float comboWindowSeconds = 3f;
    [Min(1f)] public float secondOvertakeMultiplier = 1.5f;
    [Min(1f)] public float thirdOvertakeMultiplier = 2f;
    [Min(1f)] public float fifthOvertakeMultiplier = 3f;

    [Header("Audio")]
    public AudioClip overtakeSound;
    public AudioClip nearMissSound;

    public float GetComboMultiplier(int streak)
    {
        if (streak >= 5) return Mathf.Max(1f, fifthOvertakeMultiplier);
        if (streak >= 3) return Mathf.Max(1f, thirdOvertakeMultiplier);
        if (streak >= 2) return Mathf.Max(1f, secondOvertakeMultiplier);
        return 1f;
    }

    public bool IsNearMissGap(float sideGap)
    {
        return sideGap >= Mathf.Max(0f, nearMissMinimumSideGap) &&
               sideGap <= Mathf.Max(nearMissMinimumSideGap, nearMissMaximumSideGap);
    }
}
