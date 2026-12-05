#pragma once

#include "FileMapping.h"

#ifdef _WIN32
#include <winioctl.h>
#endif

namespace Platform::Memory
{
    class WindowsSparseFile
    {
    public:
        // Unsupported file systems use ordinary zero-filled file growth.
        static bool TryEnable(NativeFileHandle file) noexcept
        {
#ifdef _WIN32
            DWORD returned = 0;
            return ::DeviceIoControl(file, FSCTL_SET_SPARSE, nullptr, 0, nullptr, 0, &returned, nullptr) != 0;
#else
            (void)file;
            return false;
#endif
        }
    };
}
