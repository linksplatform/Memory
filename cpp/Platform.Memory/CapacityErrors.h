#pragma once

#include <cstddef>
#include <exception>
#include <new>
#include <stdexcept>
#include <string>
#include <utility>

namespace Platform::Memory
{
    class CapacityOverflowException : public std::length_error
    {
    public:
        using std::length_error::length_error;
    };

    class CapacityBelowUsedException : public std::invalid_argument
    {
    public:
        const std::size_t RequestedCapacity;
        const std::size_t UsedCapacity;

        CapacityBelowUsedException(std::size_t requested, std::size_t used)
            : std::invalid_argument("Reserved capacity cannot be less than used capacity."),
              RequestedCapacity(requested), UsedCapacity(used) {}
    };

    class OverGrowException : public std::invalid_argument
    {
    public:
        const std::size_t ToGrow;
        const std::size_t Available;

        OverGrowException(std::size_t toGrow, std::size_t available)
            : std::invalid_argument("Used capacity cannot exceed reserved capacity."),
              ToGrow(toGrow), Available(available) {}
    };

    // Retains std::bad_alloc compatibility and the original allocation error.
    class AllocationException : public std::bad_alloc
    {
        std::string _message;
    public:
        const std::exception_ptr InnerException;

        explicit AllocationException(std::string message, std::exception_ptr cause = {})
            : _message(std::move(message)), InnerException(std::move(cause)) {}

        const char* what() const noexcept override { return _message.c_str(); }
    };
}
