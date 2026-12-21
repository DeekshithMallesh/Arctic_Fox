using System.Threading;
using System.Windows;

namespace ArcticFoxHub;

public partial class App : Application
{
    private EventWaitHandle? _showWindow;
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
        base.OnExit(e);
    }
}
