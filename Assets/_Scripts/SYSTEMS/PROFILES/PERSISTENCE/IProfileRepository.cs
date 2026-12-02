using System.Collections.Generic;

namespace BARunner.Profiles.Persistence
{
    public interface IProfileRepository
    {
        IReadOnlyList<PlayerProfile> LoadAll();
        PlayerProfile Load(string profileId);
        void Save(PlayerProfile profile);
        bool Delete(string profileId);
    }
}
