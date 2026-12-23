using System;
using System.Diagnostics.CodeAnalysis;

namespace Platform.Memory
{
    /// <summary>Owns one allocation and exposes its full capacity for its entire lifetime.</summary>
    public abstract class FixedDirectMemoryBase : IFixedDirectMemory
    {
        private protected ResizableDirectMemoryBase Storage { get; }

        /// <summary>The minimum allocation in bytes, one system page.</summary>
        public static readonly long MinimumCapacity = Environment.SystemPageSize;

        private protected FixedDirectMemoryBase(ResizableDirectMemoryBase storage)
        {
            Storage = storage;
            // Keep the entire mapping on close, independently of any typed view's length.
            Storage.Resize(Storage.ReservedCapacity);
        }

        /// <inheritdoc/>
        public long Capacity => Storage.Size;

        /// <inheritdoc/>
        public long Size => Capacity;

        /// <inheritdoc/>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements IDirectMemory.Pointer.")]
        public IntPtr Pointer => Storage.Pointer;

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases the owned storage on explicit disposal.</summary>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                Storage.Dispose();
            }
        }
    }
}
