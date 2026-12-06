cmake_minimum_required(VERSION 3.13)

set(LINKS_PLATFORM_TESTS OFF CACHE BOOL "Whether to compile tests")
set(LINKS_PLATFORM_EXTRA_FLAGS "" CACHE STRING "Extra compiler flags")

project(Platform.Memory CXX)
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin)

find_package(GTest)
find_package(mio)
find_package(Platform.Collections)

add_library(${PROJECT_NAME}.Library INTERFACE)
target_include_directories(${PROJECT_NAME}.Library INTERFACE ${PROJECT_NAME})
target_link_libraries(${PROJECT_NAME}.Library INTERFACE Platform.Collections::Platform.Collections)
target_link_libraries(${PROJECT_NAME}.Library INTERFACE mio::mio)

if(${LINKS_PLATFORM_TESTS})
    add_executable(${PROJECT_NAME}.Tests ${PROJECT_NAME}.Tests/AllTests.cpp)
    set_target_properties(${PROJECT_NAME}.Tests PROPERTIES CXX_STANDARD 20)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE GTest::gtest)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE GTest::gtest_main)
    target_link_libraries(${PROJECT_NAME}.Tests PRIVATE ${PROJECT_NAME}.Library)

    if(CMAKE_SYSTEM_NAME STREQUAL "Linux" AND CMAKE_CXX_COMPILER_ID MATCHES "^(Clang|GNU)$")
        target_compile_definitions(${PROJECT_NAME}.Tests PRIVATE PLATFORM_MEMORY_TEST_WRAP_REALLOC)
        target_link_options(${PROJECT_NAME}.Tests PRIVATE "LINKER:--wrap=realloc")
    endif()

    add_executable(MappedFileFixture ../examples/mapped-file-interop/fixture.cpp)
    set_target_properties(MappedFileFixture PROPERTIES CXX_STANDARD 20)
    target_link_libraries(MappedFileFixture PRIVATE ${PROJECT_NAME}.Library)
endif()
