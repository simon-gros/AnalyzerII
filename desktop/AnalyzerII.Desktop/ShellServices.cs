using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Shell;
using System.IO;

namespace AnalyzerII.Desktop;

/// <summary>Stores the last section and profile id with the appearance preferences.</summary>
internal sealed class ShellMemory(Action<string?> report) : IShellMemory
{
    public string? Section => Appearance.Current.Section;
    public string? Profile => Appearance.Current.Profile;
    public void Remember(string section, string? profile) =>
        report(Appearance.Change(Appearance.Current with { Section = section, Profile = profile }));
}

/// <summary>Tracked profiles found above the executable plus the user's local profiles.</summary>
internal sealed class DesktopProfiles : IProfileSource
{
    public IReadOnlyList<string> ListIds()
    {
        var tracked = FindTracked() ?? throw new DirectoryNotFoundException("tracked profiles not found");
        return ProfileCatalog.Load(tracked, ProfileCatalog.DefaultLocalDirectory).ProfileIds;
    }

    /// <summary>Development layout: the repository's tracked profiles folder above the executable.</summary>
    public static string? FindTracked()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "profiles");
            if (File.Exists(Path.Combine(candidate, "profile-v2.schema.json")))
                return candidate;
        }
        return null;
    }
}
