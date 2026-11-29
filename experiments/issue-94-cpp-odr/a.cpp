// Mimics cpp/Platform.Memory/Platform.Memory.h, which includes the .cpp file into every translation unit.
#include "memory_mapped_file.hpp"
#include "memory_mapped_file.cpp"
int a() { return (int)memory_mapped_file::mmf_granularity(); }
