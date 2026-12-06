using Hopdrop.UI;
using Microsoft.UI.Dispatching;

namespace Hopdrop.Model;

public enum UpdateState { Idle, Checking, Available, Downloading, Ready, Installing }

/// <summary>Updates: checking GitHub, fetching the installer, and handing over to it.</summary>
public sealed partial class Store
{
    /// <summary>How often to look for a new version while automatic updates are on.</summary>
    private static readonly TimeSpan UpdateEvery = TimeSpan.FromHours(6);

    public UpdateState Update { get; private set; }
    /// <summary>The newer release, once found.</summary>
    public Updater.Release? NewRelease { get; private set; }
    /// <summary>0…1 while downloading.</summary>
    public double UpdateProgress { get; private set; }
    private string? _installer;
    private DispatcherQueueTimer? _updateTimer, _noteTimer;

    /// <summary>
    /// A result shown for a few seconds in the update row on the About page, which sits
    /// on the back of the window where the usual messages don't show. As on macOS.
    /// </summary>
    public string? UpdateNote { get; private set; }

    private void Tell(string text)
    {
        UpdateNote = text;
        _noteTimer ??= _ui.CreateTimer();
        _noteTimer.Stop();
        _noteTimer.Interval = TimeSpan.FromSeconds(5);
        _noteTimer.IsRepeating = false;
        _noteTimer.Tick += Clear;
        _noteTimer.Start();
        Touch();

        void Clear(DispatcherQueueTimer t, object _)
        {
            t.Tick -= Clear;
            UpdateNote = null;
            Touch();
        }
    }

    /// <summary>Quits so the installer can replace Hopdrop; set by the window.</summary>
    public Action? Quit { get; init; }

    /// <summary>Starts the regular check, soon after start-up, when automatic updates are on.</summary>
    public void StartUpdateChecks()
    {
        _updateTimer ??= _ui.CreateTimer();
        _updateTimer.Stop();
        if (!Settings.AutoUpdate || !Updater.Installed) return;
        _updateTimer.Interval = TimeSpan.FromSeconds(20);
        _updateTimer.IsRepeating = false;
        _updateTimer.Tick += Tick;
        _updateTimer.Start();

        void Tick(DispatcherQueueTimer t, object _)
        {
            t.Tick -= Tick;
            CheckForUpdates(manual: false);
            if (!Settings.AutoUpdate) return;
            t.Interval = UpdateEvery;
            t.IsRepeating = true;
            t.Tick += (_, _) => { if (Settings.AutoUpdate) CheckForUpdates(manual: false); };
            t.Start();
        }
    }

    public void SetAutoUpdate(bool on)
    {
        Settings.AutoUpdate = on;
        Settings.Save();
        StartUpdateChecks();
    }

    /// <summary>
    /// Looks for a newer version. With automatic updates it is downloaded at once and the
    /// user is told it's ready; asked by hand, the result is said either way.
    /// </summary>
    public async void CheckForUpdates(bool manual)
    {
        if (Update is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing) return;
        if (Update is UpdateState.Ready or UpdateState.Available && !manual) return;
        Update = UpdateState.Checking;
        Touch();
        try
        {
            NewRelease = await Updater.CheckAsync();
        }
        catch (Exception e)
        {
            Log.Write($"update check: {e.Message}");
            Update = UpdateState.Idle;
            if (manual) Tell(L.T("Couldn’t check for updates. Try again later."));
            Touch();
            return;
        }
        if (NewRelease is not { } r)
        {
            Update = UpdateState.Idle;
            if (manual) Tell(L.T("You’re up to date"));
            Touch();
            return;
        }
        Update = UpdateState.Available;
        Touch();
        if (Settings.AutoUpdate && Updater.Installed) await Download(r, announce: true);
    }

    /// <summary>The button: downloads if needed, then hands over to the installer.</summary>
    public async void InstallUpdate()
    {
        if (NewRelease is not { } r) return;
        // A build from the source tree has nothing to update: show the release instead.
        if (!Updater.Installed)
        {
            Platform.OpenUrl(r.Page);
            return;
        }
        if (Update == UpdateState.Available && !await Download(r, announce: false)) return;
        if (_installer is null) return;
        Update = UpdateState.Installing;
        Touch();
        if (!Updater.Install(_installer))
        {
            Update = UpdateState.Ready;
            Tell(L.T("Update cancelled"));
            Touch();
            return;
        }
        Log.Write($"updating to {r.Version}");
        Quit?.Invoke();
    }

    private async Task<bool> Download(Updater.Release r, bool announce)
    {
        Update = UpdateState.Downloading;
        UpdateProgress = 0;
        Touch();
        try
        {
            var last = -1;
            _installer = await Updater.DownloadAsync(r, new Progress<double>(p =>
            {
                UpdateProgress = p;
                // Redraw about every percent, not every block.
                if ((int)(p * 100) != last) { last = (int)(p * 100); Touch(); }
            }));
        }
        catch (Exception e)
        {
            Log.Write($"update download: {e.Message}");
            Update = UpdateState.Available;
            Tell(L.T("The update didn’t download. Try again later."));
            Touch();
            return false;
        }
        Update = UpdateState.Ready;
        Touch();
        if (announce && Settings.UpdateNoticed != r.Version)
        {
            Settings.UpdateNoticed = r.Version;
            Settings.Save();
            Notifications.Show(L.F("Hopdrop %@ is ready", r.Version), L.T("Restart Hopdrop from Settings › About to update."));
        }
        return true;
    }
}
