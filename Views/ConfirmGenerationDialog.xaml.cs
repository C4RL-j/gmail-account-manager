using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class ConfirmGenerationDialog : Window
{
    private readonly ConfirmGenerationViewModel _viewModel;
    public ConfirmGenerationDialog(ConfirmGenerationViewModel viewModel)
    {
        InitializeComponent(); _viewModel = viewModel; DataContext = viewModel; _viewModel.Saved += GenerationSaved;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    private void GenerationSaved(object? sender, EventArgs e) => DialogResult = true;
    protected override void OnClosing(CancelEventArgs e) { if (!_viewModel.CanClose) e.Cancel = true; base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { _viewModel.Saved -= GenerationSaved; _viewModel.Dispose(); base.OnClosed(e); }
}
