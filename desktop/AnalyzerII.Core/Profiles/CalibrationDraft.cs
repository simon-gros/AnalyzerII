using System.Text.Json;
using System.Text.Json.Nodes;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Profiles;

/// <summary>
/// Editable local calibration for one profile (P04.03). Edits are kept as a local override
/// document pinned to the baseline digest and re-resolved by the Rust core after every change,
/// so <see cref="Preview"/> always reflects exactly what would load. Tracked baseline documents
/// are never modified. Coordinates are reference pixels; client-pixel editing (sampling,
/// rectangle selection) requires a layout whose target equals the reference
/// (<see cref="ProfileLayout.Exact"/>). Not thread-safe; use from one thread.
/// </summary>
public sealed class CalibrationDraft
{
    public const string DraftName = "local draft";
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private readonly IReadOnlyList<ProfileDocument> _catalog;
    private JsonObject _patch;

    public string ProfileId { get; }
    public string BaseDigest { get; }
    public LayoutTarget? Target { get; private set; }
    public ProfileResolution Preview { get; private set; }
    public bool IsDirty { get; private set; }

    private CalibrationDraft(IReadOnlyList<ProfileDocument> catalog, string profileId, string baseDigest,
        LayoutTarget? target, JsonObject patch)
    {
        _catalog = catalog;
        ProfileId = profileId;
        BaseDigest = baseDigest;
        Target = target;
        _patch = patch;
        Preview = Resolve();
    }

    /// <summary>Starts an empty draft. Throws if the baseline itself does not resolve.</summary>
    public static CalibrationDraft Create(IReadOnlyList<ProfileDocument> catalog, string profileId, LayoutTarget? target = null)
    {
        var baseline = ProfileResolver.Resolve(catalog, profileId);
        if (!baseline.Ok)
            throw new InvalidOperationException($"baseline does not resolve: {baseline.Error}");
        return new CalibrationDraft(catalog, profileId, baseline.BaseDigest!, target, EmptyPatch(profileId, baseline.BaseDigest!));
    }

    /// <summary>
    /// Imports a saved override. Returns null with <paramref name="error"/> set when the text is
    /// not an override for this baseline (including a stale digest); nothing is applied then.
    /// </summary>
    public static CalibrationDraft? Import(IReadOnlyList<ProfileDocument> catalog, string profileId, string overrideText,
        LayoutTarget? target, out ProfileError? error)
    {
        var check = ProfileResolver.Resolve(catalog, profileId, new ProfileDocument(DraftName, overrideText));
        error = check.Error;
        if (!check.Ok)
            return null;
        var patch = JsonNode.Parse(overrideText)!.AsObject();
        return new CalibrationDraft(catalog, profileId, check.BaseDigest!, target, patch);
    }

    private static JsonObject EmptyPatch(string id, string digest) => new()
    {
        ["schemaVersion"] = 2,
        ["overrides"] = new JsonObject { ["id"] = id, ["digest"] = digest },
    };

    public void SetTarget(LayoutTarget? target)
    {
        Target = target;
        Preview = Resolve();
    }

    /// <summary>Sets a region rectangle in reference pixels (adds the region if new; then anchors are required).</summary>
    public void SetRegion(string id, int x, int y, int width, int height, IReadOnlyList<string>? anchors = null)
    {
        var entry = Entry("regions", id);
        entry["x"] = x;
        entry["y"] = y;
        entry["width"] = width;
        entry["height"] = height;
        if (anchors is not null)
            entry["anchors"] = new JsonArray(anchors.Select(a => (JsonNode)a).ToArray());
        Changed();
    }

    public void SetAnchor(string id, int x, int y, byte r, byte g, byte b, int? tolerance = null)
    {
        var entry = Entry("anchors", id);
        entry["x"] = x;
        entry["y"] = y;
        entry["rgb"] = new JsonArray(r, g, b);
        if (tolerance is int t)
            entry["tolerance"] = t;
        Changed();
    }

    /// <summary>Moves an anchor to a client pixel of <paramref name="frame"/> and adopts its colour.</summary>
    public void SampleAnchor(string id, FramePixels frame, int x, int y, int? tolerance = null)
    {
        RequireExactFor(frame);
        var rgb = frame.Rgb(x, y) ?? throw new ArgumentOutOfRangeException(nameof(x), "pixel outside the frame");
        SetAnchor(id, x, y, rgb.R, rgb.G, rgb.B, tolerance);
    }

    /// <summary>Sets a region from a client rectangle selected on <paramref name="frame"/>.</summary>
    public void SelectRegion(string id, FramePixels frame, int x, int y, int width, int height)
    {
        RequireExactFor(frame);
        SetRegion(id, x, y, width, height);
    }

    /// <summary>
    /// Makes this client size and UI scale the profile's reference with fixed scaling, for a
    /// layout calibrated directly on the user's client. Existing coordinates keep their values
    /// and must be re-selected; validation reports any that no longer fit.
    /// </summary>
    public void AdoptReference(FramePixels frame, uint uiScalePercent)
    {
        _patch["reference"] = new JsonObject
        {
            ["width"] = frame.Width,
            ["height"] = frame.Height,
            ["uiScalePercent"] = uiScalePercent,
        };
        _patch["scaling"] = "fixed";
        Target = new LayoutTarget((uint)frame.Width, (uint)frame.Height, uiScalePercent);
        Changed();
    }

    public void SetDetectorEnabled(string id, bool enabled)
    {
        Entry("detectors", id)["enabled"] = enabled;
        Changed();
    }

    /// <summary>Discards every edit; the preview returns to the baseline.</summary>
    public void Reset()
    {
        _patch = EmptyPatch(ProfileId, BaseDigest);
        IsDirty = false;
        Preview = Resolve();
    }

    /// <summary>The override document as it would be saved or exported.</summary>
    public string ToOverrideJson() => _patch.ToJsonString(Pretty) + "\n";

    /// <summary>
    /// Saves the override to <paramref name="path"/> atomically. Refuses invalid drafts and any
    /// path inside <paramref name="protectedRoots"/> (pass the tracked profiles directory).
    /// </summary>
    public void Save(string path, IEnumerable<string> protectedRoots)
    {
        if (!Preview.Ok)
            throw new InvalidOperationException($"draft is invalid: {Preview.Error}");
        var full = Path.GetFullPath(path);
        foreach (var root in protectedRoots)
        {
            var r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            if (full.StartsWith(r, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"refusing to write inside protected directory {root}");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        File.WriteAllText(temp, ToOverrideJson());
        File.Move(temp, full, overwrite: true);
        IsDirty = false;
    }

    /// <summary>Default per-user location: %LOCALAPPDATA%\AnalyzerII\profiles\overrides\{id}.json.</summary>
    public static string DefaultPath(string profileId) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AnalyzerII", "profiles", "overrides", profileId + ".json");

    private void RequireExactFor(FramePixels frame)
    {
        if (Preview.Layout is not { Exact: true } layout
            || layout.Target.Width != (uint)frame.Width || layout.Target.Height != (uint)frame.Height)
            throw new InvalidOperationException(
                "client editing needs a layout equal to the reference at this frame size; adopt the reference or calibrate at the reference size");
    }

    private JsonObject Entry(string collection, string id)
    {
        if (_patch[collection] is not JsonArray items)
            _patch[collection] = items = [];
        foreach (var item in items)
            if (item is JsonObject o && (string?)o["id"] == id)
                return o;
        var created = new JsonObject { ["id"] = id };
        items.Add(created);
        return created;
    }

    private void Changed()
    {
        IsDirty = true;
        Preview = Resolve();
    }

    private ProfileResolution Resolve() =>
        ProfileResolver.Resolve(_catalog, ProfileId, new ProfileDocument(DraftName, ToOverrideJson()), Target);
}
