using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AnalyzerII.Core.Profiles;

/// <summary>
/// Tracked baseline profiles plus user-local profiles (P04.04). Tracked documents are named
/// <c>profiles/...</c>, local ones <c>local/...</c>, so diagnostics show which side set a field.
/// Local profiles may extend tracked ones but must not reuse their ids; the resolver reports a
/// duplicate id as an error rather than letting either side win. Nothing here writes tracked files.
/// </summary>
public sealed partial class ProfileCatalog
{
    public string TrackedDirectory { get; }
    public string? LocalDirectory { get; }
    public IReadOnlyList<ProfileDocument> Documents { get; }
    /// <summary>Profile ids by document name, for documents that parse and declare an id.</summary>
    public IReadOnlyDictionary<string, string> Ids { get; }

    private ProfileCatalog(string tracked, string? local, List<ProfileDocument> docs, Dictionary<string, string> ids)
    {
        TrackedDirectory = tracked;
        LocalDirectory = local;
        Documents = docs;
        Ids = ids;
    }

    /// <summary>Default per-user folder for local profiles: %LOCALAPPDATA%\AnalyzerII\profiles\local.</summary>
    public static string DefaultLocalDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnalyzerII", "profiles", "local");

    public static ProfileCatalog Load(string trackedDirectory, string? localDirectory)
    {
        if (localDirectory is not null && IsInside(localDirectory, trackedDirectory))
            throw new InvalidOperationException("the local profile folder must not be inside the tracked profile folder");
        var docs = new List<ProfileDocument>();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string dir, string prefix)
        {
            if (!Directory.Exists(dir))
                return;
            foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories)
                         .Where(f => !f.EndsWith(".schema.json", StringComparison.OrdinalIgnoreCase))
                         .Order(StringComparer.Ordinal))
            {
                var name = prefix + Path.GetRelativePath(dir, file).Replace('\\', '/');
                var text = File.ReadAllText(file);
                docs.Add(new ProfileDocument(name, text));
                try
                {
                    using var json = JsonDocument.Parse(text);
                    if (json.RootElement.ValueKind == JsonValueKind.Object
                        && json.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                        ids[name] = id.GetString()!;
                }
                catch (JsonException)
                {
                    // The resolver reports the document if it is ever needed.
                }
            }
        }
        Add(trackedDirectory, "profiles/");
        if (localDirectory is not null)
            Add(localDirectory, "local/");
        return new ProfileCatalog(trackedDirectory, localDirectory, docs, ids);
    }

    /// <summary>Distinct profile ids in document order.</summary>
    public IReadOnlyList<string> ProfileIds => Ids.Values.Distinct(StringComparer.Ordinal).ToList();

    public bool IsLocal(string profileId) =>
        Ids.Any(kv => kv.Value == profileId && kv.Key.StartsWith("local/", StringComparison.Ordinal));

    /// <summary>Directories that saves and exports must never write into.</summary>
    public IReadOnlyList<string> ProtectedDirectories => [TrackedDirectory];

    [GeneratedRegex("^[a-z][a-z0-9._-]{0,63}$")]
    private static partial Regex IdPattern();

    /// <summary>
    /// Creates a local profile that extends <paramref name="baseId"/> unchanged: same geometry,
    /// detectors as inherited (tracked ones are disabled). Returns the written path. Refuses ids
    /// that already exist anywhere and bases that do not resolve. Calibrate it with an override
    /// or by editing the local file; tracked files are never touched.
    /// </summary>
    public string CreateLocalProfile(string newId, string baseId)
    {
        if (LocalDirectory is null)
            throw new InvalidOperationException("no local profile folder configured");
        if (!IdPattern().IsMatch(newId))
            throw new ArgumentException("profile id must match [a-z][a-z0-9._-]{0,63}", nameof(newId));
        if (Ids.Values.Contains(newId, StringComparer.Ordinal))
            throw new InvalidOperationException($"profile id '{newId}' already exists");
        var baseline = ProfileResolver.Resolve(Documents, baseId);
        if (!baseline.Ok)
            throw new InvalidOperationException($"base profile does not resolve: {baseline.Error?.Path}: {baseline.Error?.Message}");
        var path = Path.Combine(LocalDirectory, newId + ".json");
        if (File.Exists(path))
            throw new InvalidOperationException($"refusing to overwrite {path}");
        var text = new JsonObject { ["schemaVersion"] = 2, ["id"] = newId, ["extends"] = baseId }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
        var check = ProfileResolver.Resolve([.. Documents, new ProfileDocument("local/" + newId + ".json", text)], newId);
        if (!check.Ok)
            throw new InvalidOperationException($"new profile would not resolve: {check.Error?.Path}: {check.Error?.Message}");
        Directory.CreateDirectory(LocalDirectory);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: false);
        return path;
    }

    public static bool IsInside(string path, string root)
    {
        var r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        return p.StartsWith(r, StringComparison.OrdinalIgnoreCase);
    }
}
