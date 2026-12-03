<!-- markdownlint-disable-next-line MD043 -->
# C# resize rollback probe

Shows the two ways growing a mapped file to `long.MaxValue / 2` fails on
Linux. Regular file systems such as ext4 and overlayfs reject the length.
tmpfs accepts it as a sparse file, and then creating the view fails. In the
second case, `FileMappedResizableDirectMemory` must restore the old length.

```sh
dotnet run -c Release -- /dev/shm
dotnet run -c Release -- /tmp
```

Output on a Linux runner with .NET 11:

<!-- markdownlint-disable MD013 -->
```text
extended: 4611686018427387903
mapping created: 4611686018427387903
failed: IOException: The capacity cannot be greater than the size of the system's logical address space.
before rollback: handle 4611686018427387903, path 4611686018427387903
after rollback: handle 4096, path 4096
```

```text
failed: ArgumentOutOfRangeException: Specified file length was too large for the file system. (Parameter 'value')
before rollback: handle 4096, path 4096
after rollback: handle 4096, path 4096
```
<!-- markdownlint-enable MD013 -->

`FailedGrowthKeepsTheOriginalPointer` and
`FailedMappingAfterGrowthRestoresTheFileLength` cover both cases.
