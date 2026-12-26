cmake_minimum_required(VERSION 4.5)

set(LINKS_PLATFORM_TESTS OFF CACHE BOOL "Whether to compile tests")
set(LINKS_PLATFORM_EXTRA_FLAGS "" CACHE STRING "Extra compiler flags")
if(LINKS_PLATFORM_TESTS)
    set(CMAKE_COMPILE_WARNING_AS_ERROR ON)
endif()

project(Platform.Memory CXX)
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin)

find_package(mio REQUIRED)
find_package(Microsoft.GSL REQUIRED)
find_package(Threads REQUIRED)

add_library(${PROJECT_NAME}.Library INTERFACE)
target_include_directories(${PROJECT_NAME}.Library INTERFACE ${PROJECT_NAME})
target_compile_features(${PROJECT_NAME}.Library INTERFACE cxx_std_23)
target_link_libraries(${PROJECT_NAME}.Library INTERFACE Microsoft.GSL::GSL)
target_link_libraries(${PROJECT_NAME}.Library INTERFACE mio::mio)
target_link_libraries(${PROJECT_NAME}.Library INTERFACE Threads::Threads)

if(LINKS_PLATFORM_TESTS)
    find_package(GTest REQUIRED)
    enable_testing()
    add_subdirectory(${PROJECT_NAME}.Tests/FileArrayMemory)

    add_executable(${PROJECT_NAME}.Tests
        ${PROJECT_NAME}.Tests/AllTests.cpp
        ${PROJECT_NAME}.Tests/HeaderLinkageTests.cpp
        ${PROJECT_NAME}.Tests/TranslationParityTests.cpp)
    set_target_properties(${PROJECT_NAME}.Tests PROPERTIES CXX_STANDARD 23 UNITY_BUILD OFF)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE GTest::gtest)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE GTest::gtest_main)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE ${PROJECT_NAME}.Library)
    add_test(NAME ${PROJECT_NAME}.Tests COMMAND ${PROJECT_NAME}.Tests)
    set_tests_properties(${PROJECT_NAME}.Tests PROPERTIES TIMEOUT 30)

    add_executable(TypedMemoryExample ../examples/cpp-typed-memory/main.cpp)
    target_link_libraries(TypedMemoryExample PRIVATE ${PROJECT_NAME}.Library)
    add_test(NAME TypedMemoryExample COMMAND TypedMemoryExample)
    set_tests_properties(TypedMemoryExample PROPERTIES TIMEOUT 10)

    add_executable(MappedFileFixture ../examples/mapped-file-interop/fixture.cpp)
    set_target_properties(MappedFileFixture PROPERTIES CXX_STANDARD 23)
    target_link_libraries(MappedFileFixture PRIVATE ${PROJECT_NAME}.Library)
endif()
