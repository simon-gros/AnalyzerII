using System.Text;
using System.Text.Json;

namespace AnalyzerII.Core.Shell;

public enum UiTheme { Dark, Light }

/// <summary>
/// Non-sensitive appearance preferences (P08.02). Stored per user as
/// <c>%LOCALAPPDATA%\AnalyzerII\settings\ui.json</c>: <c>{"schemaVersion":1,"theme":"dark","reduceMotion":true}</c>.
/// Loading never throws: a missing file gives the defaults; an unreadable, malformed or newer
/// file gives the defaults plus a diagnostic and is left untouched until the next explicit save.
/// Unknown fields are ignored. Reduced motion is on by default.
/// </summary>
public sealed record UiPreferences(UiTheme Theme = UiTheme.Dark, bool ReduceMotion = true)
{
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
            return (result, null);
        }
    }

    public string ToJson() =>
        $"{{\"schemaVersion\":{SchemaVersion},\"theme\":\"{(Theme == UiTheme.Light ? "light" : "dark")}\",\"reduceMotion\":{(ReduceMotion ? "true" : "false")}}}\n";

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
