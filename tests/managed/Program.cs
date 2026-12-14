using System.Globalization;
using AnalyzerII.Core;

if (Measurement.Parse("0") != 0 || Measurement.Parse("12.5") != 12.5
    || Measurement.Parse("") is not null || Measurement.Parse("12x") is not null
    || Measurement.Parse("NaN") is not null || Measurement.Parse("Infinity") is not null)
    throw new InvalidOperationException("Measurement contract failed.");

var contractPath = Path.Combine(AppContext.BaseDirectory, "measurement_contract.tsv");
var cases = 0;
var failures = new List<string>();
foreach (var line in File.ReadLines(contractPath))
{
    if (line.StartsWith('#'))
        continue;
    var tab = line.IndexOf('\t');
    if (tab < 0)
        continue;
    var input = line[..tab];
    var expected = line[(tab + 1)..];
    var actual = Measurement.Parse(input);
    var ok = expected == "unknown"
        ? actual is null
        : actual is double value && BitConverter.DoubleToInt64Bits(value)
            == BitConverter.DoubleToInt64Bits(double.Parse(expected, NumberStyles.Float, CultureInfo.InvariantCulture));
    cases++;
    if (!ok)
        failures.Add($"'{input}': expected {expected}, got {actual?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}");
}

if (cases == 0)
    throw new InvalidOperationException("Contract fixture contained no cases.");
if (failures.Count > 0)
    throw new InvalidOperationException("Contract mismatches:\n" + string.Join("\n", failures));

Console.WriteLine($"Managed smoke test passed ({cases} contract cases).");