using System.Collections;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Applies the persistent Survival loadout to the current player rig.
/// All tuning values are read from dedicated ScriptableObject definitions.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalEquipmentRuntime : MonoBehaviour
{
    private PlayerController player;
    private SurvivalTrackController track;
    private WorldSpeed worldSpeed;
    private ScoreSystem scoreSystem;

    private SurvivalEquipmentId equippedEngine = (SurvivalEquipmentId)(-1);
    private int engineLevel;

    private int nitroCharges;
    private int nitroMaxCharges;
    private float nitroRechargeSeconds;
    private float nitroRechargeRemaining;
    private float nitroDurationSeconds;
    private float nitroSpeedMultiplier = 1.35f;

    private float turboSpeedMultiplier = 1f;
    private bool turboGrantsInvulnerability;
    private float turboExitInvulnerabilitySeconds = 0.75f;
    private float turboExitProtectionRemaining;
    private bool turboExitProtectionActive;
    private float turboDurationTotal;
    private float turboRemaining;
    private float nitroRemaining;

    private float appliedDistanceMultiplier = 1f;
    private float appliedScoreMultiplier = 1f;

    private bool initialized;
    private bool runStopped;
    private bool turboIgnitionActive;
    private bool nitroActive;
    private bool nitroRechargeRunning;

    private Coroutine turboRoutine;
    private Coroutine nitroRoutine;
    private Coroutine nitroRechargeRoutine;

    public SurvivalEquipmentId EquippedEngine => equippedEngine;
    public int EngineLevel => engineLevel;
    public bool IsTurboIgnitionActive => turboIgnitionActive;
    public bool IsTurboExitProtectionActive => turboExitProtectionActive;
    public float TurboExitProtectionRemaining => Mathf.Max(0f, turboExitProtectionRemaining);
    public float TurboExitProtectionProgress => turboExitInvulnerabilitySeconds <= 0f
        ? 0f
        : Mathf.Clamp01(turboExitProtectionRemaining / turboExitInvulnerabilitySeconds);
    public bool IsNitroActive => nitroActive;
    public float NitroRemaining => Mathf.Max(0f, nitroRemaining);
    public float NitroProgress => nitroDurationSeconds <= 0f ? 0f : Mathf.Clamp01(nitroRemaining / nitroDurationSeconds);
    public float NitroSpeedMultiplier => nitroSpeedMultiplier;
    public int NitroChargesRemaining => nitroCharges;
    public int NitroMaxCharges => nitroMaxCharges;
    public float NitroRechargeRemaining => Mathf.Max(0f, nitroRechargeRemaining);
    public float TurboDurationTotal => turboDurationTotal;
    public float TurboRemaining => Mathf.Max(0f, turboRemaining);
    public float TurboProgress => turboDurationTotal <= 0f ? 0f : Mathf.Clamp01(turboRemaining / turboDurationTotal);
    public float TurboSpeedMultiplier => turboSpeedMultiplier;
    public float AppliedDistanceMultiplier => appliedDistanceMultiplier;
    public float AppliedScoreMultiplier => appliedScoreMultiplier;

    public bool HasNitroEquipped =>
        equippedEngine == SurvivalEquipmentId.NitroReserve &&
        engineLevel > 0 &&
        nitroMaxCharges > 0;

    public bool CanActivateNitro =>
        initialized &&
        !runStopped &&
        !turboIgnitionActive &&
        !turboExitProtectionActive &&
        !nitroActive &&
        HasNitroEquipped &&
        nitroCharges > 0 &&
        player != null &&
        player.IsAlive &&
        Time.timeScale > 0f;

    public void Initialize(
        PlayerController playerController,
        SurvivalTrackController trackController,
        WorldSpeed speedController,
        ScoreSystem scoringSystem,
        SurvivalShopManager shop)
    {
        if (initialized)
            StopRun();

        StopAllCoroutines();

        player = playerController;
        track = trackController;
        worldSpeed = speedController;
        scoreSystem = scoringSystem;

        runStopped = false;
        initialized = true;
        turboIgnitionActive = false;
        nitroActive = false;
        nitroRechargeRunning = false;
        nitroCharges = 0;
        nitroMaxCharges = 0;
        nitroRechargeSeconds = 0f;
        nitroRechargeRemaining = 0f;
        nitroDurationSeconds = 0f;
        nitroSpeedMultiplier = 1.35f;
        turboSpeedMultiplier = 1f;
        turboGrantsInvulnerability = false;
        turboExitInvulnerabilitySeconds = 0.75f;
        turboExitProtectionRemaining = 0f;
        turboExitProtectionActive = false;
        turboDurationTotal = 0f;
        turboRemaining = 0f;
        nitroRemaining = 0f;
        appliedDistanceMultiplier = 1f;
        appliedScoreMultiplier = 1f;
        equippedEngine = (SurvivalEquipmentId)(-1);
        engineLevel = 0;

        if (player == null)
        {
            Debug.LogError("[Survival Equipment] PlayerController is missing.", this);
            return;
        }

        if (shop == null || !shop.HasValidCatalog)
        {
            player.SetSurvivalCarTint(Color.white);
            player.SetBumperAbsorptionCharges(0);
            Debug.LogWarning("[Survival Equipment] No valid Shop catalog. Default Survival behaviour will be used.", this);
            return;
        }

        // GARAGE: apply the selected paint.
        player.SetSurvivalCarTint(shop.GetEquippedCarTint());

        // DEFENSE: Reinforced Bumper.
        SurvivalEquipmentId defense = shop.GetEquippedItem(SurvivalEquipmentSlot.Defense);
        int defenseLevel = defense == SurvivalEquipmentId.ReinforcedBumper
            ? shop.GetOwnedLevel(defense)
            : 0;

        ReinforcedBumperTierData defenseTier = defenseLevel > 0
            ? shop.GetReinforcedBumperTier(defenseLevel)
            : null;

        player.SetBumperAbsorptionCharges(
            defenseTier != null ? Mathf.Max(0, defenseTier.absorptions) : 0);

        // UTILITY: Score Multiplier.
        SurvivalEquipmentId utility = shop.GetEquippedItem(SurvivalEquipmentSlot.Utility);
        int utilityLevel = utility == SurvivalEquipmentId.ScoreMultiplier
            ? shop.GetOwnedLevel(utility)
            : 0;

        ScoreMultiplierTierData utilityTier = utilityLevel > 0
            ? shop.GetScoreMultiplierTier(utilityLevel)
            : null;

        appliedScoreMultiplier = utilityTier != null
            ? Mathf.Max(1f, utilityTier.multiplier)
            : 1f;

        if (scoreSystem != null)
            scoreSystem.SetScoreMultiplier(appliedScoreMultiplier);

        // ENGINE: only one engine item can be equipped at a time.
        equippedEngine = shop.GetEquippedItem(SurvivalEquipmentSlot.Engine);
        engineLevel = (int)equippedEngine >= 0 ? shop.GetOwnedLevel(equippedEngine) : 0;

        bool engineTierLoaded = engineLevel <= 0;

        if (engineLevel > 0 && equippedEngine == SurvivalEquipmentId.OverchargeEngine)
        {
            OverchargeEngineTierData tier = shop.GetOverchargeEngineTier(engineLevel);
            engineTierLoaded = tier != null;
            if (tier != null)
            {
                appliedDistanceMultiplier = Mathf.Max(1f, tier.distanceMultiplier);
                if (track != null)
                    track.SetDistanceMultiplier(appliedDistanceMultiplier);
            }
        }
        else if (engineLevel > 0 && equippedEngine == SurvivalEquipmentId.TurboIgnition)
        {
            TurboIgnitionTierData tier = shop.GetTurboIgnitionTier(engineLevel);
            engineTierLoaded = tier != null;
            if (tier != null)
            {
                turboDurationTotal = Mathf.Max(0f, tier.durationSeconds);
                turboRemaining = turboDurationTotal;
                turboSpeedMultiplier = Mathf.Max(1f, tier.worldSpeedMultiplier);
                turboGrantsInvulnerability = tier.grantsInvulnerability;
                turboExitInvulnerabilitySeconds = Mathf.Max(0f, tier.postTurboInvulnerabilitySeconds);

                if (turboDurationTotal > 0f)
                    turboRoutine = StartCoroutine(TurboIgnitionRoutine(turboDurationTotal));
            }
        }
        else if (engineLevel > 0 && equippedEngine == SurvivalEquipmentId.NitroReserve)
        {
            NitroReserveTierData tier = shop.GetNitroReserveTier(engineLevel);
            engineTierLoaded = tier != null;
            if (tier != null)
            {
                nitroMaxCharges = Mathf.Max(0, tier.maxCharges);
                nitroCharges = nitroMaxCharges;
                nitroRechargeSeconds = Mathf.Max(0f, tier.rechargeSeconds);
                nitroDurationSeconds = Mathf.Max(0f, tier.durationSeconds);
                nitroSpeedMultiplier = Mathf.Max(1f, tier.worldSpeedMultiplier);
            }
        }

        if (engineLevel > 0 && !engineTierLoaded)
        {
            Debug.LogError(
                "[Survival Equipment] Missing tier data for " + equippedEngine + " MK" + engineLevel + ".",
                this);
        }

        Debug.Log(
            $"[Survival Equipment] Applied loadout | Engine: {equippedEngine} MK{engineLevel} | " +
            $"Defense: {defense} MK{defenseLevel} | Utility: {utility} MK{utilityLevel} | " +
            $"Overcharge: x{appliedDistanceMultiplier:0.##} | Score: x{appliedScoreMultiplier:0.##}.",
            this);
    }

    /// <summary>Returns false without consuming a charge while Turbo Ignition is active.</summary>
    public bool TryActivateNitro()
    {
        if (!CanActivateNitro)
            return false;

        nitroCharges = Mathf.Max(0, nitroCharges - 1);
        nitroRoutine = StartCoroutine(NitroRoutine());
        Debug.Log(
            "[Survival Equipment] Nitro activated: World Speed multiplier x" +
            NitroSpeedMultiplier.ToString("0.00") + ". Charges remaining: " + nitroCharges + ".",
            this);
        return true;
    }

    public void StopRun()
    {
        if (!initialized && runStopped)
            return;

        runStopped = true;
        StopAllCoroutines();

        turboRoutine = null;
        nitroRoutine = null;
        nitroRechargeRoutine = null;

        turboIgnitionActive = false;
        turboExitProtectionActive = false;
        nitroActive = false;
        nitroRechargeRunning = false;
        turboRemaining = 0f;
        turboExitProtectionRemaining = 0f;
        nitroRemaining = 0f;
        nitroRechargeRemaining = 0f;

        if (worldSpeed != null)
            worldSpeed.SetAbilitySpeedMultiplier(1f);

        if (player != null)
        {
            player.SetTemporaryInvulnerability(false);
            player.SetEquipmentForwardBoost(false);
            player.SetNitroLaneMovementAllowed(false);
            player.SetHorizontalInput(0f);
        }
    }

    private IEnumerator TurboIgnitionRoutine(float duration)
    {
        turboIgnitionActive = true;

        if (worldSpeed != null)
            worldSpeed.SetAbilitySpeedMultiplier(turboSpeedMultiplier);

        if (player != null && turboGrantsInvulnerability)
            player.SetTemporaryInvulnerability(true);

        turboRemaining = Mathf.Max(0f, duration);

        while (turboRemaining > 0f &&
               !runStopped &&
               player != null &&
               player.IsAlive)
        {
            turboRemaining = Mathf.Max(0f, turboRemaining - Time.deltaTime);
            yield return null;
        }

        // End the speed burst first, but keep the player protected for a short
        // grace window so an obstacle arriving on the exact transition frame
        // does not cause an unfair collision.
        if (worldSpeed != null)
            worldSpeed.SetAbilitySpeedMultiplier(1f);

        turboIgnitionActive = false;
        turboRemaining = 0f;

        if (turboGrantsInvulnerability &&
            turboExitInvulnerabilitySeconds > 0f &&
            !runStopped &&
            player != null &&
            player.IsAlive)
        {
            turboExitProtectionActive = true;
            turboExitProtectionRemaining = turboExitInvulnerabilitySeconds;

            while (turboExitProtectionRemaining > 0f &&
                   !runStopped &&
                   player != null &&
                   player.IsAlive)
            {
                turboExitProtectionRemaining = Mathf.Max(
                    0f,
                    turboExitProtectionRemaining - Time.deltaTime);
                yield return null;
            }
        }

        if (player != null && turboGrantsInvulnerability)
            player.SetTemporaryInvulnerability(false);

        turboExitProtectionActive = false;
        turboExitProtectionRemaining = 0f;
        turboRoutine = null;

        Debug.Log(
            "[Survival Equipment] Turbo Ignition finished. Exit protection: " +
            turboExitInvulnerabilitySeconds.ToString("0.00") + "s.",
            this);
    }

    private IEnumerator NitroRoutine()
    {
        nitroActive = true;

        // Nitro accelerates the shared world simulation, not the player's input.
        // The player keeps full Forward/Brake and lane-change control.
        if (worldSpeed != null)
            worldSpeed.SetAbilitySpeedMultiplier(nitroSpeedMultiplier);

        nitroRemaining = nitroDurationSeconds;
        while (nitroRemaining > 0f &&
               !runStopped &&
               player != null &&
               player.IsAlive)
        {
            nitroRemaining = Mathf.Max(0f, nitroRemaining - Time.deltaTime);
            yield return null;
        }
        nitroRemaining = 0f;

        if (worldSpeed != null)
            worldSpeed.SetAbilitySpeedMultiplier(1f);

        nitroActive = false;
        nitroRoutine = null;

        if (!runStopped &&
            nitroRechargeSeconds > 0f &&
            nitroCharges < nitroMaxCharges &&
            !nitroRechargeRunning)
        {
            nitroRechargeRoutine = StartCoroutine(NitroRechargeRoutine());
        }

        Debug.Log("[Survival Equipment] Nitro finished.", this);
    }

    private IEnumerator NitroRechargeRoutine()
    {
        nitroRechargeRunning = true;

        while (!runStopped && player != null && player.IsAlive && nitroCharges < nitroMaxCharges)
        {
            nitroRechargeRemaining = nitroRechargeSeconds;

            while (nitroRechargeRemaining > 0f &&
                   !runStopped &&
                   player != null &&
                   player.IsAlive)
            {
                nitroRechargeRemaining = Mathf.Max(0f, nitroRechargeRemaining - Time.deltaTime);
                yield return null;
            }

            if (runStopped || player == null || !player.IsAlive)
                break;

            nitroCharges = Mathf.Min(nitroMaxCharges, nitroCharges + 1);
            Debug.Log("[Survival Equipment] Nitro charge recharged: " + nitroCharges + "/" + nitroMaxCharges + ".", this);
        }

        nitroRechargeRunning = false;
        nitroRechargeRemaining = 0f;
        nitroRechargeRoutine = null;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void Update()
    {
        // Keyboard shortcut for Editor testing. The touch button uses the same API.
        if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame)
            TryActivateNitro();
    }
#endif

    private void OnDisable()
    {
        if (initialized)
            StopRun();
    }
}
