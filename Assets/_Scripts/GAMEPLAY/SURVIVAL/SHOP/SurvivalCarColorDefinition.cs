using UnityEngine;

/// <summary>Persistent garage paint data, independent from the equipment loadout.</summary>
[CreateAssetMenu(fileName = "CarColorDefinition", menuName = "BA Runner/Survival Shop/Car Color Definition")]
public sealed class SurvivalCarColorDefinition : ScriptableObject
{
    [Header("Identity")]
    public SurvivalCarColorId colorId;
    public string displayName;
    [TextArea(2, 4)] public string description;
    public Sprite icon;

    [Header("Appearance")]
    public Color tint = Color.white;
    public Material optionalMaterial;

    [Header("Economy")]
    [Min(0)] public int price;
    public bool unlockedByDefault;
}
