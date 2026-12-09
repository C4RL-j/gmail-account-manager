namespace GoogleAccountManager.ViewModels;

public sealed class OverviewViewModel : AccountPageViewModel
{
    public OverviewViewModel(AccountStore store)
        : base("Overview", "Your accounts and profiles, organized in one place.", store)
    {
        store.Socials.PropertyChanged += (_, _) =>
        {
            foreach (var name in new[] { nameof(SocialProfileCount), nameof(HasSocialProfiles), nameof(IsSocialEmpty), nameof(IsSocialLoading), nameof(HasSocialError), nameof(SocialErrorMessage) }) OnPropertyChanged(name);
        };
    }
    public int SocialProfileCount => Store.Socials.Count;
    public bool HasSocialProfiles => Store.Socials.HasProfiles;
    public bool IsSocialEmpty => Store.Socials.IsEmpty;
    public bool IsSocialLoading => Store.Socials.IsLoading;
    public bool HasSocialError => Store.Socials.HasError;
    public string SocialErrorMessage => Store.Socials.ErrorMessage;
    public AsyncRelayCommand RetrySocialLoadCommand => Store.Socials.ReloadCommand;
}
