#include "memory_mapped_file.hpp"
#include "memory_mapped_file.cpp"
int a();
int main() { return a() == (int)memory_mapped_file::mmf_granularity() ? 0 : 1; }
