using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block allocated in Heap.</para>
    /// <para>Представляет блок памяти, выделенный в "куче".</para>
    /// </summary>
    public unsafe class HeapResizableDirectMemory : ResizableDirectMemoryBase
    {
        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"Heap stored memory block at {Pointer} address.";
        }

        #endregion

        #region Constructors

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="HeapResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="HeapResizableDirectMemory"/>.</para>
        /// </summary>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested initial heap reservation in bytes. Values below <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> use that minimum.</para>
        /// <para>Запрошенная начальная ёмкость в куче в байтах. Для значений меньше <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> используется этот минимум.</para>
        /// </param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory(long minimumReservedCapacity)
        {
            if (minimumReservedCapacity < MinimumCapacity)
            {
                minimumReservedCapacity = MinimumCapacity;
            }
            ReservedCapacity = minimumReservedCapacity;
            UsedCapacity = 0;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="HeapResizableDirectMemory"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="HeapResizableDirectMemory"/>.</para>
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory() : this(MinimumCapacity) { }

        #endregion

        #region ResizableDirectMemoryBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity) => Marshal.FreeHGlobal(pointer);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            if (newReservedCapacity == 0)
            {
                Marshal.FreeHGlobal(Pointer);
                Pointer = IntPtr.Zero;
                return;
            }

            var size = new IntPtr(newReservedCapacity);
            var currentPointer = Pointer;
            var pointer = currentPointer == IntPtr.Zero
                ? Marshal.AllocHGlobal(size)
                : Marshal.ReAllocHGlobal(currentPointer, size);
            if (newReservedCapacity > oldReservedCapacity)
            {
                NativeMemory.Clear((byte*)pointer + oldReservedCapacity, (nuint)(newReservedCapacity - oldReservedCapacity));
            }
            Pointer = pointer;
        }

        #endregion
    }
}
