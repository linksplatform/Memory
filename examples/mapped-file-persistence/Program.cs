using Platform.Memory;

int[] expected = [17, -29, 42];
var directory = Directory.CreateTempSubdirectory("platform-memory-persistence-");
var path = Path.Combine(directory.FullName, "values.bin");

try
{
    var byteCount = (long)expected.Length * sizeof(int);
    using (var writer = new FileMappedResizableDirectMemory(path))
    using (var values = new DirectMemoryAsArrayMemoryAdapter<int>(writer))
    {
        writer.Reserve(byteCount);
        for (var index = 0; index < expected.Length; index++)
        {
            values[index] = expected[index];
        }

        // On disposal, the file is truncated to the initialized bytes.
        writer.UsedCapacity = byteCount;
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
