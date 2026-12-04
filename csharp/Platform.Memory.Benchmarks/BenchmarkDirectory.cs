namespace Platform.Memory.Benchmarks;

internal sealed class BenchmarkDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("platform-memory-benchmarks-");

    public string FilePath(string name) => Path.Combine(_directory.FullName, name);

    public void Dispose() => _directory.Delete(recursive: true);
}
