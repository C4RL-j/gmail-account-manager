using System.Windows;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Views;

public partial class UnlinkAiAccountDialog : Window
{
    public UnlinkAiAccountDialog(string serviceName, string accountLabel)
    {
        InitializeComponent(); ServiceNameText.Text = serviceName; AccountLabelText.Text = accountLabel;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    private void ConfirmUnlink(object sender, RoutedEventArgs e) => DialogResult = true;
}
