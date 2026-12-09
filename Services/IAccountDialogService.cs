namespace GoogleAccountManager.Services;

public interface IAccountDialogService
{
    void ShowAddAccountDialog();
    void ShowAccountDetails(Guid accountId);
    void ShowEditAccountDialog(Guid accountId);
    bool ConfirmRemoveAccount(Models.GoogleAccount account);
    string? SelectAvatarFile();
    void ShowBrowserProfileDialog(Guid accountId);
    void ShowAddSocialProfileDialog(Guid? preselectedAccountId = null);
    void ShowSocialProfileDetails(Guid profileId);
    void ShowEditSocialProfileDialog(Guid profileId);
    void ShowReassignSocialProfileDialog(Guid profileId);
    bool ConfirmRemoveSocialProfile(Models.SocialProfile profile);
    bool ConfirmReassignSocialProfile(Models.SocialProfile profile, Models.GoogleAccount destinationAccount);
    void ShowLinkAiAccountDialog(Guid? preselectedAccountId = null);
    void ShowAiServiceAccountDetails(Guid aiAccountId);
    bool ConfirmUnlinkAiAccount(Models.AiServiceAccount account);
    void ShowUpdateAiBalanceDialog(Guid aiAccountId);
    void ShowConfirmGenerationDialog(Guid aiAccountId);
    string? SelectDownloadFolder(string? initialFolder = null);
}
