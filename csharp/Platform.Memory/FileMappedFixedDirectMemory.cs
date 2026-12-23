namespace Platform.Memory
{
    /// <summary>A persistent, writable mapping that never remaps or truncates existing data.</summary>
    public sealed class FileMappedFixedDirectMemory : FixedDirectMemoryBase
    {
        /// <summary>Maps the larger of the file length and requested capacity, rounded up to whole pages.</summary>
        public FileMappedFixedDirectMemory(string path, long capacity)
            : base(new FileMappedResizableDirectMemory(path, capacity)) { }

        /// <summary>Maps the entire file with a minimum of one page.</summary>
        public FileMappedFixedDirectMemory(string path) : this(path, MinimumCapacity) { }

        /// <summary>Flushes the mapping without changing its size or address.</summary>
        public void Flush() => ((FileMappedResizableDirectMemory)Storage).Flush();
    }
}
