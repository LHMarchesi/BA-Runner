using BARunner.Profiles;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>Connects a completed Survival run to the persistent single-player profile.</summary>
    [DisallowMultipleComponent]
    public sealed class SurvivalResultAdapter : MonoBehaviour
    {
        [Header("Diagnostics")]
        [SerializeField] private bool logRunResults = true;

        private PlayerProfileService _profiles;
        private BARunnerStatisticsService _statisticsService;
        private string _capturedProfileId;
        private string _capturedDisplayName;
        private bool _hasCapturedRun;
        private bool _hasRecordedRun;

        public string CapturedProfileId { get { return _capturedProfileId; } }
        public string CapturedDisplayName { get { return _capturedDisplayName; } }
        public bool HasCapturedRun { get { return _hasCapturedRun; } }

        /// <summary>Captures the active local profile at the beginning of the run.</summary>
        public bool BeginRun()
        {
            if (_hasCapturedRun)
                return true;

            SinglePlayerProfileProvider provider = SinglePlayerProfileProvider.GetOrCreate();
            if (provider == null)
            {
                Debug.LogError("[SurvivalResultAdapter] SinglePlayerProfileProvider could not be created.", this);
                return false;
            }

            PlayerProfile profile;
            string profileError;
            if (!provider.TryGetActiveProfile(out profile, out profileError))
            {
                Debug.LogError(
                    "[SurvivalResultAdapter] Could not obtain the active single-player profile. " + profileError,
                    this);
                return false;
            }

            _profiles = provider.ProfileService;
            _statisticsService = new BARunnerStatisticsService();
            _capturedProfileId = profile.id;
            _capturedDisplayName = profile.displayName;
            _hasCapturedRun = true;
            _hasRecordedRun = false;

            if (logRunResults)
            {
                Debug.Log(
                    "[SurvivalResultAdapter] Run owner captured: " + _capturedDisplayName +
                    " | Profile: " + _capturedProfileId +
                    " | Statistics file: " + _statisticsService.GetFilePathForDiagnostics(_capturedProfileId),
                    this);
            }

            return true;
        }

        /// <summary>Records this run once against the profile captured by BeginRun.</summary>
        public bool TryRecordRun(SurvivalRunResult result, out string error)
        {
            BARunnerStatistics ignoredStatistics;
            bool ignoredNewRecord;
            return TryRecordRun(result, out ignoredStatistics, out ignoredNewRecord, out error);
        }

        /// <summary>Records the run and returns updated statistics plus the new-record flag.</summary>
        public bool TryRecordRun(
            SurvivalRunResult result,
            out BARunnerStatistics updatedStatistics,
            out bool isNewScoreRecord,
            out string error)
        {
            updatedStatistics = null;
            isNewScoreRecord = false;
            error = null;

            if (!_hasCapturedRun || string.IsNullOrWhiteSpace(_capturedProfileId))
            {
                error = "No single-player profile was captured when the Survival run started.";
                return false;
            }

            if (_hasRecordedRun)
            {
                error = "The result for this Survival run has already been recorded.";
                return false;
            }

            if (result == null)
            {
                error = "The Survival run result is null.";
                return false;
            }

            if (_profiles == null || _profiles.Get(_capturedProfileId) == null)
            {
                error = "The profile captured at run start no longer exists or cannot be loaded.";
                return false;
            }

            if (!_statisticsService.TryRecordRun(
                    _capturedProfileId,
                    result,
                    out updatedStatistics,
                    out isNewScoreRecord,
                    out error))
            {
                return false;
            }

            _hasRecordedRun = true;

            if (logRunResults)
            {
                Debug.Log(
                    "[SurvivalResultAdapter] Saved Survival result for " + _capturedDisplayName +
                    " | Score: " + result.Score +
                    " | Distance: " + result.Distance.ToString("F1") +
                    " | Stages: " + result.StagesCompleted +
                    " | Runs played: " + updatedStatistics.survivalRunsPlayed +
                    " | New score record: " + isNewScoreRecord +
                    " | Statistics file: " + _statisticsService.GetFilePathForDiagnostics(_capturedProfileId),
                    this);
            }

            return true;
        }

        /// <summary>Loads the captured profile's BA Runner statistics.</summary>
        public bool TryLoadStatistics(out BARunnerStatistics statistics, out string error)
        {
            statistics = null;
            error = null;

            if (!_hasCapturedRun || string.IsNullOrWhiteSpace(_capturedProfileId) || _statisticsService == null)
            {
                error = "No single-player profile was captured for this run.";
                return false;
            }

            try
            {
                statistics = _statisticsService.Load(_capturedProfileId);
                return true;
            }
            catch (System.Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }
    }
}
