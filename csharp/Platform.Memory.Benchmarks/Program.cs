using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Exporters.Json;
using BenchmarkDotNet.Running;

var config = DefaultConfig.Instance.AddExporter(JsonExporter.Full);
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
