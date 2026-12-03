// Shows how the file length changes when a mapped view cannot be created
// after the file was extended. Pass a directory, for example a tmpfs mount.
using System;
using System.IO;
using System.IO.MemoryMappedFiles;

var directory = args.Length > 0 ? args[0] : Path.GetTempPath();
var path = Path.Combine(directory, $"probe-{Guid.NewGuid():N}");
const long oldLength = 4096;
const long newLength = long.MaxValue / 2;
try
{
    using var handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
    RandomAccess.SetLength(handle, oldLength);
    try
    {
        RandomAccess.SetLength(handle, newLength);
        Console.WriteLine($"extended: {RandomAccess.GetLength(handle)}");
        using var mapping = MemoryMappedFile.CreateFromFile(handle, null, newLength,
            MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
        Console.WriteLine($"mapping created: {RandomAccess.GetLength(handle)}");
        using var view = mapping.CreateViewAccessor(0, newLength);
        Console.WriteLine("view created");
    }
    catch (Exception error)
    {
        Console.WriteLine($"failed: {error.GetType().Name}: {error.Message}");
    }
    Console.WriteLine($"before rollback: handle {RandomAccess.GetLength(handle)}, path {new FileInfo(path).Length}");
    RandomAccess.SetLength(handle, oldLength);
    Console.WriteLine($"after rollback: handle {RandomAccess.GetLength(handle)}, path {new FileInfo(path).Length}");
}
finally
{
    File.Delete(path);
}
