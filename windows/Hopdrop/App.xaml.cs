using Hopdrop.Model;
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
            Hopdrop.Model.Log.Write($"unhandled: {e.Exception}");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"fatal: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Write($"unobserved: {e.Exception}"); e.SetObserved(); };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One Hopdrop per user (and per test profile): a second launch, such as
        // "Send with Hopdrop" in Explorer or a hopdrop:// link, hands its request
        // to the running one.
        var profile = Environment.GetEnvironmentVariable("HOPDROP_PROFILE");
        var me = AppInstance.FindOrRegisterForKey(profile is null ? "hopdrop-main" : $"hopdrop-{profile}");
        if (!me.IsCurrent)
        {
            _ = me.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs()).AsTask().ContinueWith(_ =>
                System.Diagnostics.Process.GetCurrentProcess().Kill());
            return;
        }
        me.Activated += (_, e) =>
        {
            var line = e.Data is Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs l ? l.Arguments : "";
            // The line may start with the exe's own path; Parse skips anything it doesn't know.
            var request = ShellIntegration.Parse(ShellIntegration.Split(line));
            _window?.DispatcherQueue.TryEnqueue(() => _window.Handle(request, bringForward: !request.Background));
        };

        Notifications.Register();
        _window = new MainWindow();
        var first = ShellIntegration.Parse(Environment.GetCommandLineArgs().Skip(1).ToList());
        // Started with Windows: stay in the tray until needed.
        var background = first.Background && _window.Store.Settings.TrayIcon;
        if (!background) _window.Activate();
        _window.Handle(first, bringForward: false);
    }
}
