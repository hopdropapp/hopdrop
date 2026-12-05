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
            System.Diagnostics.Debug.WriteLine($"hopdrop: notifications unavailable: {e.Message}");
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
        catch (Exception e) { System.Diagnostics.Debug.WriteLine($"hopdrop: notification: {e.Message}"); }
    }

    /// <summary>Someone wants to send something: Review opens the card, Decline says no.</summary>
    public static void Knock(Knock k)
    {
        if (!_registered) return;
        try
        {
            var names = string.Join(" and ", k.Items.Take(2).Select(i => i.Name));
            var body = $"{names}{(k.Items.Count > 2 ? $" and {k.Items.Count - 2} more" : "")}."
                + (k.SafetyNumber is null ? "" : " First time, so check the number in Hopdrop before you accept.");
            var n = new AppNotificationBuilder()
                .AddArgument("action", "review")
                .AddText($"{k.DeviceName} wants to send you {k.Items.Count} {(k.Items.Count == 1 ? "item" : "items")}")
                .AddText(body)
                .AddButton(new AppNotificationButton("Review").AddArgument("action", "review"))
                .AddButton(new AppNotificationButton("Decline").AddArgument("action", "decline"))
                .BuildNotification();
            AppNotificationManager.Default.Show(n);
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine($"hopdrop: notification: {e.Message}"); }
    }
}
