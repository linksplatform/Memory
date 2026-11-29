// C++ probes for issue linksplatform/Memory#94. Build with run.sh (g++ -fsanitize=address,undefined).
#include "stubs.h"
#include "IMemory.h"
#include "IArrayMemory.h"
#include "IDirectMemory.h"
#include "IResizableDirectMemory.h"
#include "ResizableDirectMemoryBase.h"
#include "HeapResizableDirectMemory.h"
#include "FileArrayMemory.h"
#include <cstring>
#include <string>
using namespace Platform::Memory;

static std::byte LastByteByCopy(HeapResizableDirectMemory copy) // same as GetLastByteByCopy in the C++ tests
{
    return *((std::byte*)copy.Pointer() + copy.ReservedCapacity() - 1);
}

int main(int argc, char** argv)
{
    std::string which = argc > 1 ? argv[1] : "";
    if (which == "fileArray")
    {
        auto path = std::filesystem::temp_directory_path() / "issue94-filearray.bin";
        { std::ofstream f(path, std::ios::binary); long long z[4] = {0, 0, 0, 0}; f.write((char*)z, sizeof z); }
        {
            FileArrayMemory<long long> mem(path);
            std::cout << "Size() of 4 x int64 file = " << mem.Size() << " (elements expected: 4)\n";
            mem[2] = 7;
        } // fstream flushed and closed
        std::ifstream f(path, std::ios::binary); long long r[4]; f.read((char*)r, sizeof r);
        std::cout << "after mem[2] = 7 file holds: " << r[0] << ' ' << r[1] << ' ' << r[2] << ' ' << r[3] << " (expected 0 0 7 0)\n";
        std::filesystem::remove(path);
    }
    else if (which == "shrink")
    {
        HeapResizableDirectMemory mem;
        std::cout << "shrinking ReservedCapacity from " << mem.ReservedCapacity() << " to 1024\n";
        mem.ReservedCapacity(1024); // #93: ZeroBlock(pointer + old, new - old) with size_t underflow
        std::cout << "survived\n";
    }
    else
    {
        HeapResizableDirectMemory mem;
        mem.UsedCapacity(16); // any non-empty memory, as the C++ test after ReservedCapacity(x * 2) would use
        std::cout << "copying a HeapResizableDirectMemory with UsedCapacity 16 (copy constructor)\n";
        std::cout << "last byte by copy = " << (int)LastByteByCopy(mem) << '\n';
    }
}
