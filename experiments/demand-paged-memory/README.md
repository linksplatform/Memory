<!-- markdownlint-disable-next-line MD043 -->
# Measure first access to anonymous memory on Linux

From the repository root, use a C++20 compiler and Linux headers that
provide `UFFD_USER_MODE_ONLY`.

```sh
probe_dir=$(mktemp -d)
c++ -std=c++20 -O2 -Wall -Wextra -Werror -Icpp/Platform.Memory \
  experiments/demand-paged-memory/measure.cpp -o "$probe_dir/measure"
(ulimit -v 262144; "$probe_dir/measure")
rm -r "$probe_dir"
```

The experiment reserves 1,024 pages, writes one byte on every eighth page,
then repeats the same writes. It reports page residency before and after the
first pass and the elapsed time for each pass. Times vary with the system.
It also tests whether a user-mode `userfaultfd` can register the untouched
range and supports `UFFDIO_ZEROPAGE`. The descriptor is closed before any
bytes are accessed, so the writes use the kernel's ordinary demand paging.
Both registration and the zero-page capability check succeeded on the
development runner. A second Linux environment returned
`Operation not permitted` for `userfaultfd` and still reported 0 then 128
resident pages. The library itself requires only the ordinary mapping.
