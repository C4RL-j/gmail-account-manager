using System.Windows;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Views;

public partial class ConfirmSocialProfileReassignmentDialog : Window
{
    public ConfirmSocialProfileReassignmentDialog(string profileName, string sourceAccount, string destinationAccount)
    {
        InitializeComponent();
        ProfileNameText.Text = profileName;
        SourceAccountText.Text = sourceAccount;
        DestinationAccountText.Text = destinationAccount;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    private void ConfirmReassignment(object sender, RoutedEventArgs e) => DialogResult = true;
}
