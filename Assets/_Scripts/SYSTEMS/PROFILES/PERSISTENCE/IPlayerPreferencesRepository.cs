namespace BARunner.Profiles.Persistence
{
    /// <summary>Stores the preferred profile ID for a stable local-player slot.</summary>
    public interface IPlayerPreferencesRepository
    {
        string GetPreferredProfileId(int localSlotIndex);
        void SetPreferredProfileId(int localSlotIndex, string profileId);
        void ClearPreferredProfileId(int localSlotIndex);
    }
}
