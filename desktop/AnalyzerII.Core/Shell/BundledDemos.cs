using AnalyzerII.Core.Abilities;
using AnalyzerII.Core.Health;
using AnalyzerII.Core.Threat;

namespace AnalyzerII.Core.Shell;

/// Validate only the shipped synthetic files. Never enumerate recordings or open a capture source.
public sealed class BundledDemos(string directory) : IDemoSource
{
    public Task<DemoCounts> ReadAsync(CancellationToken cancellation) => Task.Run(() =>
    {
        byte[] Read(string file)
        {
            cancellation.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(Path.Combine(directory, file));
            if (stream.Length is 0 or > 4_194_304) throw new InvalidDataException();
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            cancellation.ThrowIfCancellationRequested();
            return bytes;
        }
        var abilities = AbilityBoard.Load(Read("ability-demo.json")).Count;
        var health = HealthReplay.Load(Read("health-demo.json"), new(true, 3000, 500, 2, 1500)).Length;
        var threat = ThreatReplay.Load(Read("threat-demo.json")).Frames.Length;
        cancellation.ThrowIfCancellationRequested();
        return new DemoCounts(abilities, health, threat);
    }, cancellation);
}
