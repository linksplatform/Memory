using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Platform.Disposables;
using Platform.Unsafe;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block with access via indexer and stored as file on disk.</para>
    /// <para>Представляет блок памяти с доступом через индексатор и хранящийся в виде файла на диске.</para>
    /// </summary>
    /// <typeparam name="TElement"><para>A value type containing no managed references.</para><para>Тип значения без управляемых ссылок.</para></typeparam>
    /// <remarks>
    /// <para>Reads and writes to disjoint ranges can run concurrently. Writes that extend the file are serialized within this instance. Callers must synchronize accesses to overlapping ranges if any access is a write.</para>
    /// <para>Чтение и запись непересекающихся диапазонов могут выполняться одновременно. Операции записи, увеличивающие размер файла, выполняются последовательно в пределах экземпляра. Доступ к пересекающимся диапазонам необходимо синхронизировать, если хотя бы одна операция выполняет запись.</para>
    /// </remarks>
    public class FileArrayMemory<TElement> : DisposableBase, IArrayMemory<TElement> //-V3073
        where TElement : struct
    {
        #region Fields
        private readonly SafeFileHandle _fileHandle;
        private readonly FileStream? _fileStream;
        private readonly string _path;
        private readonly object _growthLock = new();

        #endregion

        #region Properties

        /// <summary>
        /// <para>Gets the current file length in bytes.</para>
        /// <para>Возвращает текущую длину файла в байтах.</para>
        /// </summary>
        public long Size
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => RandomAccess.GetLength(_fileHandle);
        }

        /// <inheritdoc/>
        public long Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Size / Structure<TElement>.Size;
        }

        /// <inheritdoc/>
        /// <remarks><para>Writing at or beyond <see cref="Length"/> extends the file.</para><para>Запись по индексу, равному или превышающему <see cref="Length"/>, увеличивает размер файла.</para></remarks>
        public TElement this[long index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                TElement value = default;
                Read(index, MemoryMarshal.CreateSpan(ref value, 1));
                return value;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => Write(index, MemoryMarshal.CreateReadOnlySpan(in value, 1));
        }

        #endregion

        #region DisposableBase Properties

        /// <inheritdoc/>
        protected override string ObjectName
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => $"File stored memory block at '{_path}' path.";
        }

        #endregion

        #region Constructors

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileArrayMemory{TElement}"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileArrayMemory{TElement}"/>.</para>
        /// </summary>
        /// <param name="file">
        /// <para>The seekable file stream to take ownership of. Use this memory block for I/O after construction.</para>
        /// <para>Файловый поток с поддержкой поиска, передаваемый во владение блоку памяти. После создания используйте блок памяти для ввода-вывода.</para>
        /// </param>
        public FileArrayMemory(FileStream file)
        {
            ArgumentNullException.ThrowIfNull(file);
            _path = file.Name;
            _fileHandle = file.SafeFileHandle;
            _fileStream = file;
        }

        /// <summary>
        /// <para>Initializes a new instance of the <see cref="FileArrayMemory{TElement}"/> class.</para>
        /// <para>Инициализирует новый экземпляр класса <see cref="FileArrayMemory{TElement}"/>.</para>
        /// </summary>
        /// <param name="path"><para>The path of the file to open or create.</para><para>Путь к открываемому или создаваемому файлу.</para></param>
        public FileArrayMemory(string path)
        {
            _path = Path.GetFullPath(path);
            _fileHandle = File.OpenHandle(_path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, FileOptions.RandomAccess);
        }

        #endregion

        #region Methods

        /// <summary>
        /// <para>Reads consecutive elements into <paramref name="destination"/>.</para>
        /// <para>Считывает последовательные элементы в <paramref name="destination"/>.</para>
        /// </summary>
        /// <param name="index"><para>The starting element index. An empty span can start at <see cref="Length"/>.</para><para>Индекс первого элемента. Для пустого диапазона допустим индекс <see cref="Length"/>.</para></param>
        /// <param name="destination"><para>The span to fill.</para><para>Диапазон для заполнения.</para></param>
        /// <exception cref="ArgumentOutOfRangeException"><para>The requested range is outside the file's complete elements.</para><para>Запрошенный диапазон выходит за пределы полных элементов файла.</para></exception>
        public void Read(long index, Span<TElement> destination)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Length - destination.Length);
            if (!destination.IsEmpty && _fileStream is { CanRead: false })
            {
                throw new NotSupportedException("The file stream does not support reading.");
            }

            var elementSize = Structure<TElement>.Size;
            var offset = index * elementSize;
            while (!destination.IsEmpty)
            {
                var count = Math.Min(destination.Length, int.MaxValue / elementSize);
                var bytes = MemoryMarshal.AsBytes(destination[..count]);
                while (!bytes.IsEmpty)
                {
                    var bytesRead = RandomAccess.Read(_fileHandle, bytes, offset);
                    if (bytesRead == 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }
                    bytes = bytes[bytesRead..];
                    offset += bytesRead;
                }
                destination = destination[count..];
            }
        }

        /// <summary>
        /// <para>Writes consecutive elements from <paramref name="source"/>, extending the file if needed.</para>
        /// <para>Записывает последовательные элементы из <paramref name="source"/>, при необходимости увеличивая размер файла.</para>
        /// </summary>
        /// <param name="index"><para>The starting element index.</para><para>Индекс первого элемента.</para></param>
        /// <param name="source"><para>The elements to write. An empty span leaves the file unchanged.</para><para>Элементы для записи. Пустой диапазон оставляет файл без изменений.</para></param>
        /// <exception cref="ArgumentOutOfRangeException"><para>The index is negative or the byte range exceeds <see cref="long.MaxValue"/>.</para><para>Индекс отрицателен или диапазон байтов превышает <see cref="long.MaxValue"/>.</para></exception>
        public void Write(long index, ReadOnlySpan<TElement> source)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            if (source.IsEmpty)
            {
                return;
            }

            var elementSize = Structure<TElement>.Size;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(index, long.MaxValue / elementSize - source.Length);
            var offset = index * elementSize;
            // This instance never shrinks the file, so an in-bounds write cannot become an extending write.
            var growsFile = offset + (long)source.Length * elementSize > Size;
            if (_fileStream is { CanWrite: false })
            {
                throw new NotSupportedException("The file stream does not support writing.");
            }

            if (growsFile)
            {
                lock (_growthLock)
                {
                    WriteElements(offset, source);
                }
                return;
            }

            WriteElements(offset, source);
        }

        private void WriteElements(long offset, ReadOnlySpan<TElement> source)
        {
            var elementSize = Structure<TElement>.Size;
            while (!source.IsEmpty)
            {
                var count = Math.Min(source.Length, int.MaxValue / elementSize);
                var bytes = MemoryMarshal.AsBytes(source[..count]);
                RandomAccess.Write(_fileHandle, bytes, offset);
                offset += bytes.Length;
                source = source[count..];
            }
        }

        #endregion

        #region DisposableBase Methods

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        protected override void Dispose(bool manual, bool wasDisposed)
        {
            if (!wasDisposed)
            {
                if (_fileStream is not null)
                {
                    _fileStream.Dispose();
                }
                else
                {
                    _fileHandle?.Dispose();
                }
            }
        }

        #endregion
    }
}
