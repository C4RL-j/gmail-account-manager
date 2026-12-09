using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

public interface ISocialProfileRepository
{
    IReadOnlyList<SocialProfile> Load();

    void Add(SocialProfile profile);

    void Update(SocialProfile profile);

    void Delete(Guid id);

    void Reassign(Guid id, Guid googleAccountId);
}
