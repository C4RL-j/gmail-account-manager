using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

public interface IAiServiceAccountRepository
{
    IReadOnlyList<AiServiceAccount> Load();

    void Add(AiServiceAccount account);

    void Delete(Guid id);
}
