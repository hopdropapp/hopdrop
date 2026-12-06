using Hopdrop.Model;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Hopdrop.UI;

/// <summary>Windows notifications: someone knocking while the window is closed, and the tray note.</summary>
public static class Notifications
{
    private static bool _registered;

    /// <summary>"review", "decline" or "open", on a background thread.</summary>
    public static event Action<string>? Invoked;

    public static void Register()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, e) =>
            {
                e.Arguments.TryGetValue("action", out var action);
                Invoked?.Invoke(action ?? "open");
            };
            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"notifications unavailable: {e.Message}");
        }
    }

    public static void Unregister()
    {
        if (!_registered) return;
        try { AppNotificationManager.Default.Unregister(); }
        catch { }
        _registered = false;
    }

    public static void Show(string title, string body)
    {
        if (!_registered) return;
        try
        {
            var n = new AppNotificationBuilder().AddArgument("action", "open").AddText(title).AddText(body).BuildNotification();
            AppNotificationManager.Default.Show(n);
        }
        catch (Exception e) { Hopdrop.Model.Log.Write($"notification: {e.Message}"); }
    }

    /// <summary>Someone wants to send something: Review opens the card, Decline says no.</summary>
    public static void Knock(Knock k)
    {
        if (!_registered) return;
        try
        {
            var body = k.Items.Count switch
            {
                1 => L.F("%@.", k.Items[0].Name),
                2 => L.F("%@ and %@.", k.Items[0].Name, k.Items[1].Name),
                _ => L.F("%@, %@ and %lld more.", k.Items[0].Name, k.Items[1].Name, k.Items.Count - 2),
            };
            if (k.SafetyNumber is not null) body += " " + L.T("First time, so check the number in Hopdrop before you accept.");
            var n = new AppNotificationBuilder()
                .AddArgument("action", "review")
                .AddText(L.F("%@ wants to send you %lld items", k.DeviceName, k.Items.Count))
                .AddText(body)
                .AddButton(new AppNotificationButton(L.T("Review")).AddArgument("action", "review"))
                .AddButton(new AppNotificationButton(L.T("Decline")).AddArgument("action", "decline"))
                .BuildNotification();
            AppNotificationManager.Default.Show(n);
        }
        catch (Exception e) { Hopdrop.Model.Log.Write($"notification: {e.Message}"); }
    }
}
