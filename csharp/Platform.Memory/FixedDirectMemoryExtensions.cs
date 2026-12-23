using System;

namespace Platform.Memory
{
    /// <summary>Typed access to fixed allocations.</summary>
    public static class FixedDirectMemoryExtensions
    {
        /// <summary>
        /// Creates a view initially spanning the whole allocation. Each view has its own logical
        /// length. Growth beyond capacity throws <see cref="OverGrowException"/>.
        /// </summary>
        public static IRawMemory<T> AsRawMemory<T>(this IFixedDirectMemory memory) where T : unmanaged
        {
            ArgumentNullException.ThrowIfNull(memory);
            return new RawMemory<T>(new FixedView(memory));
        }

        // RawMemory manages initialization and aliasing. Only this private cursor can change
        // length, and it has no way to resize or dispose the caller's allocation.
        private sealed class FixedView(IFixedDirectMemory memory) : IResizableDirectMemory
        {
            private long _used = memory.Capacity;

            public IntPtr Pointer => memory.Pointer;
            public bool IsReadOnly => memory.IsReadOnly;
            public long Size => UsedCapacity;
            public long UsedCapacity
            {
                get
                {
                    _ = memory.Capacity; // Check the owner's lifetime even for Length.
                    return _used;
                }
                set
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(value);
                    if (value > memory.Capacity)
                    {
                        throw new OverGrowException(value - _used, memory.Capacity - _used);
                    }
                    _used = value;
                }
            }

            public long ReservedCapacity
            {
                get => memory.Capacity;
                set => throw new OverGrowException(value - _used, memory.Capacity - _used);
            }

            public void ShrinkToFit()
            {
                // A fixed allocation retains all spare bytes.
            }

            public void Dispose()
            {
                // The caller owns the block. The view holds no resources of its own.
            }

            // Neither property can change, so the view need not retain subscribers.
            public event Action<IntPtr, IntPtr>? PointerChanged
            {
                add => _ = value;
                remove => _ = value;
            }

            public event Action<long, long>? CapacityChanged
            {
                add => _ = value;
                remove => _ = value;
            }
        }
    }
}
