using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class UpdateAiBalanceDialog : Window
{
    private readonly UpdateAiBalanceViewModel _viewModel;
    public UpdateAiBalanceDialog(UpdateAiBalanceViewModel viewModel)
    {
        InitializeComponent(); _viewModel = viewModel; DataContext = viewModel; _viewModel.Saved += BalanceSaved;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    protected override void OnContentRendered(EventArgs e) { base.OnContentRendered(e); RemainingAiBalanceInput.Focus(); }
    private void BalanceSaved(object? sender, EventArgs e) => DialogResult = true;
    protected override void OnClosing(CancelEventArgs e) { if (!_viewModel.CanClose) e.Cancel = true; base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { _viewModel.Saved -= BalanceSaved; _viewModel.Dispose(); base.OnClosed(e); }
}
