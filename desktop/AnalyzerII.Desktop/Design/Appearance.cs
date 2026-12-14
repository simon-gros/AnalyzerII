using AnalyzerII.Core.Shell;
using System.Windows;

namespace AnalyzerII.Desktop;

/// <summary>
/// Owns the applied theme and motion preference for the whole application. Only the palette
/// dictionary (merged index 0) is replaced, so open windows keep their styles and bindings and
/// follow through DynamicResource. Saving failures are reported, never thrown.
/// </summary>
internal static class Appearance
{
    public static string Path { get; private set; } = UiPreferences.DefaultPath;
    public static UiPreferences Current { get; private set; } = UiPreferences.Default;
    public static string? LastProblem { get; private set; }

    public static void Load(string? path)
    {
        Path = path ?? UiPreferences.DefaultPath;
        var (preferences, diagnostic) = UiPreferences.Load(Path);
        LastProblem = diagnostic;
        if (diagnostic is not null)
            System.Diagnostics.Trace.TraceWarning("AnalyzerII preferences: " + diagnostic);
        Apply(preferences);
    }

    /// <summary>Apply and persist. Returns null on success or the reason the save failed.</summary>
    public static string? Change(UiPreferences preferences)
    {
        if (preferences == Current)
            return null;
        Apply(preferences);
        LastProblem = preferences.Save(Path);
        return LastProblem;
    }

    private static void Apply(UiPreferences preferences)
    {
        var resources = Application.Current.Resources;
        if (preferences.Theme != Current.Theme || resources.MergedDictionaries[0].Source is null
            || !resources.MergedDictionaries[0].Source.OriginalString.Contains(Name(preferences.Theme), StringComparison.Ordinal))
        {
            resources.MergedDictionaries[0] = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/Design/{Name(preferences.Theme)}.xaml"),
            };
        }
        // Windows' own animation setting always wins over the in-app preference.
        resources["Ui.MotionAllowed"] = !preferences.ReduceMotion && SystemParameters.ClientAreaAnimation;
        Current = preferences;
    }

    private static string Name(UiTheme theme) => theme == UiTheme.Light ? "Light" : "Dark";
}
