# C# mapped-file persistence

From the repository root, run the example with the .NET SDK pinned in `global.json`.

```sh
dotnet run --project examples/mapped-file-persistence --configuration Release
```

The example writes three integers to a file in a temporary directory. It sets
`UsedCapacity` to the initialized byte count and disposes the writable mapping,
which flushes the data and truncates the file to those bytes. It then reopens
the file read-only, verifies the byte count and all three values, and cleans up.
