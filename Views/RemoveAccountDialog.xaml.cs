using System.Windows;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Views;

public partial class RemoveAccountDialog : Window
{
    public RemoveAccountDialog(string displayLabel)
    {
        InitializeComponent();
        AccountNameText.Text = displayLabel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowAppearance.UseDarkTitleBar(this);
    }

    private void ConfirmRemove(object sender, RoutedEventArgs e) => DialogResult = true;
}
