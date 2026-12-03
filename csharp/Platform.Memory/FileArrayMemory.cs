using System;
using System.IO;
using System.Runtime.CompilerServices;
using Platform.Disposables;
using Platform.Unsafe;
using Platform.IO;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block with access via indexer and stored as file on disk.</para>
    /// <para>Представляет блок памяти с доступом через индексатор и хранящийся в виде файла на диске.</para>
    /// </summary>
    /// <typeparam name="TElement"><para>Element type.</para><para>Тип элемента.</para></typeparam>
    public class FileArrayMemory<TElement> : DisposableBase, IArrayMemory<TElement> //-V3073
        where TElement : struct
    {
        #region Fields
        private readonly FileStream _file;

        #endregion

        #region Properties

        /// <inheritdoc/>
        /// <include file='bin\Release\netstandard2.0\Platform.Memory.xml' path='doc/members/member[@name="P:Platform.Memory.IMemory.Size"]/*'/>
        public long Size
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _file.Length;
        }

        /// <inheritdoc/>
        public long Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Size / Structure<TElement>.Size;
        }

        /// <inheritdoc/>
        /// <include file='bin\Release\netstandard2.0\Platform.Memory.xml' path='doc/members/member[@name="P:Platform.Memory.IArrayMemory`1.Item(System.Int64)"]/*'/>
        /// <remarks><para>Writing at or beyond <see cref="Length"/> extends the file.</para><para>Запись по индексу, равному или превышающему <see cref="Length"/>, увеличивает размер файла.</para></remarks>
        public TElement this[long index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
                var elementSize = Structure<TElement>.Size;
                _file.Seek(index * elementSize, SeekOrigin.Begin);
                var buffer = new byte[elementSize];
                if (_file.ReadAtLeast(buffer, elementSize, throwOnEndOfStream: false) < elementSize)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }
                return buffer.ToStructure<TElement>();
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                var elementSize = Structure<TElement>.Size;
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, long.MaxValue / elementSize);
                _file.Seek(index * elementSize, SeekOrigin.Begin);
                _file.Write(value);
            }
        }

        #endregion

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"File stored memory block at '{_file.Name}' path.";
        }

        #endregion

        #region Contructors

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileArrayMemory{TElement}"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileArrayMemory{TElement}"/>.</para>
        /// </summary>
        /// <param name="file"><para>File stream.</para><para>Файловый поток.</para></param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileArrayMemory(FileStream file) => _file = file;

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileArrayMemory{TElement}"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileArrayMemory{TElement}"/>.</para>
        /// </summary>
        /// <param name="path"><para>An path to file.</para><para>Путь к файлу.</para></param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FileArrayMemory(string path) : this(File.Open(path, FileMode.OpenOrCreate)) { }

        #endregion

        #region DisposableBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            if (!wasDisposed)
            {
                _file.DisposeIfPossible();
            }
        }

        #endregion
    }
}
