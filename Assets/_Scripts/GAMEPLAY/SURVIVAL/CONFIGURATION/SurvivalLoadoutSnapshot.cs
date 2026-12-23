using System;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>
    /// Immutable, serializable snapshot of the Survival Shop configuration applied
    /// to one run. This records the single BA RUNNER vehicle appearance; it does not
    /// invent a vehicle ID because the current project has no vehicle-selection system.
    /// </summary>
    [Serializable]
    public sealed class SurvivalLoadoutSnapshot
    {
        public const string DefaultVehicleDisplayName = "BA RUNNER";

        [SerializeField] private int schemaVersion;
        [SerializeField] private string vehicleDisplayName;

        [SerializeField] private string paintColorId;
        [SerializeField] private string paintDisplayName;
        [SerializeField] private string paintTintHex;

        [SerializeField] private string engineEquipmentId;
        [SerializeField] private string engineDisplayName;
        [SerializeField] private int engineLevel;

        [SerializeField] private string defenseEquipmentId;
        [SerializeField] private string defenseDisplayName;
        [SerializeField] private int defenseLevel;

        [SerializeField] private string utilityEquipmentId;
        [SerializeField] private string utilityDisplayName;
        [SerializeField] private int utilityLevel;

        public int SchemaVersion { get { return schemaVersion; } }
        public string VehicleDisplayName { get { return vehicleDisplayName; } }

        public string PaintColorId { get { return paintColorId; } }
        public string PaintDisplayName { get { return paintDisplayName; } }
        public string PaintTintHex { get { return paintTintHex; } }

        public string EngineEquipmentId { get { return engineEquipmentId; } }
        public string EngineDisplayName { get { return engineDisplayName; } }
        public int EngineLevel { get { return engineLevel; } }

        public string DefenseEquipmentId { get { return defenseEquipmentId; } }
        public string DefenseDisplayName { get { return defenseDisplayName; } }
        public int DefenseLevel { get { return defenseLevel; } }

        public string UtilityEquipmentId { get { return utilityEquipmentId; } }
        public string UtilityDisplayName { get { return utilityDisplayName; } }
        public int UtilityLevel { get { return utilityLevel; } }

        private SurvivalLoadoutSnapshot(
            string paintId,
            string paintName,
            string tintHex,
            string engineId,
            string engineName,
            int engineMk,
            string defenseId,
            string defenseName,
            int defenseMk,
            string utilityId,
            string utilityName,
            int utilityMk)
        {
            schemaVersion = 1;
            vehicleDisplayName = DefaultVehicleDisplayName;

            paintColorId = NormalizeId(paintId, "Original");
            paintDisplayName = NormalizeDisplayName(paintName, "Original");
            paintTintHex = NormalizeHex(tintHex, "FFFFFF");

            engineEquipmentId = NormalizeId(engineId, "NONE");
            engineDisplayName = NormalizeDisplayName(engineName, "None");
            engineLevel = Mathf.Clamp(engineMk, 0, 3);

            defenseEquipmentId = NormalizeId(defenseId, "NONE");
            defenseDisplayName = NormalizeDisplayName(defenseName, "None");
            defenseLevel = Mathf.Clamp(defenseMk, 0, 3);

            utilityEquipmentId = NormalizeId(utilityId, "NONE");
            utilityDisplayName = NormalizeDisplayName(utilityName, "None");
            utilityLevel = Mathf.Clamp(utilityMk, 0, 3);
        }

        /// <summary>
        /// Captures the currently equipped Shop values. This must be called after
        /// SurvivalEquipmentRuntime.Initialize so the persisted loadout has already
        /// been applied to the player rig for this run.
        /// </summary>
        public static SurvivalLoadoutSnapshot Capture(SurvivalShopManager shop)
        {
            if (shop == null || !shop.HasValidCatalog)
                return CreateDefault();

            SurvivalCarColorId colorId = shop.EquippedCarColor;
            SurvivalCarColorDefinition colorDefinition = shop.GetColorDefinition(colorId);
            string colorName = colorDefinition != null && !string.IsNullOrWhiteSpace(colorDefinition.displayName)
                ? colorDefinition.displayName
                : colorId.ToString();
            string tintHex = ColorUtility.ToHtmlStringRGB(shop.GetEquippedCarTint());

            EquipmentSlotSnapshot engine = CaptureSlot(shop, SurvivalEquipmentSlot.Engine);
            EquipmentSlotSnapshot defense = CaptureSlot(shop, SurvivalEquipmentSlot.Defense);
            EquipmentSlotSnapshot utility = CaptureSlot(shop, SurvivalEquipmentSlot.Utility);

            return new SurvivalLoadoutSnapshot(
                colorId.ToString(), colorName, tintHex,
                engine.Id, engine.DisplayName, engine.Level,
                defense.Id, defense.DisplayName, defense.Level,
                utility.Id, utility.DisplayName, utility.Level);
        }

        public static SurvivalLoadoutSnapshot CreateDefault()
        {
            return new SurvivalLoadoutSnapshot(
                "Original", "Original", "FFFFFF",
                "NONE", "None", 0,
                "NONE", "None", 0,
                "NONE", "None", 0);
        }

        private static EquipmentSlotSnapshot CaptureSlot(
            SurvivalShopManager shop,
            SurvivalEquipmentSlot slot)
        {
            SurvivalEquipmentId item = shop.GetEquippedItem(slot);
            if ((int)item < 0 || !Enum.IsDefined(typeof(SurvivalEquipmentId), item))
                return new EquipmentSlotSnapshot("NONE", "None", 0);

            int level = Mathf.Clamp(shop.GetOwnedLevel(item), 0, 3);
            if (level <= 0)
                return new EquipmentSlotSnapshot("NONE", "None", 0);

            string displayName = shop.GetEquipmentDisplayName(item);
            return new EquipmentSlotSnapshot(item.ToString(), displayName, level);
        }

        private static string NormalizeId(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string NormalizeDisplayName(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string NormalizeHex(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;

            string normalized = value.Trim().TrimStart('#').ToUpperInvariant();
            return normalized.Length == 6 ? normalized : fallback;
        }

        private sealed class EquipmentSlotSnapshot
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly int Level;

            public EquipmentSlotSnapshot(string id, string displayName, int level)
            {
                Id = id;
                DisplayName = displayName;
                Level = level;
            }
        }
    }
}
