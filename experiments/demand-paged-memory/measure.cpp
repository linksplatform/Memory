#include "DemandPagedMemory.h"

#include <chrono>
#include <cstdint>
#include <cstring>
#include <iostream>
#include <vector>
#include <fcntl.h>
#include <linux/userfaultfd.h>
#include <sys/ioctl.h>
#include <sys/syscall.h>
#include <unistd.h>

namespace
{
    using Clock = std::chrono::steady_clock;

    template <class Action>
    auto Measure(Action action)
    {
        const auto start = Clock::now();
        action();
        return std::chrono::duration_cast<std::chrono::microseconds>(Clock::now() - start).count();
    }

    void ProbeUserfaultfd(std::span<std::byte> bytes)
    {
        const auto fd = static_cast<int>(syscall(SYS_userfaultfd, O_CLOEXEC | O_NONBLOCK | UFFD_USER_MODE_ONLY));
        if (fd < 0)
        {
            std::cout << "userfaultfd: " << std::strerror(errno) << '\n';
            return;
        }

        uffdio_api api{};
        api.api = UFFD_API;
        if (ioctl(fd, UFFDIO_API, &api) < 0)
        {
            std::cout << "UFFDIO_API: " << std::strerror(errno) << '\n';
        }
        else
        {
            uffdio_register registration{};
            registration.range.start = reinterpret_cast<std::uintptr_t>(bytes.data());
            registration.range.len = bytes.size();
            registration.mode = UFFDIO_REGISTER_MODE_MISSING;
            if (ioctl(fd, UFFDIO_REGISTER, &registration) < 0)
            {
                std::cout << "UFFDIO_REGISTER: " << std::strerror(errno) << '\n';
            }
            else
            {
                const auto canZero = registration.ioctls & (1ULL << _UFFDIO_ZEROPAGE);
                std::cout << "userfaultfd: missing-mode registration succeeded, zero-page ioctl "
                          << (canZero ? "available" : "unavailable") << '\n';
            }
        }
        close(fd);
    }
}

int main()
{
    constexpr std::size_t pages = 1024;
    constexpr std::size_t stride = 8;
    const auto systemPageSize = sysconf(_SC_PAGESIZE);
    if (systemPageSize <= 0 || systemPageSize > 65536)
    {
        std::cerr << "Unsupported system page size for this experiment\n";
        return 1;
    }
    const auto pageSize = static_cast<std::size_t>(systemPageSize);

    Platform::Memory::DemandPagedMemory memory{pages * pageSize};
    auto bytes = memory.Bytes(0, memory.Capacity());
    ProbeUserfaultfd(bytes);
    std::vector<unsigned char> resident(pages);
    const auto countResident = [&]
    {
        if (mincore(bytes.data(), bytes.size(), resident.data()) != 0)
        {
            throw std::system_error(errno, std::generic_category(), "mincore");
        }
        std::size_t count = 0;
        for (const auto status : resident)
        {
            count += status & 1;
        }
        return count;
    };

    volatile std::byte* access = bytes.data();
    const auto writeSamplePages = [&]
    {
        for (std::size_t page = 0; page < pages; page += stride)
        {
            access[page * pageSize] = std::byte{42};
        }
    };

    const auto before = countResident();
    const auto first = Measure(writeSamplePages);
    const auto after = countResident();
    const auto repeat = Measure(writeSamplePages);
    std::cout << "Page size: " << pageSize << " bytes\n"
              << "Reserved pages: " << pages << ", written pages: " << pages / stride << '\n'
              << "Resident pages before/after: " << before << '/' << after << '\n'
              << "First/repeat writes: " << first << '/' << repeat << " us\n";
}
