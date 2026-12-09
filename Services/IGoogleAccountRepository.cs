using GoogleAccountManager.Models;

namespace GoogleAccountManager.Services;

public interface IGoogleAccountRepository
{
    IReadOnlyList<GoogleAccount> Load();

    void Add(GoogleAccount account);

    void Update(GoogleAccount account);

    void Delete(Guid id);

    void SetBrowserProfile(Guid id, string? browserType, string? profileDirectory);
}
