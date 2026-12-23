using System;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>Completed Solo Survival result plus the values required to validate ScoreSystem arithmetic.</summary>
    public sealed class SurvivalRunResult
    {
        public int Score { get; }
        public float Distance { get; }
        public int StagesCompleted { get; }
        public float SurvivalTimeSeconds { get; }
        public string RunId { get; }
        public SurvivalLoadoutSnapshot LoadoutSnapshot { get; }
        public int OvertakeBonusScore { get; }
        public float ScoreMultiplier { get; }

        public SurvivalRunResult(int score, float distance, int stagesCompleted, float survivalTimeSeconds)
            : this(score, distance, stagesCompleted, survivalTimeSeconds, null, 0, 1f)
        {
        }

        public SurvivalRunResult(
            int score,
            float distance,
            int stagesCompleted,
            float survivalTimeSeconds,
            SurvivalLoadoutSnapshot loadoutSnapshot)
            : this(score, distance, stagesCompleted, survivalTimeSeconds, loadoutSnapshot, 0, 1f)
        {
        }

        public SurvivalRunResult(
            int score,
            float distance,
            int stagesCompleted,
            float survivalTimeSeconds,
            SurvivalLoadoutSnapshot loadoutSnapshot,
            int overtakeBonusScore,
            float scoreMultiplier)
        {
            Score = Mathf.Max(0, score);
            Distance = IsFinite(distance) ? Mathf.Max(0f, distance) : 0f;
            StagesCompleted = Mathf.Max(0, stagesCompleted);
            SurvivalTimeSeconds = IsFinite(survivalTimeSeconds) ? Mathf.Max(0f, survivalTimeSeconds) : 0f;
            RunId = Guid.NewGuid().ToString("N");
            LoadoutSnapshot = loadoutSnapshot ?? SurvivalLoadoutSnapshot.CreateDefault();
            OvertakeBonusScore = Mathf.Max(0, overtakeBonusScore);
            ScoreMultiplier = IsFinite(scoreMultiplier) ? Mathf.Clamp(scoreMultiplier, 1f, 10f) : 1f;
        }

        public SurvivalRunSnapshot ToSnapshot(string countryCode = null)
        {
            return new SurvivalRunSnapshot(
                RunId,
                Score,
                Distance,
                StagesCompleted,
                SurvivalTimeSeconds,
                LoadoutSnapshot,
                countryCode,
                OvertakeBonusScore,
                ScoreMultiplier);
        }

        private static bool IsFinite(float value)
            => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
