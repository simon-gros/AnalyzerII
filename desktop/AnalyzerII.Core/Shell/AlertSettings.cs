using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnalyzerII.Core.Shell;

/// LowPercent applies only to the low health and low mana categories (whole percent of the bar).
public sealed record AlertPolicy(bool Enabled, bool Sound, bool HighPriority, int CooldownSeconds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? LowPercent = null);
public sealed record AlertCategory(string Id, string Label, AlertPolicy Default);

/// Presentation preferences only. No session events, timers or delivery endpoints.
public static class AlertSettings
{
    public const int MinLowPercent = 1, MaxLowPercent = 95;

    private static AlertCategory Category(string id, string label, bool enabled = true, bool sound = false, bool high = false,
        int? low = null) => new(id, label, new(enabled, sound, high, 15, low));

    public static string ResourceId(PlayerResource resource) => resource == PlayerResource.Health ? "health" : "mana";
    public static bool HasThreshold(string id) => id is "health" or "mana";
    public static AlertPolicy Default(string id) => Categories.Single(c => c.Id == id).Default;

    public static ImmutableArray<AlertCategory> Categories { get; } = [
        Category("xpRise", "XP bar rise", enabled: false),
        Category("connectionLost", "Connection lost", sound: true, high: true),
        Category("connectionRestored", "Connection restored"),
        Category("windowLost", "Capture unavailable"), Category("windowReady", "Capture ready"),
        Category("relogRequired", "Sign-in required", high: true), Category("recovered", "Session recovered"),
        Category("cooldown", "Ability ready"), Category("health", "Low health", low: 30),
        Category("mana", "Low mana", enabled: false, low: 20),
        Category("levelUp", "Level reached"), Category("threat", "Low threat"),
        Category("catch", "Confirmed catch"), Category("milestone", "Fishing milestone", enabled: false)
    ];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false, NumberHandling = JsonNumberHandling.Strict,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static ImmutableDictionary<string, AlertPolicy> Parse(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new JsonException();
        var result = ImmutableDictionary.CreateBuilder<string, AlertPolicy>();
        foreach (var field in element.EnumerateObject())
        {
            var rule = field.Value.Deserialize<AlertPolicy>(Json);
            if (!Valid(field.Name, rule) || !result.TryAdd(field.Name, rule!)) throw new JsonException();
        }
        return result.ToImmutable();
    }

    private static bool Valid(string id, AlertPolicy? rule) => rule is { CooldownSeconds: >= 0 and <= 3600 }
        && Categories.Any(category => category.Id == id)
        && (rule.LowPercent is null || HasThreshold(id) && rule.LowPercent is >= MinLowPercent and <= MaxLowPercent);

    internal static string Serialize(ImmutableDictionary<string, AlertPolicy> rules)
    {
        if (rules.Any(pair => !Valid(pair.Key, pair.Value))) throw new InvalidOperationException("Invalid alert preferences");
        return JsonSerializer.Serialize(rules.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(), Json);
    }
}

/// A draft never modifies saved settings until all rows pass validation.
public sealed class AlertDraft(AlertCategory category, AlertPolicy policy) : ObservableObject
{
    public string Id => category.Id;
    public string Label => category.Label;
    private bool enabled = policy.Enabled, sound = policy.Sound, highPriority = policy.HighPriority;
    private string seconds = policy.CooldownSeconds.ToString(CultureInfo.InvariantCulture);
    private string previewText = "";
    private string threshold = policy.LowPercent?.ToString(CultureInfo.InvariantCulture)
        ?? category.Default.LowPercent?.ToString(CultureInfo.InvariantCulture) ?? "";
    public bool HasThreshold => category.Default.LowPercent != null;
    public string Threshold { get => threshold; set { if (Set(ref threshold, value)) PreviewText = ""; } }
    public string PreviewText { get => previewText; private set => Set(ref previewText, value); }
    public bool Enabled { get => enabled; set { if (Set(ref enabled, value)) PreviewText = ""; } }
    public bool Sound { get => sound; set { if (Set(ref sound, value)) PreviewText = ""; } }
    public bool HighPriority { get => highPriority; set { if (Set(ref highPriority, value)) PreviewText = ""; } }
    public string Seconds { get => seconds; set { if (Set(ref seconds, value)) PreviewText = ""; } }
    public void ShowPreview() => PreviewText = Preview();

    public static AlertDraft[] From(UiPreferences prefs) => AlertSettings.Categories
        .Select(c => new AlertDraft(c, prefs.Alerts.GetValueOrDefault(c.Id, c.Default))).ToArray();

    public AlertPolicy? Read()
    {
        if (!int.TryParse(Seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds > 3600) return null;
        if (!HasThreshold) return new(Enabled, Sound, HighPriority, seconds);
        return int.TryParse(Threshold, NumberStyles.None, CultureInfo.InvariantCulture, out var low)
            && low is >= AlertSettings.MinLowPercent and <= AlertSettings.MaxLowPercent
            ? new(Enabled, Sound, HighPriority, seconds, low) : null;
    }

    public string Preview()
    {
        if (Read() is not AlertPolicy rule) return HasThreshold
            ? $"{Label}: enter whole seconds from 0 to 3600 and a whole threshold from {AlertSettings.MinLowPercent} to {AlertSettings.MaxLowPercent}%."
            : $"{Label}: enter whole seconds from 0 to 3600.";
        var when = rule.LowPercent is int low ? $" At or below {low}% of the bar, clears at {low + LowResourceRule.DefaultGapBp / 100}%." : "";
        if (!Enabled) return $"{Label}: off. Events still recorded.{when}";
        var repeat = rule.CooldownSeconds > 5 ? "suppressed" : "allowed";
        return $"{Label}: {(HighPriority ? "high" : "normal")} priority, {(Sound ? "sound" : "silent")}. Repeat after 5 s: {repeat}.{when}";
    }
}
