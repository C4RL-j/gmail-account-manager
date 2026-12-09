using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class BrowserProfileSelectionDialog : Window
{
    private readonly BrowserProfileSelectionViewModel _viewModel;
    private bool _initialized;

    public BrowserProfileSelectionDialog(BrowserProfileSelectionViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.Saved += AssignmentSaved;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowAppearance.UseDarkTitleBar(this);
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (_initialized) return;
        _initialized = true;
        await _viewModel.InitializeAsync();
    }

    private void AssignmentSaved(object? sender, EventArgs e) => DialogResult = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_viewModel.CanClose) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Saved -= AssignmentSaved;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
