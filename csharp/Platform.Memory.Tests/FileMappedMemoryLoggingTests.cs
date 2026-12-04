using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Platform.Memory.Tests
{
    public class FileMappedMemoryLoggingTests
    {
        [Fact]
        public void LogsMappedFileLifecycleWithByteCounts()
        {
            var path = Path.GetTempFileName();
            var logger = new RecordingLogger();
            var pageSize = ResizableDirectMemoryBase.MinimumCapacity;
            try
            {
                using (var memory = new FileMappedResizableDirectMemory(path, pageSize, logger))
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

        [Fact]
        public void FailedResizeReportsTheOriginalException()
        {
            var path = Path.GetTempFileName();
            var logger = new RecordingLogger();
            var pageSize = ResizableDirectMemoryBase.MinimumCapacity;
            try
            {
                using var memory = new FileMappedResizableDirectMemory(path, pageSize, logger);
                memory.ReservedCapacity = 0;
                File.Delete(path);
                Directory.CreateDirectory(path);
                logger.Entries.Clear();

                var error = Record.Exception(() => memory.ReservedCapacity = pageSize);

                Assert.NotNull(error);
                Assert.Equal(0, memory.ReservedCapacity);
                var failure = Assert.Single(logger.Entries);
                Assert.Equal("ResizeFailed", failure.Name);
                Assert.Equal(LogLevel.Warning, failure.Level);
                Assert.Same(error, failure.Error);
                Assert.Equal(path, failure.Properties["Path"]);
                Assert.Equal(0L, failure.Properties["PreviousCapacity"]);
                Assert.Equal(pageSize, failure.Properties["Capacity"]);
            }
            finally
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path);
                }
                else
                {
                    File.Delete(path);
                }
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
                Entries.Add(new LogEntry(eventId.Name, logLevel, properties.ToDictionary(p => p.Key, p => p.Value),
                    exception, formatter(state, exception)));
            }
        }
    }
}
