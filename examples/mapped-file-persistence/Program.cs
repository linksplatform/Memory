using Platform.Memory;

int[] expected = [17, -29, 42];
var directory = Directory.CreateTempSubdirectory("platform-memory-persistence-");
var path = Path.Combine(directory.FullName, "values.bin");

try
{
    var byteCount = (long)expected.Length * sizeof(int);
    using (var writer = new FileMappedResizableDirectMemory(path))
    {
        writer.AsRawMemory<int>().GrowFrom(expected);
    }

    using var reader = new FileMappedResizableDirectMemory(path, FileAccess.Read);
    if (reader.UsedCapacity != byteCount || !reader.AsReadOnlySpan<int>().SequenceEqual(expected))
    {
        throw new InvalidDataException("The reopened file does not contain the expected values.");
    }

    Console.WriteLine($"Verified {expected.Length} values after reopening the mapped file.");
}
finally
{
    directory.Delete(recursive: true);
}
