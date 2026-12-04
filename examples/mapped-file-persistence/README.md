<!-- markdownlint-disable-next-line MD043 -->
# C# mapped-file persistence

From the repository root, run the example with the .NET SDK pinned in `global.json`.

```sh
dotnet run --project examples/mapped-file-persistence --configuration Release
```

The example writes three integers to a file in a temporary directory.
`GrowFrom` records the initialized byte count. Disposing the writable mapping
flushes the data and truncates the file to that length. The example then
reopens the file read-only, verifies its byte count and all three values, and
cleans up.
