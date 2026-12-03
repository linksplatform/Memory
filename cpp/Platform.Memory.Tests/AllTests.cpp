#include <gtest/gtest.h>
#include <Platform.Memory.h>
#include "HeapResizableDirectMemoryTests.cpp"

namespace Platform::Memory::Tests
{
    const std::size_t* PageSizeFromOtherTranslationUnit()
    {
        return &Internal::PageSize;
    }
}
