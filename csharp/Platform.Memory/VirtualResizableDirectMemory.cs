using System;
using System.IO;

namespace Platform.Memory
{
    /// <summary>Owns a growable block of anonymous virtual memory.</summary>
    /// <remarks>
    /// The reservation reported in <see cref="ResizableDirectMemoryBase.ReservedCapacity"/> consists of whole accessible
    /// pages. Unused virtual addresses are held for future growth and fresh pages are zero-filled by the operating system.
    /// Growth stays in place until the address range is exhausted. An explicitly sized range bounds growth and keeps
    /// the address stable until the reservation reaches zero or the instance is disposed.
    /// Synchronize resizing and disposal with all uses of the pointer.
    /// </remarks>
    public unsafe class VirtualResizableDirectMemory : ResizableDirectMemoryBase
    {
        private static readonly long PageSize = Environment.SystemPageSize;
        private static readonly long CapacityLimit = (long)nint.MaxValue / PageSize * PageSize;
        private static readonly long PreferredAddressSpace = Environment.Is64BitProcess ? 64 * 1024 * 1024 : 4 * 1024 * 1024;
        private static readonly NativeMapper DefaultMapper = new();

        private readonly IVirtualMemoryMapper _mapper;
        private readonly long? _maximumCapacity;
        private VirtualMemoryReservation? _reservation;
        private long _addressSpaceCapacity;

        /// <summary>Creates an empty block. The first reservation maps its address range.</summary>
        public VirtualResizableDirectMemory() : this(0) { }

        /// <summary>Creates a block with space for at least the requested number of bytes and a used size of zero.</summary>
        /// <param name="minimumReservedCapacity">The initial accessible capacity, rounded up to whole pages.</param>
        public VirtualResizableDirectMemory(long minimumReservedCapacity) : this(minimumReservedCapacity, null) { }

        /// <summary>Creates a block with an optional fixed address range.</summary>
        /// <param name="minimumReservedCapacity">The initial accessible capacity, rounded up to whole pages.</param>
        /// <param name="maximumReservedCapacity">
        /// The fixed positive address range, rounded up to whole pages, or null to allow relocation as the block grows.
        /// </param>
        public VirtualResizableDirectMemory(long minimumReservedCapacity, long? maximumReservedCapacity)
            : this(minimumReservedCapacity, maximumReservedCapacity, null) { }

        /// <summary>Creates a block with an optional fixed address range and a selectable mapper.</summary>
        /// <param name="minimumReservedCapacity">The initial accessible capacity, rounded up to whole pages.</param>
        /// <param name="maximumReservedCapacity">
        /// The fixed positive address range, rounded up to whole pages, or null to allow relocation as the block grows.
        /// </param>
        /// <param name="mapper">The anonymous mapping backend, or null to use <see cref="NativeMapper"/>.</param>
        public VirtualResizableDirectMemory(long minimumReservedCapacity, long? maximumReservedCapacity, IVirtualMemoryMapper? mapper)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(minimumReservedCapacity);
            if (maximumReservedCapacity is long maximum)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum, nameof(maximumReservedCapacity));
                _maximumCapacity = RoundToPage(maximum, nameof(maximumReservedCapacity));
            }
            _mapper = mapper ?? DefaultMapper;
            SetReservedCapacity(minimumReservedCapacity);
        }

        /// <inheritdoc/>
        protected override string ObjectName => nameof(VirtualResizableDirectMemory);

        private protected override long AdjustReservedCapacity(long oldCapacity, long requestedCapacity)
        {
            var capacity = RoundToPage(requestedCapacity, nameof(requestedCapacity));
            var limit = _maximumCapacity ?? CapacityLimit;
            if (capacity > limit)
            {
                throw new CapacityOverflowException(nameof(requestedCapacity), requestedCapacity);
            }
            if (capacity <= oldCapacity)
            {
                return capacity;
            }
            return oldCapacity <= limit / 2 ? Math.Max(capacity, oldCapacity * 2) : limit;
        }

        /// <inheritdoc/>
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            if (newReservedCapacity == 0)
            {
                ReleaseReservation();
                Pointer = IntPtr.Zero;
            }
            else if (newReservedCapacity < oldReservedCapacity)
            {
                _reservation!.Decommit(newReservedCapacity, oldReservedCapacity - newReservedCapacity);
            }
            else if (newReservedCapacity <= _addressSpaceCapacity)
            {
                _reservation!.Commit(oldReservedCapacity, newReservedCapacity - oldReservedCapacity);
            }
            else
            {
                ExpandAddressSpace(oldReservedCapacity, newReservedCapacity);
            }
        }

        /// <inheritdoc/>
        protected override void DisposePointer(IntPtr pointer, long usedCapacity) => ReleaseReservation();

        private void ExpandAddressSpace(long oldCapacity, long newCapacity)
        {
            var addressSpace = _maximumCapacity ?? Math.Max(PreferredAddressSpace, newCapacity);
            VirtualMemoryReservation replacement;
            try
            {
                replacement = _mapper.ReserveAddressSpace(addressSpace);
            }
            catch (Exception error) when (_maximumCapacity is null && addressSpace > newCapacity &&
                                          error is IOException or OutOfMemoryException)
            {
                addressSpace = newCapacity;
                replacement = _mapper.ReserveAddressSpace(addressSpace);
            }

            try
            {
                replacement.Commit(0, newCapacity);
                if (oldCapacity != 0)
                {
                    Buffer.MemoryCopy((void*)Pointer, (void*)replacement.DangerousGetHandle(), newCapacity, oldCapacity);
                }
            }
            catch
            {
                replacement.Dispose();
                throw;
            }

            _reservation?.Dispose();
            _reservation = replacement;
            _addressSpaceCapacity = addressSpace;
            Pointer = replacement.DangerousGetHandle();
        }

        private void ReleaseReservation()
        {
            _reservation?.Dispose();
            _reservation = null;
            _addressSpaceCapacity = 0;
        }

        private static long RoundToPage(long capacity, string parameterName)
        {
            if (capacity > CapacityLimit)
            {
                throw new CapacityOverflowException(parameterName, capacity);
            }
            return (capacity + (PageSize - 1)) / PageSize * PageSize;
        }
    }
}
