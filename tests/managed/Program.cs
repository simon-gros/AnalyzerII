using AnalyzerII.Core;

if (Measurement.Parse("0") != 0 || Measurement.Parse("12.5") != 12.5
    || Measurement.Parse("") is not null || Measurement.Parse("12x") is not null
    || Measurement.Parse("NaN") is not null || Measurement.Parse("Infinity") is not null)
    throw new InvalidOperationException("Measurement contract failed.");

Console.WriteLine("Managed smoke test passed.");
