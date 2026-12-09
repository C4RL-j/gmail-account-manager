using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class AccountDetailsDialog : Window
{
    private readonly AccountDetailsViewModel _viewModel;

    public AccountDetailsDialog(AccountDetailsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.CloseRequested += CloseRequested;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowAppearance.UseDarkTitleBar(this);
    }

    private void CloseRequested(object? sender, EventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_viewModel.CanClose) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= CloseRequested;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
