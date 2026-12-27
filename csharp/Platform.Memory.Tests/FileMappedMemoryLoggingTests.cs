using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

#pragma warning disable CS0618 // Exercise the compatibility setters for explicit capacity changes.

namespace Platform.Memory.Tests
{
    public class FileMappedMemoryLoggingTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LogsMappedFileLifecycleWithByteCounts(bool native)
        {
            var path = Path.GetTempFileName();
            var logger = new RecordingLogger();
            var pageSize = ResizableDirectMemoryBase.MinimumCapacity;
            try
            {
                using (var memory = native
                    ? new FileMappedResizableDirectMemory(path, new NativeMapper(), pageSize, logger)
                    : new FileMappedResizableDirectMemory(path, pageSize, logger))
                {
                    memory.ReservedCapacity = 2 * pageSize;
                    memory.ReservedCapacity = pageSize;
                    memory.UsedCapacity = 1;
                    Marshal.WriteByte(memory.Pointer, 42);
                }

                Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
                Assert.All(logger.Entries, entry => Assert.Equal(path, entry.Properties["Path"]));
                Assert.Contains(logger.Entries, entry => entry.Name == "Mapped" && Equals(entry.Properties["Capacity"], pageSize));
                Assert.Contains(logger.Entries, entry => entry.Name == "Resized"
                    && Equals(entry.Properties["PreviousCapacity"], pageSize)
                    && Equals(entry.Properties["Capacity"], 2 * pageSize));
                Assert.Contains(logger.Entries, entry => entry.Name == "SparseGrowth"
                    && Equals(entry.Properties["Length"], pageSize) && entry.Properties["SparseStatus"] is not null);
                Assert.Contains(logger.Entries, entry => entry.Name == "FlushingOnRelease"
                    && Equals(entry.Properties["Capacity"], 2 * pageSize));
                Assert.Contains(logger.Entries, entry => entry.Name == "Unmapped" && Equals(entry.Properties["Capacity"], 2 * pageSize));
                Assert.Contains(logger.Entries, entry => entry.Name == "Truncated" && Equals(entry.Properties["Length"], pageSize));
                Assert.Contains(logger.Entries, entry => entry.Name == "Truncated" && Equals(entry.Properties["Length"], 1L));
                Assert.Single(logger.Entries, entry => entry.Name == "Synced");
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FileArrayLogsOffsetsAndLengthsInBytes()
        {
            var path = Path.GetTempFileName();
            var logger = new RecordingLogger();
            try
            {
                using var memory = new FileArrayMemory<int>(path, logger);
                memory.SetLength(2);
                memory.Push(7);
                memory.Sync();
                Assert.Contains(logger.Entries, entry => entry.Name == "LengthChanged" && Equals(entry.Properties["Length"], 8L));
                Assert.Contains(logger.Entries, entry => entry.Name == "Appended" && Equals(entry.Properties["Offset"], 8L));
                Assert.Single(logger.Entries, entry => entry.Name == "Synced");
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TemporaryMappingUsesTheLoggerAndHonorsFiltering()
        {
            var logger = new RecordingLogger(LogLevel.Debug);
            using (var memory = new TemporaryFileMappedResizableDirectMemory(ResizableDirectMemoryBase.MinimumCapacity, logger))
            {
                memory.ReservedCapacity *= 2;
            }

            var resize = Assert.Single(logger.Entries, entry => entry.Name == "Resized"
                && Equals(entry.Properties["PreviousCapacity"], ResizableDirectMemoryBase.MinimumCapacity));
            var path = Assert.IsType<string>(resize.Properties["Path"]);
            Assert.Contains(path, resize.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(path));
            Assert.All(logger.Entries, entry => Assert.True(entry.Level >= LogLevel.Debug));
        }

        [Theory(Timeout = 10000)]
        [InlineData(false)]
        [InlineData(true)]
        public async Task LogsWholeViewAndRangeFlushesAndDiskSync(bool native)
        {
            var logger = new RecordingLogger();
            var pageSize = ResizableDirectMemoryBase.MinimumCapacity;
            using var memory = native
                ? new TemporaryFileMappedResizableDirectMemory(new NativeMapper(), pageSize, logger)
                : new TemporaryFileMappedResizableDirectMemory(pageSize, logger);

            memory.Flush();
            memory.Flush(1, 2);
            memory.Flush(pageSize, 0);
            await memory.FlushAsync(TestContext.Current.CancellationToken);
            memory.Sync();

            Assert.Collection(logger.Entries.Where(entry => entry.Name == "Flushed"),
                AssertWholeView,
                entry =>
                {
                    Assert.Equal(1L, entry.Properties["Offset"]);
                    Assert.Equal(2L, entry.Properties["Length"]);
                },
                AssertWholeView,
                AssertWholeView);
            Assert.Single(logger.Entries, entry => entry.Name == "Synced");

            void AssertWholeView(LogEntry entry)
            {
                Assert.Equal(0L, entry.Properties["Offset"]);
                Assert.Equal(pageSize, entry.Properties["Length"]);
            }
        }

        [Fact(Timeout = 10000)]
        public async Task LogsPeriodicFlushes()
        {
            var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var logger = new RecordingLogger
            {
                OnEntry = entry =>
                {
                    if (entry.Name == "Flushed")
                    {
                        flushed.TrySetResult();
                    }
                }
            };
            using var memory = new TemporaryFileMappedResizableDirectMemory(ResizableDirectMemoryBase.MinimumCapacity, logger);
            var cancellationToken = TestContext.Current.CancellationToken;
            var periodicFlush = memory.FlushPeriodicallyAsync(TimeSpan.FromMilliseconds(10), cancellationToken);
            try
            {
                await flushed.Task.WaitAsync(cancellationToken);
            }
            finally
            {
                memory.Dispose();
                await periodicFlush;
            }

            Assert.Contains(logger.Entries, entry => entry.Name == "Flushed");
            Assert.DoesNotContain(logger.Entries, entry => entry.Name == "Synced");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FailedInitialResizeReportsTheOriginalException(bool missingParent)
        {
            var directory = Directory.CreateTempSubdirectory();
            var path = missingParent ? Path.Combine(directory.FullName, "missing", "backing-file") : directory.FullName;
            var logger = new RecordingLogger();
            var pageSize = ResizableDirectMemoryBase.MinimumCapacity;
            try
            {
                var error = Record.Exception(() =>
                {
                    using var memory = new FileMappedResizableDirectMemory(path, pageSize, logger);
                });

                Assert.NotNull(error);
                if (missingParent)
                {
                    Assert.IsAssignableFrom<IOException>(Assert.IsType<AllocationException>(error).InnerException);
                }

                var failure = Assert.Single(logger.Entries);
                Assert.Equal("ResizeFailed", failure.Name);
                Assert.Equal(LogLevel.Warning, failure.Level);
                Assert.Same(error is AllocationException allocation ? allocation.InnerException : error, failure.Error);
                Assert.Equal(path, failure.Properties["Path"]);
                Assert.Equal(0L, failure.Properties["PreviousCapacity"]);
                Assert.Equal(pageSize, failure.Properties["Capacity"]);
            }
            finally
            {
                directory.Delete();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LoggerExceptionsDoNotInterruptMappingOrCleanup(bool throwOnIsEnabled)
        {
            var path = Path.GetTempFileName();
            var failure = throwOnIsEnabled ? LoggerFailure.IsEnabled : LoggerFailure.Log;
            var logger = new RecordingLogger(failure: failure);
            try
            {
                using (var memory = new FileMappedResizableDirectMemory(path, ResizableDirectMemoryBase.MinimumCapacity, logger))
                {
                    memory.ReservedCapacity *= 2;
                    memory.UsedCapacity = 1;
                    Marshal.WriteByte(memory.Pointer, 42);
                }

                Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private sealed record LogEntry(string? Name, LogLevel Level, Dictionary<string, object?> Properties,
            Exception? Error, string Message);

        private enum LoggerFailure
        {
            None,
            IsEnabled,
            Log
        }

        private sealed class RecordingLogger(LogLevel minimumLevel = LogLevel.Trace, LoggerFailure failure = LoggerFailure.None) : ILogger
        {
            internal List<LogEntry> Entries { get; } = new();
            internal Action<LogEntry>? OnEntry { get; init; }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullLogger.Instance.BeginScope(state);

            public bool IsEnabled(LogLevel logLevel)
            {
                if (failure == LoggerFailure.IsEnabled)
                {
                    throw new InvalidOperationException();
                }
                return logLevel >= minimumLevel;
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (failure == LoggerFailure.Log)
                {
                    throw new InvalidOperationException();
                }

                var properties = (IReadOnlyList<KeyValuePair<string, object?>>)state!;
                var entry = new LogEntry(eventId.Name, logLevel, properties.ToDictionary(p => p.Key, p => p.Value),
                    exception, formatter(state, exception));
                Entries.Add(entry);
                OnEntry?.Invoke(entry);
            }
        }
    }
}
