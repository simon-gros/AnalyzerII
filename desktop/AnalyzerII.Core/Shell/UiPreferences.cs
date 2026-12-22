using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace AnalyzerII.Core.Shell;

public enum UiTheme { Dark, Light }

/// <summary>
/// Non-sensitive shell preferences (P08.02, P08.03). Stored per user as
/// <c>%LOCALAPPDATA%\AnalyzerII\settings\ui.json</c>:
/// <c>{"schemaVersion":1,"theme":"dark","reduceMotion":true,"section":"overview","profile":"starter"}</c>.
/// <c>section</c> and <c>profile</c> are optional identifiers; character, realm and account data are never stored here.
/// Loading never throws: a missing file gives the defaults; an unreadable, malformed or newer
/// file gives the defaults plus a diagnostic and is left untouched until the next explicit save.
/// Unknown fields are ignored. Reduced motion is on by default.
/// </summary>
public sealed partial record UiPreferences(UiTheme Theme = UiTheme.Dark, bool ReduceMotion = true, string? Section = null, string? Profile = null)
{
    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$")]
    private static partial System.Text.RegularExpressions.Regex SectionId();
    [System.Text.RegularExpressions.GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")]
    private static partial System.Text.RegularExpressions.Regex ProfileId();

    public static bool IsSectionId(string? id) => id is not null && SectionId().IsMatch(id);
    public static bool IsProfileId(string? id) => id is not null && ProfileId().IsMatch(id);

    public ImmutableDictionary<string, AlertPolicy> Alerts { get; init; } = ImmutableDictionary<string, AlertPolicy>.Empty;
    /// <summary>Opt-in local combat history (off by default). Character labels are kept in the history file, never here.</summary>
    public bool CombatHistory { get; init; }

    public const int SchemaVersion = 1;
    private const int MaxBytes = 16 * 1024;

    public static UiPreferences Default { get; } = new();

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnalyzerII", "settings", "ui.json");

    public static (UiPreferences Preferences, string? Diagnostic) Load(string path)
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(path))
                return (Default, null);
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxBytes)
                return (Default, $"{path}: larger than {MaxBytes} bytes; using defaults");
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (Default, $"{path}: {e.Message}; using defaults");
        }
        var (preferences, problem) = Parse(bytes);
        return problem is null ? (preferences, null) : (Default, $"{path}: {problem}; using defaults");
    }

    /// <summary>Parse a document. On any problem the result is <see cref="Default"/> and the reason.</summary>
    public static (UiPreferences Preferences, string? Problem) Parse(ReadOnlySpan<byte> utf8)
    {
        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(utf8.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException e)
        {
            return (Default, "invalid JSON (" + e.Message + ")");
        }
        using (json)
        {
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return (Default, "expected a JSON object");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
                if (!seen.Add(property.Name))
                    return (Default, $"duplicate field '{property.Name}'");
            if (!root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var v))
                return (Default, "missing or non-integer 'schemaVersion'");
            if (v != SchemaVersion)
                return (Default, $"unsupported schemaVersion {v} (expected {SchemaVersion})");
            var result = Default;
            if (root.TryGetProperty("theme", out var theme))
            {
                UiTheme? parsed = theme.ValueKind != JsonValueKind.String ? null : theme.GetString() switch
                {
                    "dark" => UiTheme.Dark,
                    "light" => UiTheme.Light,
                    _ => null,
                };
                if (parsed is not UiTheme chosen)
                    return (Default, "'theme' must be \"dark\" or \"light\"");
                result = result with { Theme = chosen };
            }
            if (root.TryGetProperty("reduceMotion", out var motion))
            {
                if (motion.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return (Default, "'reduceMotion' must be true or false");
                result = result with { ReduceMotion = motion.GetBoolean() };
            }
            if (root.TryGetProperty("section", out var section))
            {
                if (section.ValueKind != JsonValueKind.String || !IsSectionId(section.GetString()))
                    return (Default, "'section' must be a section id (lowercase letters, digits, '-')");
                result = result with { Section = section.GetString() };
            }
            if (root.TryGetProperty("profile", out var profile))
            {
                if (profile.ValueKind != JsonValueKind.String || !IsProfileId(profile.GetString()))
                    return (Default, "'profile' must be a profile id (letters, digits, '.', '_', '-')");
                result = result with { Profile = profile.GetString() };
            }
            if (root.TryGetProperty("combatHistory", out var history))
            {
                if (history.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return (Default, "'combatHistory' must be true or false");
                result = result with { CombatHistory = history.GetBoolean() };
            }
            if (root.TryGetProperty("alerts", out var alerts))
            {
                try { result = result with { Alerts = AlertSettings.Parse(alerts) }; }
                catch (JsonException) { return (Default, "invalid alert settings"); }
            }
            return (result, null);
        }
    }

    /// <summary>Identifiers are validated before writing, so no JSON escaping is needed.</summary>
    public string ToJson()
    {
        if (Section is not null && !IsSectionId(Section)) throw new InvalidOperationException("invalid section id");
        if (Profile is not null && !IsProfileId(Profile)) throw new InvalidOperationException("invalid profile id");
        var text = new StringBuilder();
        text.Append($"{{\"schemaVersion\":{SchemaVersion},\"theme\":\"{(Theme == UiTheme.Light ? "light" : "dark")}\",\"reduceMotion\":{(ReduceMotion ? "true" : "false")}");
        if (Section is not null) text.Append($",\"section\":\"{Section}\"");
        if (Profile is not null) text.Append($",\"profile\":\"{Profile}\"");
        if (CombatHistory) text.Append(",\"combatHistory\":true");
        if (Alerts.Count > 0) text.Append(",\"alerts\":").Append(AlertSettings.Serialize(Alerts));
        return text.Append("}\n").ToString();
    }

    /// <summary>
    /// Write atomically: a sibling temporary file, then replace. A failed save leaves the previous
    /// file intact and returns the reason instead of throwing.
    /// </summary>
    public string? Save(string path)
    {
        var temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(temp, ToJson(), new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception) { /* best effort */ }
            return $"{path}: {e.Message}";
        }
    }
}
