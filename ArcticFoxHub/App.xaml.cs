using System.Threading;
using System.Windows;

namespace ArcticFoxHub;

public partial class App : Application
{
    private EventWaitHandle? _showWindow;
    // Inno Setup checks for this handle before upgrading or uninstalling.
    private Mutex? _setupGuard;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // One remapping hook and one tray icon per Windows session.
        _showWindow = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\ArcticFoxHub.ShowWindow", out bool firstInstance);
        if (!firstInstance)
        {
            _showWindow.Set();
            Shutdown();
            return;
        }

        _setupGuard = new Mutex(false, @"Local\ArcticFoxHub.Running");
        var window = new MainWindow();
        MainWindow = window;
        _listener = ThreadPool.RegisterWaitForSingleObject(_showWindow,
            (_, _) => Dispatcher.InvokeAsync(window.RestoreFromTray),
            null, Timeout.Infinite, executeOnlyOnce: false);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _showWindow?.Dispose();
        _setupGuard?.Dispose();
        base.OnExit(e);
    }
}
