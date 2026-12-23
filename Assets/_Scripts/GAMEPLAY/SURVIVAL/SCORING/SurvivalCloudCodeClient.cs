using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>
    /// Runtime client for the deployed BA Runner Survival Cloud Code module.
    /// Only Survival Solo calls this service. Local run history remains independent
    /// and is saved even when the player is offline or Cloud Code is unavailable.
    /// </summary>
    public static class SurvivalCloudCodeClient
    {
        private const string EnvironmentName = "development";
        private const string ModuleName = "SurvivalLeaderboardModule";
        private const int StartRequestTimeoutMilliseconds = 12000;

        private static readonly object InitializationLock = new object();
        private static Task initializationTask;

        /// <summary>
        /// Raised after Cloud Code accepts a Survival run submission. Listeners can
        /// refresh read-only leaderboard views after the backend has finished writing.
        /// </summary>
        public static event Action ScoreSubmissionCompleted;

        /// <summary>
        /// Initializes UGS in the development environment (when not already initialized),
        /// then signs in anonymously only when no player is already signed in.
        /// </summary>
        public static async Task EnsureReadyAsync()
        {
            Task task;
            lock (InitializationLock)
            {
                if (initializationTask == null || initializationTask.IsFaulted || initializationTask.IsCanceled)
                    initializationTask = InitializeAndAuthenticateAsync();

                task = initializationTask;
            }

            await task;

            // A caller may have signed out after the shared initialization completed.
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private static async Task InitializeAndAuthenticateAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                InitializationOptions options = new InitializationOptions();
                options.SetEnvironmentName(EnvironmentName);
                await UnityServices.InitializeAsync(options);
            }
            else if (UnityServices.State == ServicesInitializationState.Initializing)
            {
                // Another game system started UGS initialization. Wait for it instead
                // of racing a second InitializeAsync call. That initializer must have
                // selected the same environment (development).
                while (UnityServices.State == ServicesInitializationState.Initializing)
                    await Task.Yield();
            }
            else
            {
                // Unity Services cannot switch environments after initialization.
                // If another bootstrap initialized first, it must also select development.
                Debug.Log("[SurvivalCloudCodeClient] Unity Services was already initialized; using its current environment.");
            }

            if (UnityServices.State != ServicesInitializationState.Initialized)
                throw new InvalidOperationException("Unity Gaming Services did not reach the Initialized state.");

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            Debug.Log(
                "[SurvivalCloudCodeClient] UGS ready | Environment: " + EnvironmentName +
                " | PlayerId: " + AuthenticationService.Instance.PlayerId);
        }

        /// <summary>
        /// Starts a server-issued Survival session. The request has a bounded wait so
        /// a network outage does not prevent the player from starting an offline run.
        /// Returns null when the session could not be obtained in time.
        /// </summary>
        public static async Task<string> StartSurvivalRunAsync()
        {
            Task<string> requestTask = StartSurvivalRunCoreAsync();
            Task timeoutTask = Task.Delay(StartRequestTimeoutMilliseconds);

            Task completed = await Task.WhenAny(requestTask, timeoutTask);
            if (completed != requestTask)
            {
                Debug.LogWarning(
                    "[SurvivalCloudCodeClient] StartSurvivalRun timed out after " +
                    (StartRequestTimeoutMilliseconds / 1000) +
                    " seconds. This run will continue locally without an online submission.");
                return null;
            }

            return await requestTask;
        }

        private static async Task<string> StartSurvivalRunCoreAsync()
        {
            try
            {
                await EnsureReadyAsync();

                string responseJson = await CloudCodeService.Instance.CallModuleEndpointAsync(
                    ModuleName,
                    "StartSurvivalRun",
                    new Dictionary<string, object>());

                StartSurvivalRunResponse response = JsonConvert.DeserializeObject<StartSurvivalRunResponse>(responseJson);
                if (response == null || string.IsNullOrWhiteSpace(response.RunId))
                    throw new InvalidOperationException("StartSurvivalRun returned an empty server run ID. Response: " + responseJson);

                Debug.Log(
                    "[SurvivalCloudCodeClient] Server run started | RunId: " + response.RunId +
                    " | Expires: " + response.ExpiresAtUnixMilliseconds);

                return response.RunId;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[SurvivalCloudCodeClient] Could not start an online Survival session. " +
                    "Gameplay will continue locally. " + exception);
                return null;
            }
        }

        /// <summary>
        /// Submits the exact serialized run snapshot against the server-issued session.
        /// The server re-computes the score and decides whether it beats the player's
        /// current global personal best. This method never changes the local result UI.
        /// </summary>
        public static async Task<bool> SubmitSurvivalScoreAsync(
            string serverRunId,
            SurvivalRunSnapshot snapshot)
        {
            if (string.IsNullOrWhiteSpace(serverRunId))
            {
                Debug.LogWarning("[SurvivalCloudCodeClient] Submission skipped: serverRunId is empty.");
                return false;
            }

            if (snapshot == null)
            {
                Debug.LogWarning("[SurvivalCloudCodeClient] Submission skipped: snapshot is null.");
                return false;
            }

            try
            {
                await EnsureReadyAsync();

                // JsonUtility writes the private [SerializeField] fields in the same
                // lower-camel-case schema expected by the server's SubmittedRunPayload.
                string snapshotJson = JsonUtility.ToJson(snapshot);
                if (string.IsNullOrWhiteSpace(snapshotJson))
                    throw new InvalidOperationException("Unity produced an empty Survival snapshot JSON.");

                Dictionary<string, object> arguments = new Dictionary<string, object>
                {
                    { "serverRunId", serverRunId },
                    { "snapshotJson", snapshotJson }
                };

                string responseJson = await CloudCodeService.Instance.CallModuleEndpointAsync(
                    ModuleName,
                    "SubmitSurvivalScore",
                    arguments);

                SubmitSurvivalScoreResponse response = JsonConvert.DeserializeObject<SubmitSurvivalScoreResponse>(responseJson);
                if (response == null)
                    throw new InvalidOperationException("SubmitSurvivalScore returned an empty response. JSON: " + responseJson);

                if (!response.Accepted)
                {
                    Debug.LogWarning(
                        "[SurvivalCloudCodeClient] Server did not accept the run yet. " +
                        response.Message);
                    return false;
                }

                Debug.Log(
                    "[SurvivalCloudCodeClient] Survival submission accepted | Score: " +
                    response.SubmittedScore +
                    " | New global personal record: " + response.IsNewRecord +
                    " | Already submitted: " + response.AlreadySubmitted +
                    " | Message: " + response.Message);

                NotifyScoreSubmissionCompleted();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[SurvivalCloudCodeClient] Online score submission failed. " +
                    "The local result/history remains saved. " + exception);
                return false;
            }
        }

        private static void NotifyScoreSubmissionCompleted()
        {
            Action handlers = ScoreSubmissionCompleted;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback).Invoke();
                }
                catch (Exception exception)
                {
                    Debug.LogWarning(
                        "[SurvivalCloudCodeClient] A leaderboard refresh listener failed. " + exception);
                }
            }
        }

        [Serializable]
        private sealed class StartSurvivalRunResponse
        {
            public string RunId;
            public long StartedAtUnixMilliseconds;
            public long ExpiresAtUnixMilliseconds;
        }

        [Serializable]
        private sealed class SubmitSurvivalScoreResponse
        {
            public bool Accepted;
            public bool IsNewRecord;
            public bool AlreadySubmitted;
            public int SubmittedScore;
            public string Message;
        }
    }
}
