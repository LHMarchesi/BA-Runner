using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BARunner.Survival
{
    /// <summary>
    /// Local per-profile history for completed Solo Survival attempts.
    /// This is deliberately separate from BARunnerStatistics (personal bests/totals)
    /// and from the online UGS leaderboard.
    /// </summary>
    public sealed class SurvivalRunHistoryService
    {
        private const int CurrentSchemaVersion = 1;
        private const int MaxEntriesPerProfile = 500;

        private readonly string directoryPath;

        public SurvivalRunHistoryService(string customDirectoryPath = null)
        {
            directoryPath = string.IsNullOrWhiteSpace(customDirectoryPath)
                ? Path.Combine(Application.persistentDataPath, "Bunker26", "BARunner", "SurvivalHistory")
                : customDirectoryPath;
        }

        public bool TryAppend(string profileId, SurvivalRunSnapshot snapshot, out string error)
        {
            error = null;
            if (snapshot == null)
            {
                error = "The Survival run snapshot is null.";
                return false;
            }

            try
            {
                string path = GetFilePath(profileId);
                SurvivalRunHistoryData data = LoadFromPath(path);

                for (int i = 0; i < data.entries.Count; i++)
                {
                    SurvivalRunSnapshot existing = data.entries[i];
                    if (existing != null && string.Equals(existing.RunId, snapshot.RunId, StringComparison.Ordinal))
                        return true;
                }

                data.entries.Insert(0, snapshot);
                if (data.entries.Count > MaxEntriesPerProfile)
                    data.entries.RemoveRange(MaxEntriesPerProfile, data.entries.Count - MaxEntriesPerProfile);

                data.schemaVersion = CurrentSchemaVersion;
                Save(path, data);
                return true;
            }
            catch (Exception exception)
            {
                error = "Could not append the Survival run history: " + exception.Message;
                return false;
            }
        }

        public bool TryLoad(string profileId, out List<SurvivalRunSnapshot> entries, out string error)
        {
            entries = new List<SurvivalRunSnapshot>();
            error = null;

            try
            {
                string path = GetFilePath(profileId);
                SurvivalRunHistoryData data = LoadFromPath(path);
                entries = new List<SurvivalRunSnapshot>(data.entries);
                return true;
            }
            catch (Exception exception)
            {
                error = "Could not load the Survival run history: " + exception.Message;
                return false;
            }
        }

        private SurvivalRunHistoryData LoadFromPath(string path)
        {
            if (!File.Exists(path))
                return new SurvivalRunHistoryData();

            string json = File.ReadAllText(path);
            SurvivalRunHistoryData data = JsonUtility.FromJson<SurvivalRunHistoryData>(json);
            if (data == null)
                throw new InvalidDataException("The history JSON did not contain a valid object.");

            if (data.entries == null)
                data.entries = new List<SurvivalRunSnapshot>();

            data.schemaVersion = CurrentSchemaVersion;
            data.entries.RemoveAll(entry => entry == null);
            return data;
        }

        private void Save(string path, SurvivalRunHistoryData data)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string temporaryPath = path + ".tmp";
            string backupPath = path + ".bak";
            File.WriteAllText(temporaryPath, JsonUtility.ToJson(data, true));

            if (!File.Exists(path))
            {
                File.Move(temporaryPath, path);
                return;
            }

            try
            {
                File.Replace(temporaryPath, path, backupPath, true);
                if (File.Exists(backupPath))
                    File.Delete(backupPath);
                return;
            }
            catch (PlatformNotSupportedException)
            {
                // Use the backup-based fallback below.
            }
            catch (IOException)
            {
                // Some Unity target platforms do not support File.Replace.
            }
            catch (UnauthorizedAccessException)
            {
                // Fall through; the fallback will report a persistent access error.
            }

            File.Copy(path, backupPath, true);
            try
            {
                File.Delete(path);
                File.Move(temporaryPath, path);
                if (File.Exists(backupPath))
                    File.Delete(backupPath);
            }
            catch
            {
                if (!File.Exists(path) && File.Exists(backupPath))
                    File.Copy(backupPath, path, true);
                throw;
            }
        }

        private string GetFilePath(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
                throw new ArgumentException("A non-empty profile ID is required.", nameof(profileId));

            for (int i = 0; i < profileId.Length; i++)
            {
                char character = profileId[i];
                bool isSafe =
                    (character >= 'a' && character <= 'z') ||
                    (character >= 'A' && character <= 'Z') ||
                    (character >= '0' && character <= '9') ||
                    character == '-' || character == '_';

                if (!isSafe)
                    throw new ArgumentException("The profile ID contains characters that are not valid in a history filename.", nameof(profileId));
            }

            return Path.Combine(directoryPath, profileId + ".json");
        }

        [Serializable]
        private sealed class SurvivalRunHistoryData
        {
            public int schemaVersion = CurrentSchemaVersion;
            public List<SurvivalRunSnapshot> entries = new List<SurvivalRunSnapshot>();
        }
    }
}
