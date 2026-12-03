#pragma once

namespace Platform::Memory
{
    template<typename T>
    struct PropertySetup
    {
        PropertySetup() = default;
        PropertySetup(const PropertySetup&) = delete;
        PropertySetup(PropertySetup&&) = delete;
        auto&& self() { return reinterpret_cast<T&>(*this); }
    };
}
