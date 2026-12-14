using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnalyzerII.Core.Profiles;

/// <summary>A profile document and the name shown in diagnostics (for example a relative path).</summary>
public sealed record ProfileDocument(string Name, string Text);

/// <summary>Physical client size and the user's UI scale setting.</summary>
public sealed record LayoutTarget(uint Width, uint Height, uint UiScalePercent);

/// <summary>A validation failure: field path in the merged profile and the document that set it.</summary>
public sealed record ProfileError(string Path, string Message, string? Source);

public sealed record PlacedAnchor(string Id, int X, int Y, int[] Rgb, int Tolerance);

public sealed record PlacedRegion(string Id, int X, int Y, int Width, int Height, string[] Anchors);

public sealed record ProfileLayout(
    LayoutTarget Target, bool Exact, ulong ScaleNum, ulong ScaleDen,
    PlacedAnchor[] Anchors, PlacedRegion[] Regions);

/// <summary>
/// Result of <see cref="ProfileResolver.Resolve"/>. When <see cref="Ok"/> is false only
/// <see cref="Error"/> is set. <see cref="Profile"/> is the merged, validated profile as JSON.
/// A target that cannot be laid out leaves <see cref="Layout"/> null and sets <see cref="LayoutError"/>.
/// </summary>
public sealed record ProfileResolution(
    bool Ok, string[]? Chain, string? BaseDigest, JsonElement? Profile,
    ProfileLayout? Layout, ProfileError? LayoutError, ProfileError? Error);

/// <summary>Thrown for ABI-level failures (missing library, version mismatch, malformed request).</summary>
public sealed class ProfileAbiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// Managed access to <c>analyzer_profile_resolve</c> in analyzer_ffi.dll (docs/ABI.md).
/// Thread-safe and allocation-only; call off the UI thread for large catalogs.
/// </summary>
public static class ProfileResolver
{
    public const uint AbiVersion = 1;
    public const int StatusOk = 0;
    public const int StatusInvalidArgument = -2;
    public const int StatusVersionMismatch = -3;
    public const int StatusBufferTooSmall = -6;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_profile_resolve", ExactSpelling = true)]
    private static extern int NativeResolve(uint abiVersion, byte[] request, nuint requestLen,
        byte[]? buffer, nuint bufferLen, out nuint outLen);

    /// <summary>Raw call for contract tests: returns the status and the result bytes, if any.</summary>
    public static int Call(uint abiVersion, byte[] request, int initialBuffer, out byte[] result)
    {
        var buffer = initialBuffer > 0 ? new byte[initialBuffer] : null;
        while (true)
        {
            var status = NativeResolve(abiVersion, request, (nuint)request.Length, buffer, (nuint)(buffer?.Length ?? 0), out var needed);
            if (status == StatusBufferTooSmall && (buffer is null || (nuint)buffer.Length < needed))
            {
                buffer = new byte[checked((int)needed)];
                continue;
            }
            result = status == StatusOk ? buffer.AsSpan(0, checked((int)needed)).ToArray() : [];
            return status;
        }
    }

    public static ProfileResolution Resolve(IReadOnlyList<ProfileDocument> catalog, string id,
        ProfileDocument? local = null, LayoutTarget? target = null)
    {
        var request = JsonSerializer.SerializeToUtf8Bytes(new { catalog, id, local, target }, Json);
        var status = Call(AbiVersion, request, 64 * 1024, out var bytes);
        if (status != StatusOk)
            throw new ProfileAbiException(status, $"analyzer_profile_resolve failed with status {status}");
        return JsonSerializer.Deserialize<ProfileResolution>(Encoding.UTF8.GetString(bytes), Json)
            ?? throw new ProfileAbiException(status, "empty profile result");
    }
}
