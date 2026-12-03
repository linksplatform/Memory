#pragma once

#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <utility>

namespace Platform::Memory
{
    // Included in IResizableDirectMemory. Pass this class as TBase to enable callbacks without
    // virtual dispatch. The callbacks belong to the instance and are not copied or moved.
    class ResizableDirectMemoryNotifications
    {
    public:
        using PointerChangedCallback = std::function<void(void*, void*)>;
        using CapacityChangedCallback = std::function<void(std::size_t, std::size_t)>;

        // Sets the callback for a changed address after a successful reservation. It receives
        // the old and new addresses. The old address is for comparison only. An empty callback
        // clears the registration.
        void SetPointerChangedCallback(PointerChangedCallback callback)
        {
            _pointerChanged = callback ? std::make_shared<PointerChangedCallback>(std::move(callback)) : nullptr;
        }

        // Sets the callback for a successful change to the reserved capacity. It receives
        // the old and new capacities in bytes, after the pointer callback if both run.
        // An empty callback clears the registration.
        void SetCapacityChangedCallback(CapacityChangedCallback callback)
        {
            _capacityChanged = callback ? std::make_shared<CapacityChangedCallback>(std::move(callback)) : nullptr;
        }

    protected:
        ResizableDirectMemoryNotifications() = default;
        ResizableDirectMemoryNotifications(const ResizableDirectMemoryNotifications&) noexcept {}
        ResizableDirectMemoryNotifications& operator=(const ResizableDirectMemoryNotifications&) noexcept
        {
            return *this;
        }
        ~ResizableDirectMemoryNotifications() = default;

        template <typename TResize>
        void ResizeAndNotify(void* const& pointer, std::size_t oldCapacity, std::size_t newCapacity, TResize resize)
        {
            if (!_pointerChanged && !_capacityChanged)
            {
                resize();
                return;
            }

            // Keep each callback alive through dispatch even if a callback replaces it.
            const auto pointerChanged = _pointerChanged;
            const auto capacityChanged = _capacityChanged;
            const auto oldAddress = pointerChanged ? reinterpret_cast<std::uintptr_t>(pointer) : 0;
            resize();

            if (pointerChanged && oldAddress != reinterpret_cast<std::uintptr_t>(pointer))
            {
                (*pointerChanged)(reinterpret_cast<void*>(oldAddress), pointer);
            }
            if (capacityChanged)
            {
                (*capacityChanged)(oldCapacity, newCapacity);
            }
        }

    private:
        std::shared_ptr<PointerChangedCallback> _pointerChanged;
        std::shared_ptr<CapacityChangedCallback> _capacityChanged;
    };
}
