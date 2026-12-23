using BenchmarkDotNet.Analysers;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Exporters.Json;
using BenchmarkDotNet.Running;

// Dry executes each case once for validation. A minimum sample duration
// applies only to actual measurements. Keep every other diagnostic.
var defaults = DefaultConfig.Instance;
var config = args is ["--job", "Dry", ..]
    ? ManualConfig.CreateEmpty()
        .AddColumnProvider(defaults.GetColumnProviders().ToArray())
        .AddExporter(defaults.GetExporters().ToArray())
        .AddLogger(defaults.GetLoggers().ToArray())
        .AddValidator(defaults.GetValidators().ToArray())
        .AddAnalyser(defaults.GetAnalysers().Where(a => a != MinIterationTimeAnalyser.Default).ToArray())
    : ManualConfig.Create(defaults);
config.AddExporter(JsonExporter.Full);
var benchmarkArguments = args.Length == 0 ? new[] { "--filter", "*" } : args;
var summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly)
    .Run(benchmarkArguments, config).ToArray();

if (summaries.Length == 0)
{
    return args.Any(argument => argument is "--help" or "--list" or "--info") ? 0 : 1;
}

return summaries.All(summary => !summary.HasCriticalValidationErrors
    && summary.Reports.Length > 0
    && summary.Reports.All(report => report.Success && report.ResultStatistics is not null)) ? 0 : 1;
