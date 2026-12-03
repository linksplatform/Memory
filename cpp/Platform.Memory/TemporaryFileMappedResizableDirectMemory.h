namespace Platform::Memory
{
    class TemporaryFileMappedResizableDirectMemory final : public FileMappedResizableDirectMemory
    {
        public: explicit TemporaryFileMappedResizableDirectMemory(std::size_t minimumReservedCapacity)
            : FileMappedResizableDirectMemory(minimumReservedCapacity)
        {
        }

        public: TemporaryFileMappedResizableDirectMemory()
            : TemporaryFileMappedResizableDirectMemory(MinimumCapacity) { }
    };
}
