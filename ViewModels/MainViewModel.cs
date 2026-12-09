using System;
using System.Collections.Generic;
using GoogleAccountManager.Models;

namespace GoogleAccountManager.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private NavigationItem _selectedNavigationItem;

    public MainViewModel(AccountStore store, Services.IAccountDialogService dialogService)
    {
        Browsers = store.Browsers;
        AiCredits = store.AiCredits;
        Downloads = store.Downloads;
        NavigationItems = Array.AsReadOnly(new[]
        {
            new NavigationItem("Overview", "OverviewIcon", new OverviewViewModel(store)),
            new NavigationItem("Google Accounts", "GoogleAccountIcon", new GoogleAccountsViewModel(store, dialogService)),
            new NavigationItem("Social Profiles", "SocialProfilesIcon", new SocialProfilesViewModel(store, dialogService,
                GoToGoogleAccounts)),
            new NavigationItem("Warmup Tracker", "WarmupIcon", new WarmupTrackerViewModel()),
            new NavigationItem("AI Credits Monitor", "LinkIcon", new AiCreditsMonitorViewModel(store, dialogService, GoToGoogleAccounts)),
            new NavigationItem("Settings", "SettingsIcon", new SettingsViewModel())
        });

        _selectedNavigationItem = NavigationItems[0];
    }

    public IReadOnlyList<NavigationItem> NavigationItems { get; }
    public BrowserCatalog Browsers { get; }
    public AiCreditBalanceStore AiCredits { get; }
    public DownloadMonitoringStore Downloads { get; }

    public NavigationItem SelectedNavigationItem
    {
        get => _selectedNavigationItem;
        set
        {
            if (value is not null && SetProperty(ref _selectedNavigationItem, value))
            {
                AiCredits.RefreshLocalDate();
                OnPropertyChanged(nameof(CurrentPage));
            }
        }
    }

    public PageViewModel CurrentPage => SelectedNavigationItem.Page;

    private void GoToGoogleAccounts() => SelectedNavigationItem = NavigationItems.First(item => item.Page is GoogleAccountsViewModel);
}
