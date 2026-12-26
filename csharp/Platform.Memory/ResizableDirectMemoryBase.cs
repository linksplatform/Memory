using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Runtime.CompilerServices;
using Platform.Exceptions;
using Platform.Disposables;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Provides a base implementation for the resizable memory block with direct access (via unmanaged pointers).</para>
    /// <para>Предоставляет базовую реализацию для блока памяти c изменяемым размером и прямым доступом (через неуправляемые указатели).</para>
    /// </summary>
    public abstract class ResizableDirectMemoryBase : DisposableBase, IResizableDirectMemory
    {
        #region Constants

        /// <summary>
        /// <para>The system page size in bytes, used as the minimum initial reservation by the built-in implementations.</para>
        /// <para>Размер системной страницы в байтах, который встроенные реализации используют как минимальную начальную ёмкость.</para>
        /// </summary>
        public static readonly long MinimumCapacity = Environment.SystemPageSize;

        #endregion

        #region Fields
        private IntPtr _pointer;
        private long _reservedCapacity;
        private long _usedCapacity;
        private long _growthStep = 1;

        #endregion

        /// <inheritdoc/>
        public event Action<IntPtr, IntPtr>? PointerChanged;

        /// <inheritdoc/>
        public event Action<long, long>? CapacityChanged;

        #region Properties

        /// <inheritdoc/>
        public bool IsReadOnly { get; private set; }

        /// <summary>
        /// <para>Gets the used capacity in bytes. This is the value of <see cref="UsedCapacity"/>.</para>
        /// <para>Возвращает используемую ёмкость в байтах. Она равна значению <see cref="UsedCapacity"/>.</para>
        /// </summary>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public long Size
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Ensure.Always.NotDisposed(this);
                return _usedCapacity;
            }
        }

        /// <inheritdoc/>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Implements the existing IDirectMemory.Pointer property.")]
        public IntPtr Pointer
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Ensure.Always.NotDisposed(this);
                return _pointer;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            protected set
            {
                Ensure.Always.NotDisposed(this);
                _pointer = value;
            }
        }

        /// <inheritdoc/>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public long ReservedCapacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Ensure.Always.NotDisposed(this);
                return _reservedCapacity;
            }
            [Obsolete("Use Reserve(additional) to grow the reservation or ShrinkToFit() to release spare capacity.")]
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => SetReservedCapacity(value);
        }

        /// <summary>
        /// <para>Gets or sets the positive byte increment used when increasing <see cref="ReservedCapacity"/>. The default is one byte.</para>
        /// <para>Возвращает или задаёт положительный шаг в байтах для увеличения <see cref="ReservedCapacity"/>. По умолчанию шаг равен одному байту.</para>
        /// </summary>
        /// <remarks>
        /// <para>Growth adds the smallest whole number of increments to the current reservation that meets the requested capacity. Changing this property affects future growth only.</para>
        /// <para>При увеличении к текущей ёмкости прибавляется минимальное целое число шагов, достаточное для запрошенной ёмкости. Изменение свойства влияет только на последующее увеличение.</para>
        /// </remarks>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        /// <exception cref="ArgumentOutOfRangeException"><para>The assigned value is less than one.</para><para>Заданное значение меньше единицы.</para></exception>
        public long GrowthStep
        {
            get
            {
                Ensure.Always.NotDisposed(this);
                return _growthStep;
            }
            set
            {
                Ensure.Always.NotDisposed(this);
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
                _growthStep = value;
            }
        }

        /// <inheritdoc/>
        /// <exception cref="ObjectDisposedException"><para>The memory block is disposed.</para><para>Блок памяти уже высвобожден.</para></exception>
        public long UsedCapacity
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Ensure.Always.NotDisposed(this);
                return _usedCapacity;
            }
            [Obsolete("Use Resize(size) to change the used capacity or TryGrow(additional) to grow within the reservation.")]
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => SetUsedCapacityWithinReservation(value);
        }

        #endregion

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override bool AllowMultipleDisposeCalls
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => true;
        }

        #endregion

        #region Methods

        /// <inheritdoc/>
        public void Resize(long size) => ChangeUsedCapacity(size, grow: true, nameof(size));

        /// <inheritdoc/>
        public void ShrinkToFit() => SetReservedCapacity(_usedCapacity);

        /// <summary>Sets the byte reservation without growth-step padding. Backend page rounding still applies.</summary>
        public void SetCapacity(long capacity) => ChangeReservation(capacity, exact: true);

        internal void SetReservedCapacity(long value) => ChangeReservation(value);

        internal void SetUsedCapacityWithinReservation(long value) => ChangeUsedCapacity(value, grow: false, nameof(value));

        private void ChangeUsedCapacity(long value, bool grow, string parameterName)
        {
            Ensure.Always.NotDisposed(this);
            if (value == _usedCapacity)
            {
                return;
            }
            if (IsReadOnly)
            {
                throw new NotSupportedException("The memory is read-only.");
            }
            ArgumentOutOfRangeException.ThrowIfNegative(value, parameterName);
            if (value > _reservedCapacity)
            {
                if (!grow)
                {
                    throw new OverGrowException(value - _usedCapacity, _reservedCapacity - _usedCapacity, parameterName, value);
                }
                ChangeReservation(value, value);
                return;
            }
            _usedCapacity = value;
        }

        private void ChangeReservation(long value, long? newUsedCapacity = null, bool exact = false)
        {
            Ensure.Always.NotDisposed(this);
            if (value == _reservedCapacity)
            {
                return;
            }
            if (IsReadOnly)
            {
                throw new NotSupportedException("The memory is read-only.");
            }
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (value < _usedCapacity)
            {
                throw new CapacityBelowUsedException(nameof(value), value, _usedCapacity);
            }
            if (!exact && value > _reservedCapacity)
            {
                var remainder = (value - _reservedCapacity) % _growthStep;
                if (remainder != 0)
                {
                    var padding = _growthStep - remainder;
                    if (value > long.MaxValue - padding)
                    {
                        throw new CapacityOverflowException(nameof(value), value);
                    }
                    value += padding;
                }
            }

            value = AdjustReservedCapacity(_reservedCapacity, value);
            if (value == _reservedCapacity)
            {
                return;
            }

            var pointerChanged = PointerChanged;
            var capacityChanged = CapacityChanged;
            var oldPointer = pointerChanged is null ? IntPtr.Zero : _pointer;
            var oldCapacity = _reservedCapacity;

            try
            {
                try
                {
                    OnReservedCapacityChanged(oldCapacity, value);
                }
                catch (Exception error) when (error is (OutOfMemoryException or IOException) and not AllocationException)
                {
                    throw new AllocationException($"Could not resize memory from {oldCapacity} to {value} bytes.", error);
                }
            }
            catch (Exception resizeError) when (pointerChanged is not null && oldPointer != _pointer)
            {
                // A failed resize can restore the block at another address.
                try
                {
                    pointerChanged(oldPointer, _pointer);
                }
                catch (Exception handlerError)
                {
                    throw new AggregateException(resizeError, handlerError);
                }
                throw;
            }
            _reservedCapacity = value;
            _usedCapacity = newUsedCapacity ?? _usedCapacity;

            if (pointerChanged is not null && oldPointer != _pointer)
            {
                pointerChanged(oldPointer, _pointer);
            }
            capacityChanged?.Invoke(oldCapacity, value);
        }

        private protected void InitializeReadOnlyCapacity(long capacity)
        {
            _usedCapacity = capacity;
            _reservedCapacity = capacity;
            IsReadOnly = true;
        }

        private protected virtual long AdjustReservedCapacity(long oldCapacity, long requestedCapacity) => requestedCapacity;

        /// <summary>
        /// <para>Resizes the underlying storage before the new <see cref="ReservedCapacity"/> value is stored.</para>
        /// <para>Изменяет размер хранилища перед сохранением нового значения <see cref="ReservedCapacity"/>.</para>
        /// </summary>
        /// <remarks>
        /// <para>If this method throws, <see cref="ReservedCapacity"/> keeps its old value. Implementations should leave <see cref="Pointer"/> and the storage usable at the old capacity. If the pointer still changes, <see cref="PointerChanged"/> reports it before the exception propagates.</para>
        /// <para>Если метод выбрасывает исключение, <see cref="ReservedCapacity"/> сохраняет прежнее значение. Реализации должны оставлять <see cref="Pointer"/> и хранилище пригодными для использования с прежней ёмкостью. Если указатель всё же изменился, <see cref="PointerChanged"/> сообщает об этом до распространения исключения.</para>
        /// <para>The capacity operations wrap storage failures reported as <see cref="OutOfMemoryException"/> or <see cref="IOException"/> in <see cref="AllocationException"/>.</para>
        /// <para>Операции с ёмкостью оборачивают ошибки хранилища <see cref="OutOfMemoryException"/> и <see cref="IOException"/> в <see cref="AllocationException"/>.</para>
        /// </remarks>
        /// <param name="oldReservedCapacity"><para>The old reserved capacity of the memory block in bytes.</para><para>Старая зарезервированная емкость блока памяти в байтах.</para></param>
        /// <param name="newReservedCapacity"><para>The new reserved capacity of the memory block in bytes.</para><para>Новая зарезервированная емкость блока памяти в байтах.</para></param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected abstract void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity);

        /// <summary>
        /// <para>Executed when it is time to dispose <see cref="Pointer"/>.</para>
        /// <para>Выполняется, когда пришло время высвободить <see cref="Pointer"/>.</para>
        /// </summary>
        /// <param name="pointer"><para>The pointer to a memory block.</para><para>Указатель на блок памяти.</para></param>
        /// <param name="usedCapacity"><para>The used capacity of the memory block in bytes.</para><para>Используемая емкость блока памяти в байтах.</para></param>
        [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Preserves named arguments for callers of this protected method.")]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected abstract void DisposePointer(IntPtr pointer, long usedCapacity);

        #endregion

        #region DisposableBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            if (!wasDisposed)
            {
                var pointer = Interlocked.Exchange(ref _pointer, IntPtr.Zero);
                if (pointer != IntPtr.Zero)
                {
                    DisposePointer(pointer, _usedCapacity);
                }
            }
        }

        #endregion
    }
}
