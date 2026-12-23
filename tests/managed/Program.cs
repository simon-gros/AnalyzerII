using System.Globalization;
using AnalyzerII.Core;

if (args is ["--fake-ocr", var fakeMode]) { FakeOcrService.Run(fakeMode); return; }

if (Measurement.Parse("0") != 0 || Measurement.Parse("12.5") != 12.5
    || Measurement.Parse("") is not null || Measurement.Parse("12x") is not null
    || Measurement.Parse("NaN") is not null || Measurement.Parse("Infinity") is not null)
    throw new InvalidOperationException("Measurement contract failed.");

var failures = new List<string>();
var measurementCases = MeasurementContract(failures);
var eventCases = EventTests.Run(failures);
var replayObservations = ReplayEventTests.Run(failures);
var profileChecks = ProfileTests.Run(failures);
var previewChecks = CapturePreviewTests.Run(failures);
var calibrationChecks = CalibrationTests.Run(failures);
var ocrPreviewChecks = OcrPreviewTests.Run(failures);
var designChecks = DesignTests.Run(failures);
var preferenceChecks = PreferencesTests.Run(failures);
var navigationChecks = NavigationTests.Run(failures);
var overviewChecks = OverviewTests.Run(failures);
var eventLogChecks = EventLogTests.Run(failures);
var trendChecks = HealthTrendTests.Run(failures);
var abilitySortChecks = AbilitySortTests.Run(failures);
var shellChecks = ShellTests.Run(failures);
var threatChecks = ThreatTests.Run(failures);
var healthChecks = HealthTests.Run(failures);
var abilityChecks = AbilityTests.Run(failures);
var catalogChecks = ProfileCatalogTests.Run(failures);
var ocrWorkerChecks = OcrWorkerTests.Run(failures);
var referenceChecks = ReferenceTests.Run(failures);
var awardChecks = AwardTests.Run(failures);
var hudChecks = HudTests.Run(failures);
var historyChecks = HistoryTests.Run(failures);
var fishingChecks = FishingTests.Run(failures);

if (failures.Count > 0)
    throw new InvalidOperationException($"{failures.Count} failure(s):\n" + string.Join("\n", failures));

Console.WriteLine($"Managed smoke test passed ({measurementCases} measurement contract cases, {eventCases} event contract cases, {replayObservations} replay observations from the Rust core, {profileChecks} profile ABI checks, {calibrationChecks} calibration checks, {previewChecks} capture preview checks, {ocrPreviewChecks} OCR preview checks, {catalogChecks} catalog checks, {abilityChecks} ability checks, {healthChecks} health checks, {threatChecks} threat checks, {shellChecks} shell checks, {designChecks} design checks, {preferenceChecks} preference checks, {navigationChecks} navigation checks, {overviewChecks} overview checks, {eventLogChecks} event log checks, {trendChecks} health trend checks, {abilitySortChecks} ability sort checks, {ocrWorkerChecks} OCR worker checks, {referenceChecks} reference checks, {awardChecks} award checks, {hudChecks} HUD checks, {historyChecks} history checks, {fishingChecks} fishing checks).");

static int MeasurementContract(List<string> failures)
{
    var cases = 0;
    foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "measurement_contract.tsv")))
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
            failures.Add($"measurement '{input}': expected {expected}, got {actual?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}");
    }
    if (cases == 0)
        failures.Add("measurement fixture contained no cases");
    return cases;
}