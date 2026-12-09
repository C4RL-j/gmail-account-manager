using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using System.ComponentModel;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _localDayRefresh = new(DispatcherPriority.Background);
    private bool _isClosing;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        _localDayRefresh.Tick += LocalDayChanged;
        Loaded += (_, _) => ScheduleLocalDayRefresh();
    }

    // UI calendar refresh only: no database access, balance resets, or service monitoring.
    private void LocalDayChanged(object? sender, EventArgs e)
    {
        if (DataContext is ViewModels.MainViewModel viewModel) viewModel.AiCredits.RefreshLocalDate();
        ScheduleLocalDayRefresh();
    }

    private void ScheduleLocalDayRefresh()
    {
        _localDayRefresh.Stop();
        var now = DateTime.Now;
        var delay = now.Date.AddDays(1) - now;
        _localDayRefresh.Interval = delay > TimeSpan.Zero ? delay : TimeSpan.FromSeconds(1);
        _localDayRefresh.Start();
    }

    private void PageContentChanged(object sender, DataTransferEventArgs e) => PageContentScroll.ScrollToTop();

    protected override async void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (DataContext is ViewModels.MainViewModel viewModel)
        {
            viewModel.AiCredits.RefreshLocalDate();
            ScheduleLocalDayRefresh();
            await viewModel.Browsers.RefreshAsync();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _localDayRefresh.Stop();
        _localDayRefresh.Tick -= LocalDayChanged;
        base.OnClosed(e);
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _allowClose || DataContext is not ViewModels.MainViewModel viewModel) return;
        e.Cancel = true;
        if (_isClosing) return;
        _isClosing = true;
        try { await viewModel.Downloads.ShutdownAsync(); }
        catch (Exception) { viewModel.Downloads.Dispose(); }
        finally
        {
            _allowClose = true;
            if (!Dispatcher.HasShutdownStarted) _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Keep the native resize, system menu, and caption buttons; ask Windows for a dark title bar.
        WindowAppearance.UseDarkTitleBar(this);
    }

}
