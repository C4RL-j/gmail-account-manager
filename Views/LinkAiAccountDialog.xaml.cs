using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class LinkAiAccountDialog : Window
{
    private readonly LinkAiAccountViewModel _viewModel;
    public LinkAiAccountDialog(LinkAiAccountViewModel viewModel)
    {
        InitializeComponent(); _viewModel = viewModel; DataContext = viewModel; _viewModel.Saved += AccountSaved;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    protected override void OnContentRendered(EventArgs e) { base.OnContentRendered(e); AiServiceInput.Focus(); }
    private void AccountSaved(object? sender, EventArgs e) => DialogResult = true;
    protected override void OnClosing(CancelEventArgs e) { if (!_viewModel.CanClose) e.Cancel = true; base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { _viewModel.Saved -= AccountSaved; _viewModel.Dispose(); base.OnClosed(e); }
}
