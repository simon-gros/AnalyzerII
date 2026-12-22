using AnalyzerII.Core.Shell;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace AnalyzerII.Desktop;

// Unpackaged WPF, per-user identity. Informational only: no protocol, commands or game activation.
internal sealed class WindowsAlerts : IAlertSink
{
    private const string AppId = "AnalyzerII.Desktop";
    private const string Key = @"Software\Classes\AppUserModelId\" + AppId;
    private const string Name = "AnalyzerII";
    private static readonly AlertCategory Xp = AlertSettings.Categories.Single(c => c.Id == "xpRise");
    public AlertPolicy XpPolicy => Appearance.Current.Alerts.GetValueOrDefault(Xp.Id, Xp.Default);
    public AlertPolicy Policy(string id) => Appearance.Current.Alerts.GetValueOrDefault(id, AlertSettings.Default(id));

    // Only the explicit Settings action may register; never replace an existing identity.
    public static string Register()
    {
        try
        {
            using var existing = Registry.CurrentUser.OpenSubKey(Key);
            if (existing != null) return existing.GetValue("DisplayName") as string == Name
                ? "AnalyzerII is already registered." : "Notification identity already in use. No changes made.";
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue("DisplayName", Name);
            return "AnalyzerII registered for this Windows user. Use the silent test to check delivery.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return "Windows registration failed. Activity remains available."; }
    }

    public Task<AlertResult> SendXpAsync(ushort from, ushort to, AlertPolicy policy, CancellationToken stop)
    {
        if (!policy.Enabled || from == 0 || from >= to || to > 10000) return Task.FromResult(AlertResult.Disabled);
        var text = FormattableString.Invariant($"XP bar rose from {from / 100m:0.00}% to {to / 100m:0.00}%.");
        return Task.Run(() => Submit(text, policy.Sound, policy.HighPriority, stop), stop);
    }

    public Task<AlertResult> SendLowAsync(PlayerResource resource, ushort bp, AlertPolicy policy, CancellationToken stop)
    {
        if (!policy.Enabled || bp > 10000) return Task.FromResult(AlertResult.Disabled);
        var text = FormattableString.Invariant(
            $"Low {(resource == PlayerResource.Health ? "health" : "mana")}: bar at {bp / 100m:0.#}% (estimate from the player frame).");
        return Task.Run(() => Submit(text, policy.Sound, policy.HighPriority, stop), stop);
    }

    public Task<AlertResult> SendLevelAsync(int level, AlertPolicy policy, CancellationToken stop)
    {
        if (!policy.Enabled || level is < 1 or > 1000) return Task.FromResult(AlertResult.Disabled);
        var text = FormattableString.Invariant($"Level {level} reached (confirmed player badge).");
        return Task.Run(() => Submit(text, policy.Sound, policy.HighPriority, stop), stop);
    }

    public static async Task<string> TestAsync() => await Task.Run(() =>
        Submit("Silent test. No gameplay event.", false, false, CancellationToken.None)) switch
    {
        AlertResult.Submitted => "Silent test submitted. Check Windows Notification Center (Win+N).",
        AlertResult.NotRegistered => "Register Windows alerts first.",
        AlertResult.Disabled => "Notifications are disabled in Windows.",
        _ => "Windows could not accept the test notification."
    };

    private static ToastNotification Build(string text, bool sound, bool high)
    {
        var xml = new XmlDocument();
        xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text>AnalyzerII</text><text/></binding></visual>"
            + (sound ? "" : "<audio silent='true'/>") + "</toast>");
        xml.GetElementsByTagName("text")[1].InnerText = text;
        return new ToastNotification(xml)
        {
            Priority = high ? ToastNotificationPriority.High : ToastNotificationPriority.Default,
            ExpirationTime = DateTimeOffset.UtcNow.AddMinutes(2)
        };
    }

    private static AlertResult Submit(string text, bool sound, bool high, CancellationToken stop)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            if (key?.GetValue("DisplayName") as string != Name) return AlertResult.NotRegistered;
            var notifier = ToastNotificationManager.CreateToastNotifier(AppId);
            try
            {
                if (notifier.Setting != NotificationSetting.Enabled) return AlertResult.Disabled;
            }
            catch (Exception ex) when (ex.HResult == unchecked((int)0x80070490))
            {
                // A newly registered unpackaged sender may not have a settings row until
                // its first Show. Windows still enforces notification policy at submission.
            }
            var toast = Build(text, sound, high);
            stop.ThrowIfCancellationRequested();
            notifier.Show(toast);
            return AlertResult.Submitted; // Not proof of a banner: Windows owns DND and presentation.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return AlertResult.Failed; }
    }
}
