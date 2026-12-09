using System.Windows;
using GoogleAccountManager.ViewModels;
using GoogleAccountManager.Views;
using GoogleAccountManager.Models;
using Microsoft.Win32;

namespace GoogleAccountManager.Services;

public sealed class AccountDialogService(AccountStore store) : IAccountDialogService
{
    public void ShowAddAccountDialog()
    {
        var dialog = new AddGoogleAccountDialog(new AddGoogleAccountViewModel(store))
        {
            Owner = ActiveOwner()
        };
        dialog.ShowDialog();
    }

    public void ShowAccountDetails(Guid accountId)
    {
        var account = store.Accounts.FirstOrDefault(item => item.Id == accountId);
        if (account is null) return;
        new AccountDetailsDialog(new AccountDetailsViewModel(store, account, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public void ShowEditAccountDialog(Guid accountId)
    {
        var account = store.Accounts.FirstOrDefault(item => item.Id == accountId);
        if (account is null) return;
        new EditGoogleAccountDialog(new EditGoogleAccountViewModel(store, account, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public bool ConfirmRemoveAccount(GoogleAccount account) =>
        new RemoveAccountDialog(account.DisplayLabel) { Owner = ActiveOwner() }.ShowDialog() == true;

    public void ShowBrowserProfileDialog(Guid accountId) =>
        new BrowserProfileSelectionDialog(new BrowserProfileSelectionViewModel(store, accountId)) { Owner = ActiveOwner() }.ShowDialog();

    public void ShowAddSocialProfileDialog(Guid? preselectedAccountId = null) =>
        new AddSocialProfileDialog(new AddSocialProfileViewModel(store, preselectedAccountId)) { Owner = ActiveOwner() }.ShowDialog();

    public void ShowSocialProfileDetails(Guid profileId)
    {
        if (store.Socials.Find(profileId) is not { } profile) return;
        new SocialProfileDetailsDialog(new SocialProfileDetailsViewModel(store, profile, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public void ShowEditSocialProfileDialog(Guid profileId)
    {
        if (store.Socials.Find(profileId) is not { } profile) return;
        new EditSocialProfileDialog(new EditSocialProfileViewModel(store, profile, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public void ShowReassignSocialProfileDialog(Guid profileId)
    {
        if (store.Socials.Find(profileId) is not { } profile) return;
        new ReassignSocialProfileDialog(new ReassignSocialProfileViewModel(store, profile, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public bool ConfirmRemoveSocialProfile(SocialProfile profile) =>
        new RemoveSocialProfileDialog(profile.ProfileName, profile.Platform) { Owner = ActiveOwner() }.ShowDialog() == true;

    public bool ConfirmReassignSocialProfile(SocialProfile profile, GoogleAccount destinationAccount)
    {
        var source = store.Accounts.FirstOrDefault(account => account.Id == profile.GoogleAccountId);
        return new ConfirmSocialProfileReassignmentDialog(profile.ProfileName,
            source is null ? "Account unavailable" : $"{source.DisplayLabel} · {source.Email}",
            $"{destinationAccount.DisplayLabel} · {destinationAccount.Email}") { Owner = ActiveOwner() }.ShowDialog() == true;
    }

    public void ShowLinkAiAccountDialog(Guid? preselectedAccountId = null) =>
        new LinkAiAccountDialog(new LinkAiAccountViewModel(store, preselectedAccountId)) { Owner = ActiveOwner() }.ShowDialog();

    public void ShowAiServiceAccountDetails(Guid aiAccountId)
    {
        if (store.AiServices.Find(aiAccountId) is not { } account) return;
        new AiServiceAccountDetailsDialog(new AiServiceAccountDetailsViewModel(store, account, this)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public bool ConfirmUnlinkAiAccount(AiServiceAccount account)
    {
        var parent = store.Accounts.FirstOrDefault(item => item.Id == account.GoogleAccountId);
        return new UnlinkAiAccountDialog(AiServiceDefinitions.Find(account.ServiceType)?.DisplayName ?? "AI service",
            parent is null ? "Account unavailable" : $"{parent.DisplayLabel} · {parent.Email}") { Owner = ActiveOwner() }.ShowDialog() == true;
    }

    public void ShowUpdateAiBalanceDialog(Guid aiAccountId)
    {
        if (store.AiServices.Find(aiAccountId) is null) return;
        new UpdateAiBalanceDialog(new UpdateAiBalanceViewModel(store, aiAccountId)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public void ShowConfirmGenerationDialog(Guid aiAccountId)
    {
        if (store.AiServices.Find(aiAccountId) is null) return;
        new ConfirmGenerationDialog(new ConfirmGenerationViewModel(store, aiAccountId)) { Owner = ActiveOwner() }.ShowDialog();
    }

    public string? SelectDownloadFolder(string? initialFolder = null)
    {
        var picker = new OpenFolderDialog { Title = "Select a distinct AI video download folder", Multiselect = false };
        if (initialFolder is not null && System.IO.Directory.Exists(initialFolder)) picker.InitialDirectory = initialFolder;
        return picker.ShowDialog(ActiveOwner()) == true ? picker.FolderName : null;
    }

    public string? SelectAvatarFile()
    {
        var picker = new OpenFileDialog
        {
            Title = "Select a profile picture",
            Filter = "Profile pictures (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
            CheckFileExists = true,
            Multiselect = false
        };
        return picker.ShowDialog(ActiveOwner()) == true ? picker.FileName : null;
    }

    private static Window ActiveOwner() => Application.Current.Windows.OfType<Window>()
        .LastOrDefault(window => window.IsActive) ?? Application.Current.MainWindow;
}
