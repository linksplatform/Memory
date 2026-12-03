cmake_minimum_required(VERSION 3.13)
project(Platform.Memory.FileArrayMemory.Tests LANGUAGES CXX)

enable_testing()
add_executable(FileArrayMemoryTests FileArrayMemoryTests.cpp)
target_compile_features(FileArrayMemoryTests PRIVATE cxx_std_20)
target_include_directories(FileArrayMemoryTests PRIVATE ../../Platform.Memory)

file(MAKE_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/test-data")
add_test(NAME FileArrayMemory COMMAND FileArrayMemoryTests)
set_tests_properties(FileArrayMemory PROPERTIES
    TIMEOUT 30
    WORKING_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/test-data")
