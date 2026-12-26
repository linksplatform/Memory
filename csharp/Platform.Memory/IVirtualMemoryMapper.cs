using System;
using System.Runtime.InteropServices;

namespace Platform.Memory
{
    /// <summary>Reserves anonymous virtual address ranges for direct memory.</summary>
    public interface IVirtualMemoryMapper
    {
        /// <summary>Reserves a page-aligned address range with all pages initially inaccessible.</summary>
        /// <param name="capacity">A positive multiple of the system page size, in bytes.</param>
        /// <returns>A reservation that owns the address range.</returns>
        VirtualMemoryReservation ReserveAddressSpace(long capacity);
    }

    /// <summary>Owns a contiguous virtual address range until it is disposed.</summary>
    public abstract class VirtualMemoryReservation : SafeHandle
    {
        /// <summary>Initializes a reservation whose native address is set by the implementation.</summary>
        protected VirtualMemoryReservation() : base(IntPtr.Zero, ownsHandle: true) { }

        /// <inheritdoc/>
        public override bool IsInvalid => handle == IntPtr.Zero;

        /// <summary>Makes previously uncommitted pages accessible and zero-filled without moving the range.</summary>
        /// <param name="offset">The page-aligned offset in bytes.</param>
        /// <param name="length">The positive page-aligned length in bytes.</param>
        /// <remarks>On failure the previous contents and accessibility must be preserved.</remarks>
        protected internal abstract void Commit(long offset, long length);

        /// <summary>Discards committed pages and makes them inaccessible without releasing their addresses.</summary>
        /// <param name="offset">The page-aligned offset in bytes.</param>
        /// <param name="length">The positive page-aligned length in bytes.</param>
        /// <remarks>On failure the previous contents and accessibility must be preserved.</remarks>
        protected internal abstract void Decommit(long offset, long length);
    }
}
