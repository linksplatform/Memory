using Platform.Memory;

static void Check(bool condition, string path, string description)
{
    if (!condition)
    {
        throw new InvalidDataException($"{path}: {description}");
    }
}

static ulong Value(int index, int count) => index == count - 1 ? 0 : 0x0102030405060708UL + (ulong)index;

static void CheckReservations(string directory, int page)
{
    var path = Path.Combine(directory, "reservation.bin");
    foreach (var length in new[] { 0, 1, page - 1, page, page + 1, 2 * page })
    {
        File.WriteAllBytes(path, new byte[length]);
        var reservation = length <= page ? page : 2 * page;
        using (var memory = new FileMappedResizableDirectMemory(path))
        {
            Check(memory.UsedCapacity == length, path, $"unexpected logical length for {length} bytes");
            Check(memory.ReservedCapacity == reservation, path, $"unexpected reservation for {length} bytes");
            Check(new FileInfo(path).Length == reservation, path, $"unexpected open file length for {length} bytes");
        }
        Check(new FileInfo(path).Length == length, path, $"unexpected closed file length for {length} bytes");
    }
    File.Delete(path);
}

if (args.Length != 2 || (args[0] != "write" && args[0] != "read"))
{
    throw new ArgumentException("Expected write|read DIRECTORY");
}

var page = Environment.SystemPageSize;
var writing = args[0] == "write";
if (writing)
{
    CheckReservations(args[1], page);
}

foreach (var count in new[] { 0, 3, page / sizeof(ulong), page / sizeof(ulong) + 1 })
{
    var path = Path.Combine(args[1], $"{count}.bin");
    var length = count * sizeof(ulong);
    if (!writing)
    {
        Check(new FileInfo(path).Length == length, path, "unexpected fixture length");
    }

    using (var memory = new FileMappedResizableDirectMemory(path))
    {
        var reservation = Math.Max(page, (length + page - 1) / page * page);
        if (writing)
        {
            memory.ReservedCapacity = reservation + page;
            memory.UsedCapacity = length;
        }
        else
        {
            Check(memory.ReservedCapacity == reservation, path, "unexpected reopened reservation");
        }

        Check(new FileInfo(path).Length == memory.ReservedCapacity, path, "unexpected open file length");
        Check(memory.UsedCapacity == length, path, "unexpected logical length");
        unsafe
        {
            var values = (ulong*)memory.Pointer.ToPointer();
            for (var i = 0; i < count; i++)
            {
                if (writing)
                {
                    values[i] = Value(i, count);
                }
                else
                {
                    Check(values[i] == Value(i, count), path, $"unexpected value at {i}");
                }
            }
        }
    }
    Check(new FileInfo(path).Length == length, path, "unexpected closed file length");
}
