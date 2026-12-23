cmake_minimum_required(VERSION 4.5)
project(Platform.Memory.FileArrayMemory.Tests LANGUAGES CXX)

enable_testing()
add_executable(FileArrayMemoryTests FileArrayMemoryTests.cpp)
set_property(TARGET FileArrayMemoryTests PROPERTY COMPILE_WARNING_AS_ERROR ON)
target_compile_features(FileArrayMemoryTests PRIVATE cxx_std_23)
target_include_directories(FileArrayMemoryTests PRIVATE ../../Platform.Memory)

file(MAKE_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/test-data")
add_test(NAME FileArrayMemory COMMAND FileArrayMemoryTests)
set_tests_properties(FileArrayMemory PROPERTIES
    TIMEOUT 30
    WORKING_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/test-data")
