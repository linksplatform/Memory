using System.Runtime.CompilerServices;

namespace Platform.Memory
{
    /// <summary>
    /// <para>Represents a memory block.</para>
    /// <para>Представляет блок памяти.</para>
    /// </summary>
    public interface IMemory
    {
        /// <summary>
        /// <para>Gets the size of this memory block, in the units specified by the implementation.</para>
        /// <para>Возвращает размер блока памяти в единицах, определённых реализацией.</para>
        /// </summary>
        long Size
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get;
        }
    }
}