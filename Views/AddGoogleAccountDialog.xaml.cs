using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class AddGoogleAccountDialog : Window
{
    private readonly AddGoogleAccountViewModel _viewModel;

    public AddGoogleAccountDialog(AddGoogleAccountViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.Saved += AccountSaved;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowAppearance.UseDarkTitleBar(this);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        EmailInput.Focus();
    }

    private void AccountSaved(object? sender, EventArgs e) => DialogResult = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        // A write already in progress must finish before its owner dialog disappears.
        if (_viewModel.IsSaving) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Saved -= AccountSaved;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
