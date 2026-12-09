using System.Windows;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Views;

public partial class RemoveSocialProfileDialog : Window
{
    public RemoveSocialProfileDialog(string profileName, string platform)
    {
        InitializeComponent();
        ProfileNameText.Text = profileName;
        AccountSafetyText.Text = $"Your actual {platform} account and its online content will not be affected.";
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    private void ConfirmRemove(object sender, RoutedEventArgs e) => DialogResult = true;
}
