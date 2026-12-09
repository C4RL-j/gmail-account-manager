using System.ComponentModel;
using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Views;

public partial class ReassignSocialProfileDialog : Window
{
    private readonly ReassignSocialProfileViewModel _viewModel;
    public ReassignSocialProfileDialog(ReassignSocialProfileViewModel viewModel)
    {
        InitializeComponent(); _viewModel = viewModel; DataContext = viewModel; _viewModel.Saved += ProfileSaved;
    }
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowAppearance.UseDarkTitleBar(this); }
    protected override void OnContentRendered(EventArgs e) { base.OnContentRendered(e); ReassignAccountInput.Focus(); }
    private void ProfileSaved(object? sender, EventArgs e) => DialogResult = true;
    protected override void OnClosing(CancelEventArgs e) { if (!_viewModel.CanClose) e.Cancel = true; base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { _viewModel.Saved -= ProfileSaved; _viewModel.Dispose(); base.OnClosed(e); }
}
