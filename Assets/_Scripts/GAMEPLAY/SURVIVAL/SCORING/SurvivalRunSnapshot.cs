using System;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>
    /// Durable representation of a completed Survival run. RunId is a client-side
    /// correlation/deduplication value only; it is not a security token or proof
    /// that the score is legitimate.
    /// </summary>
    [Serializable]
    public sealed class SurvivalRunSnapshot
    {
        [SerializeField] private int schemaVersion;
        [SerializeField] private string runId;
        [SerializeField] private string createdAtUtc;
        [SerializeField] private string countryCode;

        [SerializeField] private int score;
        [SerializeField] private float distance;
        [SerializeField] private int stageReached;
        [SerializeField] private float survivalTimeSeconds;
        [SerializeField] private int overtakeBonusScore;
        [SerializeField] private float scoreMultiplier = 1f;

        [SerializeField] private SurvivalLoadoutSnapshot loadout;

        public int SchemaVersion { get { return schemaVersion; } }
        public string RunId { get { return runId; } }
        public string CreatedAtUtc { get { return createdAtUtc; } }
        public string CountryCode { get { return countryCode; } }

        public int Score { get { return score; } }
        public float Distance { get { return distance; } }
        /// <summary>
        /// Preserves the current SurvivalManager value (TotalStagesCompleted + 1).
        /// Until the gameplay definition is changed, this means the stage reached,
        /// including the stage currently in progress, not strictly stages completed.
        /// </summary>
        public int StageReached { get { return stageReached; } }
        public float SurvivalTimeSeconds { get { return survivalTimeSeconds; } }
        public int OvertakeBonusScore { get { return overtakeBonusScore; } }
        public float ScoreMultiplier { get { return scoreMultiplier; } }

        public SurvivalLoadoutSnapshot Loadout { get { return loadout; } }

        public SurvivalRunSnapshot(
            string sourceRunId,
            int sourceScore,
            float sourceDistance,
            int sourceStageReached,
            float sourceSurvivalTimeSeconds,
            SurvivalLoadoutSnapshot sourceLoadout,
            string sourceCountryCode = null,
            int sourceOvertakeBonusScore = 0,
            float sourceScoreMultiplier = 1f)
            : this(
                sourceRunId,
                sourceScore,
                sourceDistance,
                sourceStageReached,
                sourceSurvivalTimeSeconds,
                sourceLoadout,
                sourceCountryCode,
                sourceOvertakeBonusScore,
                sourceScoreMultiplier,
                DateTime.UtcNow.ToString("o"))
        {
        }

        private SurvivalRunSnapshot(
            string sourceRunId,
            int sourceScore,
            float sourceDistance,
            int sourceStageReached,
            float sourceSurvivalTimeSeconds,
            SurvivalLoadoutSnapshot sourceLoadout,
            string sourceCountryCode,
            int sourceOvertakeBonusScore,
            float sourceScoreMultiplier,
            string sourceCreatedAtUtc)
        {
            schemaVersion = 1;
            runId = string.IsNullOrWhiteSpace(sourceRunId)
                ? Guid.NewGuid().ToString("N")
                : sourceRunId.Trim();
            createdAtUtc = string.IsNullOrWhiteSpace(sourceCreatedAtUtc)
                ? DateTime.UtcNow.ToString("o")
                : sourceCreatedAtUtc;
            countryCode = NormalizeCountryCode(sourceCountryCode);

            score = Mathf.Max(0, sourceScore);
            distance = IsFinite(sourceDistance) ? Mathf.Max(0f, sourceDistance) : 0f;
            stageReached = Mathf.Max(0, sourceStageReached);
            survivalTimeSeconds = IsFinite(sourceSurvivalTimeSeconds)
                ? Mathf.Max(0f, sourceSurvivalTimeSeconds)
                : 0f;
            overtakeBonusScore = Mathf.Max(0, sourceOvertakeBonusScore);
            scoreMultiplier = IsFinite(sourceScoreMultiplier)
                ? Mathf.Clamp(sourceScoreMultiplier, 1f, 10f)
                : 1f;

            loadout = sourceLoadout ?? SurvivalLoadoutSnapshot.CreateDefault();
        }

        /// <summary>
        /// Country is intentionally optional here. The project has not yet selected
        /// a country-source/consent flow, so no IP or device location is inferred.
        /// </summary>
        public SurvivalRunSnapshot WithCountryCode(string value)
        {
            return new SurvivalRunSnapshot(
                runId,
                score,
                distance,
                stageReached,
                survivalTimeSeconds,
                loadout,
                value,
                overtakeBonusScore,
                scoreMultiplier,
                createdAtUtc);
        }

        private static string NormalizeCountryCode(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string normalized = value.Trim().ToUpperInvariant();
            if (normalized.Length != 2 ||
                normalized[0] < 'A' || normalized[0] > 'Z' ||
                normalized[1] < 'A' || normalized[1] > 'Z')
            {
                return string.Empty;
            }

            return normalized;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
