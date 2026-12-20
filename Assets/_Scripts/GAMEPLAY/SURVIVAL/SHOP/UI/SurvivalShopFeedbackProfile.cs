using UnityEngine;

/// <summary>
/// Assignable audio and motion tuning for the Survival Shop interaction layer.
/// Keep product copy, prices and upgrade values in their own item ScriptableObjects.
/// This profile contains presentation settings only.
/// </summary>
[CreateAssetMenu(
    fileName = "SurvivalShopFeedbackProfile",
    menuName = "BA Runner/Survival Shop/Feedback Profile")]
public sealed class SurvivalShopFeedbackProfile : ScriptableObject
{
    [Header("Audio - temporary prototype SFX; replace through this profile later")]
    public AudioClip hoverClip;
    public AudioClip selectClip;
    public AudioClip clickClip;
    public AudioClip navigationClip;
    public AudioClip unlockSuccessClip;
    public AudioClip upgradeSuccessClip;
    public AudioClip equipSuccessClip;
    public AudioClip insufficientStarsClip;
    public AudioClip lockedClip;
    public AudioClip maxLevelClip;
    public AudioClip alreadyEquippedClip;
    public AudioClip invalidActionClip;

    [Header("Button Motion")]
    [Range(1f, 1.12f)] public float hoverScale = 1.025f;
    [Range(0.85f, 1f)] public float pressedScale = 0.955f;
    [Min(0f)] public float hoverDuration = 0.12f;
    [Min(0f)] public float hoverSoundCooldown = 0.075f;
    [Min(0f)] public float pressDuration = 0.075f;
    [Min(0f)] public float releaseDuration = 0.14f;

    [Header("Screen Transitions")]
    [Min(0f)] public float screenOpenDuration = 0.24f;
    [Min(0f)] public float screenCloseDuration = 0.16f;
    [Range(0.85f, 1f)] public float screenStartScale = 0.975f;

    [Header("Category and Product Transitions")]
    [Min(0f)] public float categoryFadeOutDuration = 0.08f;
    [Min(0f)] public float categoryFadeInDuration = 0.16f;
    [Min(0f)] public float categorySlideDistance = 16f;
    [Min(0f)] public float detailsTransitionDuration = 0.14f;
    [Min(0f)] public float cardEntranceDuration = 0.16f;
    [Min(0f)] public float cardEntranceStagger = 0.025f;

    [Header("Feedback and Balance")]
    [Min(0f)] public float inlineFeedbackFadeIn = 0.12f;
    [Min(0f)] public float inlineFeedbackHold = 1.65f;
    [Min(0f)] public float inlineFeedbackFadeOut = 0.18f;
    [Min(0f)] public float balanceCountDuration = 0.38f;
    [Min(0f)] public float pulseDuration = 0.28f;
    [Range(0f, 0.5f)] public float pulseStrength = 0.10f;

    [Header("Input Safety")]
    [Tooltip("Prevents rapid repeated UI actions. SurvivalShopManager also guards direct calls.")]
    [Min(0.1f)] public float actionDebounceSeconds = 0.48f;
}
