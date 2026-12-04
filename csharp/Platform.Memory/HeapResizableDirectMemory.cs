using System;
using System.Numerics;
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
        private readonly bool _zeroInitialize;
        private readonly nuint _alignment;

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
        /// <exception cref="CapacityOverflowException"><para>The reservation exceeds the native heap size limit.</para><para>Ёмкость превышает предел размера нативной кучи.</para></exception>
        /// <exception cref="AllocationException"><para>The heap allocation failed.</para><para>Не удалось выделить память в куче.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory(long minimumReservedCapacity) : this(minimumReservedCapacity, zeroInitialize: true) { }

        /// <summary>
        /// <para>Initializes a heap memory block with the requested zero-initialization behavior.</para>
        /// <para>Инициализирует блок памяти в куче с указанным режимом заполнения нулями.</para>
        /// </summary>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested initial heap reservation in bytes. Values below <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> use that minimum.</para>
        /// <para>Запрошенная начальная ёмкость в куче в байтах. Для значений меньше <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> используется этот минимум.</para>
        /// </param>
        /// <param name="zeroInitialize">
        /// <para><see langword="true"/> clears the initial reservation and newly reserved bytes on growth. With <see langword="false"/>, those bytes may contain stale or uninitialized data. Write every byte before reading or exposing it.</para>
        /// <para><see langword="true"/> заполняет нулями исходную область и новые байты при увеличении ёмкости. При <see langword="false"/> эти байты могут содержать старые или неинициализированные данные. Запишите каждый байт перед чтением или передачей данных.</para>
        /// </param>
        /// <exception cref="CapacityOverflowException"><para>The reservation exceeds the native heap size limit.</para><para>Ёмкость превышает предел размера нативной кучи.</para></exception>
        /// <exception cref="AllocationException"><para>The heap allocation failed.</para><para>Не удалось выделить память в куче.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory(long minimumReservedCapacity, bool zeroInitialize)
            : this(minimumReservedCapacity, zeroInitialize, alignment: 0) { }

        /// <summary>
        /// <para>Initializes a heap memory block with configurable zero-initialization and alignment.</para>
        /// <para>Инициализирует блок памяти в куче с заданным режимом заполнения нулями и выравниванием.</para>
        /// </summary>
        /// <param name="minimumReservedCapacity">
        /// <para>The requested initial heap reservation in bytes. Values below <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> use that minimum.</para>
        /// <para>Запрошенная начальная ёмкость в куче в байтах. Для значений меньше <see cref="ResizableDirectMemoryBase.MinimumCapacity"/> используется этот минимум.</para>
        /// </param>
        /// <param name="zeroInitialize">
        /// <para><see langword="true"/> clears the initial reservation and newly reserved bytes on growth. With <see langword="false"/>, write every new byte before reading or exposing it.</para>
        /// <para><see langword="true"/> заполняет нулями исходную область и новые байты при увеличении ёмкости. При <see langword="false"/> запишите каждый новый байт перед чтением или передачей данных.</para>
        /// </param>
        /// <param name="alignment">
        /// <para>A power-of-two alignment in bytes for every allocation, or zero to use the native allocator's default alignment.</para>
        /// <para>Выравнивание в байтах для каждого выделения памяти, заданное степенью двойки, или ноль для стандартного выравнивания.</para>
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <para><paramref name="alignment"/> is nonzero and is not a power of two.</para>
        /// <para><paramref name="alignment"/> не равно нулю и не является степенью двойки.</para>
        /// </exception>
        /// <exception cref="CapacityOverflowException"><para>The reservation exceeds the native heap size limit.</para><para>Ёмкость превышает предел размера нативной кучи.</para></exception>
        /// <exception cref="AllocationException"><para>The heap allocation failed.</para><para>Не удалось выделить память в куче.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory(long minimumReservedCapacity, bool zeroInitialize, nuint alignment)
        {
            if (alignment != 0 && !BitOperations.IsPow2(alignment))
            {
                throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Alignment must be zero or a power of two.");
            }
            _zeroInitialize = zeroInitialize;
            _alignment = alignment;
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
        /// <exception cref="AllocationException"><para>The heap allocation failed.</para><para>Не удалось выделить память в куче.</para></exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public HeapResizableDirectMemory() : this(MinimumCapacity) { }

        #endregion

        #region ResizableDirectMemoryBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void DisposePointer(IntPtr pointer, long usedCapacity) => Free((void*)pointer);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
        {
            var currentPointer = (void*)Pointer;
            if (newReservedCapacity == 0)
            {
                Free(currentPointer);
                Pointer = IntPtr.Zero;
                return;
            }

            if (IntPtr.Size == 4 && newReservedCapacity > int.MaxValue)
            {
                throw new CapacityOverflowException(nameof(newReservedCapacity), newReservedCapacity);
            }

            var size = (nuint)new IntPtr(newReservedCapacity);
            // NativeMemory throws on allocation failure, leaving the old block intact.
            void* pointer;
            if (_alignment == 0)
            {
                if (currentPointer == null)
                {
                    Pointer = (IntPtr)(_zeroInitialize ? NativeMemory.AllocZeroed(size) : NativeMemory.Alloc(size));
                    return;
                }
                pointer = NativeMemory.Realloc(currentPointer, size);
            }
            else
            {
                pointer = currentPointer == null
                    ? NativeMemory.AlignedAlloc(size, _alignment)
                    : NativeMemory.AlignedRealloc(currentPointer, size, _alignment);
            }
            if (_zeroInitialize && newReservedCapacity > oldReservedCapacity)
            {
                NativeMemory.Clear((byte*)pointer + oldReservedCapacity, (nuint)(newReservedCapacity - oldReservedCapacity));
            }
            Pointer = (IntPtr)pointer;
        }

        #endregion

        private void Free(void* pointer)
        {
            if (_alignment == 0)
            {
                NativeMemory.Free(pointer);
            }
            else
            {
                NativeMemory.AlignedFree(pointer);
            }
        }
    }
}
