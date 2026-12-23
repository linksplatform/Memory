// Reproducer from https://github.com/linksplatform/Memory/issues/92:
// one 4 KiB heap page, one byte written, object destroyed at scope exit.
#include <HeapResizableDirectMemory.h>

int main()
{
    Platform::Memory::HeapResizableDirectMemory memory{4096};
    memory.UsedCapacity(1);
    *static_cast<std::byte*>(memory.Pointer()) = std::byte{42};
}
