using System.Windows;
using GoogleAccountManager.Services;
using GoogleAccountManager.ViewModels;
using GoogleAccountManager.Views;

namespace GoogleAccountManager;

public partial class App : Application
{
    private AccountStore? _store;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = new AccountStore(new SqliteGoogleAccountRepository());
        _store = store;
        var mainWindow = new MainWindow
        {
            DataContext = new MainViewModel(store, new AccountDialogService(store))
        };
        MainWindow = mainWindow;
        mainWindow.Show();
        await Task.WhenAll(store.LoadAsync(), store.Browsers.RefreshAsync());
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _store?.Downloads.Dispose();
        base.OnExit(e);
    }
}
