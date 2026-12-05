using Hopdrop.UI;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Hopdrop;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            System.Diagnostics.Debug.WriteLine($"hopdrop: unhandled: {e.Exception}");
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One Hopdrop per user: a second launch brings the first one forward.
        var me = AppInstance.FindOrRegisterForKey("hopdrop-main");
        if (!me.IsCurrent)
        {
            _ = me.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs()).AsTask().ContinueWith(_ =>
                System.Diagnostics.Process.GetCurrentProcess().Kill());
            return;
        }
        me.Activated += (_, _) => _window?.DispatcherQueue.TryEnqueue(() => _window.ShowWindow());

        Notifications.Register();
        _window = new MainWindow();
        // Started with Windows: stay in the tray until needed.
        var background = Environment.GetCommandLineArgs().Contains("--background") && _window.Store.Settings.TrayIcon;
        if (!background) _window.Activate();
    }
}
