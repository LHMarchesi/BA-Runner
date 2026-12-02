using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "RoadConfig",
    menuName = "Scriptable Objects/Road Config"
)]
public class RoadConfig : ScriptableObject
{
    public List<RoadSection> sections = new List<RoadSection>();
}

[System.Serializable]
public class RoadSection
{
    public string stageName;

    public float progressionRequired;

    public SpeedData worldSpeedData;

    public WaveConfig[] waveConfig;

    [Header("Environment")]
    public EnvironmentProfile environment;

    public int displayedSpeed;
}
