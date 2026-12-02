using System;
using System.Collections.Generic;
using BARunner.Profiles.Persistence;
using UnityEngine;

namespace BARunner.Profiles
{
    /// <summary>
    /// Provides the one persistent local profile used by the Mobile single-player session.
    /// It restores the profile previously associated with legacy local slot 1, without creating
    /// a Party, participant, input assignment, or profile-selection UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SinglePlayerProfileProvider : MonoBehaviour
    {
        private const int LegacyPlayerSlotIndex = 1;
        private static SinglePlayerProfileProvider _instance;

        private PlayerProfileService _profileService;
        private JsonPlayerPreferencesRepository _preferencesRepository;
        private PlayerProfile _activeProfile;
        private bool _initialized;
        private string _initializationError;

        public static SinglePlayerProfileProvider Current
        {
            get
            {
                if (_instance == null)
                    _instance = FindAnyObjectByType<SinglePlayerProfileProvider>();
                return _instance;
            }
        }

        public PlayerProfile ActiveProfile
        {
            get { return _activeProfile; }
        }

        public PlayerProfileService ProfileService
        {
            get { return _profileService; }
        }

        public bool IsInitialized { get { return _initialized; } }
        public string InitializationError { get { return _initializationError; } }

        /// <summary>Finds the existing provider or creates a persistent one automatically.</summary>
        public static SinglePlayerProfileProvider GetOrCreate()
        {
            SinglePlayerProfileProvider provider = Current;
            if (provider == null)
            {
                GameObject providerObject = new GameObject("BARunner_SinglePlayerProfileProvider");
                provider = providerObject.AddComponent<SinglePlayerProfileProvider>();
            }

            if (!provider._initialized && string.IsNullOrEmpty(provider._initializationError))
                provider.Initialize();

            return provider;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            Initialize();
        }

        /// <summary>Returns the active profile, or a useful error if local persistence could not initialize.</summary>
        public bool TryGetActiveProfile(out PlayerProfile profile, out string error)
        {
            profile = _activeProfile;
            error = null;

            if (!_initialized || profile == null)
            {
                error = string.IsNullOrWhiteSpace(_initializationError)
                    ? "The single-player profile has not been initialized."
                    : _initializationError;
                return false;
            }

            return true;
        }

        /// <summary>Persists changes made to the active profile, for future profile/settings UI.</summary>
        public bool SaveActiveProfile(out string error)
        {
            error = null;
            if (!_initialized || _activeProfile == null || _profileService == null)
            {
                error = string.IsNullOrWhiteSpace(_initializationError)
                    ? "There is no active profile to save."
                    : _initializationError;
                return false;
            }

            try
            {
                _profileService.Save(_activeProfile);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Debug.LogError("[SinglePlayerProfileProvider] Could not save the active profile. " + exception, this);
                return false;
            }
        }

        private void Initialize()
        {
            if (_initialized) return;
            if (!string.IsNullOrEmpty(_initializationError)) return;

            try
            {
                _profileService = new PlayerProfileService(new JsonProfileRepository());
                _preferencesRepository = new JsonPlayerPreferencesRepository();

                string preferredProfileId = _preferencesRepository.GetPreferredProfileId(LegacyPlayerSlotIndex);
                if (_preferencesRepository.HasLoadFailed)
                {
                    throw new InvalidOperationException(
                        "The existing local-player preferences file could not be read. It was left untouched; profile initialization was stopped to protect the saved data.");
                }

                PlayerProfile profile = null;
                if (!string.IsNullOrWhiteSpace(preferredProfileId))
                {
                    profile = _profileService.Get(preferredProfileId);
                    if (profile == null)
                    {
                        Debug.LogWarning(
                            "[SinglePlayerProfileProvider] The profile ID remembered for legacy slot 1 was not found. A profile will be recovered without deleting existing profiles.",
                            this);
                    }
                }

                if (profile == null)
                {
                    IReadOnlyList<PlayerProfile> existingProfiles = _profileService.GetAll();

                    // Safe automatic migration when exactly one old profile exists but no slot-1
                    // association was saved. With multiple profiles, do not guess which one belongs
                    // to this player: create a new default and leave every old profile untouched.
                    if (existingProfiles.Count == 1)
                    {
                        profile = existingProfiles[0];
                        Debug.Log(
                            "[SinglePlayerProfileProvider] Reusing the only existing profile because no valid slot-1 association was found.",
                            this);
                    }
                    else
                    {
                        if (existingProfiles.Count > 1)
                        {
                            Debug.LogWarning(
                                "[SinglePlayerProfileProvider] Several legacy profiles exist but none is associated with slot 1. A new Mobile profile will be created; the old profiles will be preserved.",
                                this);
                        }

                        profile = _profileService.Create("Player");
                    }
                }

                profile.EnsureValidData();
                _profileService.Save(profile);
                _preferencesRepository.SetPreferredProfileId(LegacyPlayerSlotIndex, profile.id);

                _activeProfile = profile;
                _initialized = true;
                _initializationError = null;

                Debug.Log(
                    "[SinglePlayerProfileProvider] Active profile ready: " + profile.displayName +
                    " | ID: " + profile.id,
                    this);
            }
            catch (Exception exception)
            {
                _initializationError = exception.Message;
                _initialized = false;
                _activeProfile = null;
                Debug.LogError(
                    "[SinglePlayerProfileProvider] Profile initialization failed. Existing profile and preference files were not intentionally deleted or reset. " +
                    exception,
                    this);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
