#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Creates missing default Survival Shop assets and repairs canonical IDs/references.
/// Existing tier values, prices, icons and descriptions are preserved whenever present.
/// </summary>
public static class SurvivalShopCatalogFactory
{
    private const string Root = "Assets/_Data/SURVIVAL/SHOP";
    private const string EquipmentFolder = Root + "/Equipment/Definitions";
    private const string ColorsFolder = Root + "/Garage/Colors";
    private const string ResourcesFolder = Root + "/Resources";
    private const string CatalogPath = ResourcesFolder + "/SurvivalShopCatalog.asset";

    [MenuItem("BA Runner/Survival Shop/Create or Repair Default Catalog")]
    public static void CreateOrRepairDefaultCatalog()
    {
        EnsureFolder("Assets/_Data");
        EnsureFolder("Assets/_Data/SURVIVAL");
        EnsureFolder(Root);
        EnsureFolder(Root + "/Equipment");
        EnsureFolder(EquipmentFolder);
        EnsureFolder(Root + "/Garage");
        EnsureFolder(ColorsFolder);
        EnsureFolder(ResourcesFolder);

        SurvivalShopCatalog catalog = AssetDatabase.LoadAssetAtPath<SurvivalShopCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<SurvivalShopCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        List<SurvivalEquipmentDefinition> equipment = new List<SurvivalEquipmentDefinition>();
        SurvivalEquipmentId[] equipmentIds = (SurvivalEquipmentId[])Enum.GetValues(typeof(SurvivalEquipmentId));

        for (int i = 0; i < equipmentIds.Length; i++)
        {
            SurvivalEquipmentId id = equipmentIds[i];
            SurvivalEquipmentDefinition definition = GetOrCreateEquipment(catalog, id);
            if (definition == null)
            {
                Debug.LogError("[Survival Shop Factory] Could not create or repair " + id + ".");
                return;
            }

            equipment.Add(definition);
            EditorUtility.SetDirty(definition);
        }

        List<SurvivalCarColorDefinition> colors = new List<SurvivalCarColorDefinition>();
        SurvivalCarColorId[] colorIds = (SurvivalCarColorId[])Enum.GetValues(typeof(SurvivalCarColorId));
        for (int i = 0; i < colorIds.Length; i++)
        {
            SurvivalCarColorDefinition color = GetOrCreateColor(catalog, colorIds[i]);
            if (color == null)
            {
                Debug.LogError("[Survival Shop Factory] Could not create or repair color " + colorIds[i] + ".");
                return;
            }

            colors.Add(color);
            EditorUtility.SetDirty(color);
        }

        catalog.equipment = equipment;
        catalog.carColors = colors;
        EditorUtility.SetDirty(catalog);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = catalog;

        if (catalog.ValidateCatalog(out string report))
        {
            Debug.Log("[Survival Shop Factory] " + report, catalog);
            EditorUtility.DisplayDialog(
                "Survival Shop Catalog",
                "Catalog created/repaired successfully.\n\n" +
                "5 dedicated equipment definitions and 6 garage colors are assigned.\n" +
                "Existing prices, tier values and assigned icons are preserved. Missing Shop tier descriptions are filled from safe defaults.",
                "OK");
        }
        else
        {
            Debug.LogError("[Survival Shop Factory] " + report, catalog);
            EditorUtility.DisplayDialog("Survival Shop Catalog", report, "OK");
        }
    }

    [MenuItem("BA Runner/Survival Shop/Validate Catalog")]
    public static void ValidateCatalog()
    {
        SurvivalShopCatalog catalog = AssetDatabase.LoadAssetAtPath<SurvivalShopCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogError("[Survival Shop] Catalog not found at " + CatalogPath + ". Run Create or Repair Default Catalog first.");
            return;
        }

        if (catalog.ValidateCatalog(out string report))
            Debug.Log("[Survival Shop] " + report, catalog);
        else
            Debug.LogError("[Survival Shop] " + report, catalog);

        EditorUtility.DisplayDialog("Survival Shop Catalog", report, "OK");
    }

    private static SurvivalEquipmentDefinition GetOrCreateEquipment(
        SurvivalShopCatalog catalog,
        SurvivalEquipmentId id)
    {
        string path = EquipmentFolder + "/" + id + "Definition.asset";
        SurvivalEquipmentDefinition definition = AssetDatabase.LoadAssetAtPath<SurvivalEquipmentDefinition>(path);

        if (definition == null || !SurvivalShopCatalog.HasDedicatedType(id, definition))
        {
            // Reuse an already-created dedicated asset even if its serialized id
            // was wrong in an earlier migration. The concrete type is authoritative.
            SurvivalEquipmentDefinition typedExisting = FindByDedicatedType(catalog, id);
            if (typedExisting != null)
                definition = typedExisting;
        }

        SurvivalEquipmentDefinition legacySource = catalog != null ? catalog.FindEquipment(id) : null;

        if (definition == null || !SurvivalShopCatalog.HasDedicatedType(id, definition))
        {
            definition = CreateDedicatedInstance(id);
            if (definition == null)
                return null;

            ApplyDefaultCommonData(definition, id);
            MigrateLegacyTiers(definition, legacySource, id);

            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                path = AssetDatabase.GenerateUniqueAssetPath(EquipmentFolder + "/" + id + "Definition_Generated.asset");

            AssetDatabase.CreateAsset(definition, path);
        }
        else
        {
            // Always repair canonical identity/slot; preserve tuning, prices and visuals.
            definition.equipmentId = id;
            definition.slot = GetDefaultSlot(id);

            if (string.IsNullOrWhiteSpace(definition.displayName))
                definition.displayName = GetDefaultName(id);
            if (string.IsNullOrWhiteSpace(definition.description))
                definition.description = GetDefaultDescription(id);

            EnsurePrices(definition, id);
            EnsureTiers(definition, id);
        }

        definition.equipmentId = id;
        definition.slot = GetDefaultSlot(id);
        EnsurePrices(definition, id);
        EnsureTiers(definition, id);
        EnsureTierPresentation(definition, id);
        return definition;
    }

    private static SurvivalEquipmentDefinition FindByDedicatedType(
        SurvivalShopCatalog catalog,
        SurvivalEquipmentId id)
    {
        if (catalog == null || catalog.equipment == null)
            return null;

        Type requiredType = GetDedicatedType(id);
        for (int i = 0; i < catalog.equipment.Count; i++)
        {
            SurvivalEquipmentDefinition candidate = catalog.equipment[i];
            if (candidate != null && candidate.GetType() == requiredType)
                return candidate;
        }

        return null;
    }

    private static Type GetDedicatedType(SurvivalEquipmentId id)
    {
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition: return typeof(TurboIgnitionDefinition);
            case SurvivalEquipmentId.NitroReserve: return typeof(NitroReserveDefinition);
            case SurvivalEquipmentId.OverchargeEngine: return typeof(OverchargeEngineDefinition);
            case SurvivalEquipmentId.ReinforcedBumper: return typeof(ReinforcedBumperDefinition);
            case SurvivalEquipmentId.ScoreMultiplier: return typeof(ScoreMultiplierDefinition);
            default: return typeof(SurvivalEquipmentDefinition);
        }
    }

    private static SurvivalEquipmentDefinition CreateDedicatedInstance(SurvivalEquipmentId id)
    {
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition: return ScriptableObject.CreateInstance<TurboIgnitionDefinition>();
            case SurvivalEquipmentId.NitroReserve: return ScriptableObject.CreateInstance<NitroReserveDefinition>();
            case SurvivalEquipmentId.OverchargeEngine: return ScriptableObject.CreateInstance<OverchargeEngineDefinition>();
            case SurvivalEquipmentId.ReinforcedBumper: return ScriptableObject.CreateInstance<ReinforcedBumperDefinition>();
            case SurvivalEquipmentId.ScoreMultiplier: return ScriptableObject.CreateInstance<ScoreMultiplierDefinition>();
            default: return null;
        }
    }

    private static void ApplyDefaultCommonData(SurvivalEquipmentDefinition target, SurvivalEquipmentId id)
    {
        target.equipmentId = id;
        target.displayName = GetDefaultName(id);
        target.description = GetDefaultDescription(id);
        target.slot = GetDefaultSlot(id);
        target.upgradePrices = GetDefaultPrices(id);
        target.tierPresentation = GetDefaultTierPresentation(id);
    }

    private static void EnsureTierPresentation(SurvivalEquipmentDefinition definition, SurvivalEquipmentId id)
    {
        List<SurvivalEquipmentTierPresentation> defaults = GetDefaultTierPresentation(id);
        if (definition.tierPresentation == null)
            definition.tierPresentation = new List<SurvivalEquipmentTierPresentation>();

        while (definition.tierPresentation.Count < 3)
            definition.tierPresentation.Add(null);

        if (definition.tierPresentation.Count > 3)
            definition.tierPresentation.RemoveRange(3, definition.tierPresentation.Count - 3);

        for (int i = 0; i < 3; i++)
        {
            if (definition.tierPresentation[i] == null)
                definition.tierPresentation[i] = new SurvivalEquipmentTierPresentation();

            if (string.IsNullOrWhiteSpace(definition.tierPresentation[i].description))
                definition.tierPresentation[i].description = defaults[i].description;
        }
    }

    private static List<SurvivalEquipmentTierPresentation> GetDefaultTierPresentation(SurvivalEquipmentId id)
    {
        string[] descriptions;
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition:
                descriptions = new[]
                {
                    "Starts the run with a high-speed launch and temporary protection.",
                    "Extends the opening Turbo burst.",
                    "Provides the longest opening Turbo burst."
                };
                break;

            case SurvivalEquipmentId.NitroReserve:
                descriptions = new[]
                {
                    "Temporarily increases World Speed while preserving full player control.",
                    "Adds a second Nitro charge for another scoring opportunity.",
                    "Keeps two charges and adds an automatic recharge after its cooldown."
                };
                break;

            case SurvivalEquipmentId.OverchargeEngine:
                descriptions = new[]
                {
                    "Increases the effective distance gained during a run.",
                    "Further increases effective distance and stage progress.",
                    "Provides the highest effective-distance bonus."
                };
                break;

            case SurvivalEquipmentId.ReinforcedBumper:
                descriptions = new[]
                {
                    "Absorbs one collision per run.",
                    "Absorbs two collisions per run.",
                    "Absorbs three collisions per run."
                };
                break;

            default:
                descriptions = new[]
                {
                    "Increases the score earned during Survival.",
                    "Provides a stronger score multiplier.",
                    "Provides the highest score multiplier."
                };
                break;
        }

        List<SurvivalEquipmentTierPresentation> result = new List<SurvivalEquipmentTierPresentation>();
        for (int i = 0; i < descriptions.Length; i++)
            result.Add(new SurvivalEquipmentTierPresentation { description = descriptions[i] });
        return result;
    }

    private static void EnsurePrices(SurvivalEquipmentDefinition definition, SurvivalEquipmentId id)
    {
        if (definition.upgradePrices == null)
            definition.upgradePrices = new List<int>();

        List<int> defaults = GetDefaultPrices(id);
        while (definition.upgradePrices.Count < 3)
        {
            int index = definition.upgradePrices.Count;
            definition.upgradePrices.Add(defaults[index]);
        }

        if (definition.upgradePrices.Count > 3)
            definition.upgradePrices.RemoveRange(3, definition.upgradePrices.Count - 3);
    }

    private static void EnsureTiers(SurvivalEquipmentDefinition definition, SurvivalEquipmentId id)
    {
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition:
            {
                TurboIgnitionDefinition d = (TurboIgnitionDefinition)definition;
                if (d.turboTiers == null) d.turboTiers = new List<TurboIgnitionTierData>();
                for (int i = 0; i < d.turboTiers.Count && i < 3; i++)
                {
                    if (d.turboTiers[i] == null)
                        d.turboTiers[i] = DefaultTurboTier(i + 1);
                    else if (d.turboTiers[i].postTurboInvulnerabilitySeconds <= 0f)
                        d.turboTiers[i].postTurboInvulnerabilitySeconds = 0.75f;
                }
                while (d.turboTiers.Count < 3)
                    d.turboTiers.Add(DefaultTurboTier(d.turboTiers.Count + 1));
                if (d.turboTiers.Count > 3) d.turboTiers.RemoveRange(3, d.turboTiers.Count - 3);
                break;
            }
            case SurvivalEquipmentId.NitroReserve:
            {
                NitroReserveDefinition d = (NitroReserveDefinition)definition;
                if (d.nitroTiers == null) d.nitroTiers = new List<NitroReserveTierData>();
                for (int i = 0; i < d.nitroTiers.Count && i < 3; i++)
                {
                    if (d.nitroTiers[i] == null)
                        d.nitroTiers[i] = DefaultNitroTier(i + 1);
                }
                while (d.nitroTiers.Count < 3)
                    d.nitroTiers.Add(DefaultNitroTier(d.nitroTiers.Count + 1));
                if (d.nitroTiers.Count > 3) d.nitroTiers.RemoveRange(3, d.nitroTiers.Count - 3);
                break;
            }
            case SurvivalEquipmentId.OverchargeEngine:
            {
                OverchargeEngineDefinition d = (OverchargeEngineDefinition)definition;
                if (d.overchargeTiers == null) d.overchargeTiers = new List<OverchargeEngineTierData>();
                for (int i = 0; i < d.overchargeTiers.Count && i < 3; i++)
                    if (d.overchargeTiers[i] == null) d.overchargeTiers[i] = DefaultOverchargeTier(i + 1);
                while (d.overchargeTiers.Count < 3)
                    d.overchargeTiers.Add(DefaultOverchargeTier(d.overchargeTiers.Count + 1));
                if (d.overchargeTiers.Count > 3) d.overchargeTiers.RemoveRange(3, d.overchargeTiers.Count - 3);
                break;
            }
            case SurvivalEquipmentId.ReinforcedBumper:
            {
                ReinforcedBumperDefinition d = (ReinforcedBumperDefinition)definition;
                if (d.bumperTiers == null) d.bumperTiers = new List<ReinforcedBumperTierData>();
                for (int i = 0; i < d.bumperTiers.Count && i < 3; i++)
                    if (d.bumperTiers[i] == null) d.bumperTiers[i] = DefaultBumperTier(i + 1);
                while (d.bumperTiers.Count < 3)
                    d.bumperTiers.Add(DefaultBumperTier(d.bumperTiers.Count + 1));
                if (d.bumperTiers.Count > 3) d.bumperTiers.RemoveRange(3, d.bumperTiers.Count - 3);
                break;
            }
            case SurvivalEquipmentId.ScoreMultiplier:
            {
                ScoreMultiplierDefinition d = (ScoreMultiplierDefinition)definition;
                if (d.scoreTiers == null) d.scoreTiers = new List<ScoreMultiplierTierData>();
                for (int i = 0; i < d.scoreTiers.Count && i < 3; i++)
                    if (d.scoreTiers[i] == null) d.scoreTiers[i] = DefaultScoreTier(i + 1);
                while (d.scoreTiers.Count < 3)
                    d.scoreTiers.Add(DefaultScoreTier(d.scoreTiers.Count + 1));
                if (d.scoreTiers.Count > 3) d.scoreTiers.RemoveRange(3, d.scoreTiers.Count - 3);
                break;
            }
        }
    }

    private static void MigrateLegacyTiers(
        SurvivalEquipmentDefinition target,
        SurvivalEquipmentDefinition source,
        SurvivalEquipmentId id)
    {
        List<SurvivalEquipmentTierData> legacy = source != null ? source.tiers : null;

        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition:
            {
                TurboIgnitionDefinition d = (TurboIgnitionDefinition)target;
                for (int i = 0; i < 3; i++)
                {
                    SurvivalEquipmentTierData old = GetLegacyTier(legacy, i);
                    d.turboTiers.Add(old != null
                        ? new TurboIgnitionTierData
                        {
                            level = i + 1,
                            durationSeconds = old.turboDurationSeconds,
                            worldSpeedMultiplier = old.turboWorldSpeedMultiplier,
                            grantsInvulnerability = old.grantsInvulnerability,
                            postTurboInvulnerabilitySeconds = 0.75f
                        }
                        : DefaultTurboTier(i + 1));
                }
                break;
            }
            case SurvivalEquipmentId.NitroReserve:
            {
                NitroReserveDefinition d = (NitroReserveDefinition)target;
                for (int i = 0; i < 3; i++)
                {
                    SurvivalEquipmentTierData old = GetLegacyTier(legacy, i);
                    d.nitroTiers.Add(old != null
                        ? new NitroReserveTierData
                        {
                            level = i + 1,
                            durationSeconds = old.nitroDurationSeconds,
                            worldSpeedMultiplier = Mathf.Max(1f, old.nitroWorldSpeedMultiplier),
                            maxCharges = old.nitroMaxCharges,
                            rechargeSeconds = old.nitroRechargeSeconds
                        }
                        : DefaultNitroTier(i + 1));
                }
                break;
            }
            case SurvivalEquipmentId.OverchargeEngine:
            {
                OverchargeEngineDefinition d = (OverchargeEngineDefinition)target;
                for (int i = 0; i < 3; i++)
                {
                    SurvivalEquipmentTierData old = GetLegacyTier(legacy, i);
                    d.overchargeTiers.Add(old != null
                        ? new OverchargeEngineTierData { level = i + 1, distanceMultiplier = old.distanceMultiplier }
                        : DefaultOverchargeTier(i + 1));
                }
                break;
            }
            case SurvivalEquipmentId.ReinforcedBumper:
            {
                ReinforcedBumperDefinition d = (ReinforcedBumperDefinition)target;
                for (int i = 0; i < 3; i++)
                {
                    SurvivalEquipmentTierData old = GetLegacyTier(legacy, i);
                    d.bumperTiers.Add(old != null
                        ? new ReinforcedBumperTierData { level = i + 1, absorptions = old.bumperAbsorptions }
                        : DefaultBumperTier(i + 1));
                }
                break;
            }
            case SurvivalEquipmentId.ScoreMultiplier:
            {
                ScoreMultiplierDefinition d = (ScoreMultiplierDefinition)target;
                for (int i = 0; i < 3; i++)
                {
                    SurvivalEquipmentTierData old = GetLegacyTier(legacy, i);
                    d.scoreTiers.Add(old != null
                        ? new ScoreMultiplierTierData { level = i + 1, multiplier = old.scoreMultiplier }
                        : DefaultScoreTier(i + 1));
                }
                break;
            }
        }
    }

    private static SurvivalEquipmentTierData GetLegacyTier(List<SurvivalEquipmentTierData> list, int index)
    {
        return list != null && index >= 0 && index < list.Count ? list[index] : null;
    }

    private static TurboIgnitionTierData DefaultTurboTier(int level)
    {
        return new TurboIgnitionTierData
        {
            level = level,
            durationSeconds = 2f + level,
            worldSpeedMultiplier = 4.5f,
            grantsInvulnerability = true,
            postTurboInvulnerabilitySeconds = 0.75f
        };
    }

    private static NitroReserveTierData DefaultNitroTier(int level)
    {
        return new NitroReserveTierData
        {
            level = level,
            durationSeconds = level == 1 ? 3f : level == 2 ? 3.5f : 4f,
            worldSpeedMultiplier = level == 1 ? 1.35f : level == 2 ? 1.50f : 1.65f,
            maxCharges = level == 1 ? 1 : 2,
            rechargeSeconds = level == 3 ? 35f : 0f
        };
    }

    private static OverchargeEngineTierData DefaultOverchargeTier(int level)
    {
        return new OverchargeEngineTierData
        {
            level = level,
            distanceMultiplier = 1f + (0.1f * level)
        };
    }

    private static ReinforcedBumperTierData DefaultBumperTier(int level)
    {
        return new ReinforcedBumperTierData { level = level, absorptions = level };
    }

    private static ScoreMultiplierTierData DefaultScoreTier(int level)
    {
        float[] values = { 1.5f, 2f, 3f };
        return new ScoreMultiplierTierData { level = level, multiplier = values[level - 1] };
    }

    private static SurvivalCarColorDefinition GetOrCreateColor(SurvivalShopCatalog catalog, SurvivalCarColorId id)
    {
        string path = ColorsFolder + "/" + id + ".asset";
        SurvivalCarColorDefinition color = AssetDatabase.LoadAssetAtPath<SurvivalCarColorDefinition>(path);

        if (color == null && catalog != null && catalog.carColors != null)
        {
            for (int i = 0; i < catalog.carColors.Count; i++)
            {
                SurvivalCarColorDefinition candidate = catalog.carColors[i];
                if (candidate != null && candidate.colorId == id)
                {
                    color = candidate;
                    break;
                }
            }
        }

        if (color == null)
        {
            color = ScriptableObject.CreateInstance<SurvivalCarColorDefinition>();
            ApplyDefaultColor(color, id);
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                path = AssetDatabase.GenerateUniqueAssetPath(ColorsFolder + "/" + id + "_Generated.asset");
            AssetDatabase.CreateAsset(color, path);
        }
        else
        {
            // Correct the canonical internal id without changing appearance or price.
            color.colorId = id;
            if (string.IsNullOrWhiteSpace(color.displayName))
                color.displayName = id.ToString();
        }

        color.colorId = id;
        return color;
    }

    private static void ApplyDefaultColor(SurvivalCarColorDefinition color, SurvivalCarColorId id)
    {
        color.colorId = id;
        color.displayName = id.ToString();
        color.description = id == SurvivalCarColorId.Original
            ? "Default vehicle paint."
            : "Solid " + id.ToString().ToLowerInvariant() + " paint.";
        color.tint = GetColorTint(id);
        color.price = id == SurvivalCarColorId.Purple ? 3 : (id == SurvivalCarColorId.Original ? 0 : 2);
        color.unlockedByDefault = id == SurvivalCarColorId.Original;
    }

    private static Color GetColorTint(SurvivalCarColorId id)
    {
        switch (id)
        {
            case SurvivalCarColorId.Red: return Hex("FF7777");
            case SurvivalCarColorId.Blue: return Hex("75B7FF");
            case SurvivalCarColorId.Yellow: return Hex("FFE27A");
            case SurvivalCarColorId.Green: return Hex("82E39B");
            case SurvivalCarColorId.Purple: return Hex("C99BFF");
            default: return Color.white;
        }
    }

    private static string GetDefaultName(SurvivalEquipmentId id)
    {
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition: return "Turbo Ignition";
            case SurvivalEquipmentId.NitroReserve: return "Nitro Reserve";
            case SurvivalEquipmentId.OverchargeEngine: return "Overcharge Engine";
            case SurvivalEquipmentId.ReinforcedBumper: return "Reinforced Bumper";
            default: return "Score Multiplier";
        }
    }

    private static string GetDefaultDescription(SurvivalEquipmentId id)
    {
        switch (id)
        {
            case SurvivalEquipmentId.TurboIgnition: return "Initial high-speed launch with temporary invulnerability.";
            case SurvivalEquipmentId.NitroReserve: return "Temporarily increases World Speed while preserving full player control.";
            case SurvivalEquipmentId.OverchargeEngine: return "Increases effective distance, score and stage progression.";
            case SurvivalEquipmentId.ReinforcedBumper: return "Absorbs a limited number of collisions per run.";
            default: return "Multiplies the Survival score.";
        }
    }

    private static SurvivalEquipmentSlot GetDefaultSlot(SurvivalEquipmentId id)
    {
        if (id == SurvivalEquipmentId.ReinforcedBumper)
            return SurvivalEquipmentSlot.Defense;
        if (id == SurvivalEquipmentId.ScoreMultiplier)
            return SurvivalEquipmentSlot.Utility;
        return SurvivalEquipmentSlot.Engine;
    }

    private static List<int> GetDefaultPrices(SurvivalEquipmentId id)
    {
        return id == SurvivalEquipmentId.ScoreMultiplier
            ? new List<int> { 5, 4, 6 }
            : new List<int> { 4, 3, 5 };
    }

    private static Color Hex(string html)
    {
        return ColorUtility.TryParseHtmlString("#" + html, out Color color) ? color : Color.white;
    }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
#endif
