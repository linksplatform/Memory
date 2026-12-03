#include <Platform.Memory.h>

int main()
{
    Platform::Memory::HeapResizableDirectMemory memory{4096};
    memory.UsedCapacity(1);
    *static_cast<std::byte*>(memory.Pointer()) = std::byte{42};
}
