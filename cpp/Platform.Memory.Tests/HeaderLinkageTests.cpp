#include <Platform.Memory.h>
#include <gtest/gtest.h>

namespace Platform::Memory::Tests
{
    const std::size_t* PageSizeFromOtherTranslationUnit();

    TEST(PlatformMemoryHeaders, SharesPageSizeAcrossTranslationUnits)
    {
        EXPECT_EQ(&Internal::PageSize, PageSizeFromOtherTranslationUnit());
        EXPECT_GT(Internal::PageSize, 0u);
    }
}
