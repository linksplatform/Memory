cmake_minimum_required(VERSION 3.13)
project(PlatformMemoryPackageTest LANGUAGES CXX)

find_package(Platform.Memory CONFIG REQUIRED)
add_executable(heap_memory heap_memory.cpp)
target_compile_features(heap_memory PRIVATE cxx_std_20)
target_link_libraries(heap_memory PRIVATE Platform.Memory::Platform.Memory)
