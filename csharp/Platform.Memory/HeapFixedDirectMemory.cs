namespace Platform.Memory
{
    /// <summary>A zero-initialized heap block with a stable address and fixed capacity.</summary>
    public sealed class HeapFixedDirectMemory : FixedDirectMemoryBase
    {
        /// <summary>Allocates at least one system page.</summary>
        public HeapFixedDirectMemory(long capacity) : base(new HeapResizableDirectMemory(capacity)) { }

        /// <summary>Allocates one system page.</summary>
        public HeapFixedDirectMemory() : this(MinimumCapacity) { }
    }
}
