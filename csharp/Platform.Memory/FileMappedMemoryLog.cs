using System;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Platform.Memory
{
    internal enum SparseFileStatus
    {
        FileSystemManaged,
        VolumeQueryFailed,
        Unsupported,
        AlreadyEnabled,
        Enabled,
        EnableFailed
    }

#pragma warning disable S2333 // LoggerMessage generates the other partial declaration.
    internal sealed partial class FileMappedMemoryLog
#pragma warning restore S2333
    {
        private readonly ILogger _logger;

        private FileMappedMemoryLog(ILogger logger) => _logger = new SafeLogger(logger);

        internal static FileMappedMemoryLog? Create(ILogger logger) =>
            ReferenceEquals(logger, NullLogger.Instance) ? null : new FileMappedMemoryLog(logger);

        [LoggerMessage(1, LogLevel.Trace, "Mapped {Capacity} bytes of {Path}")]
        internal partial void Mapped(string path, long capacity);

        [LoggerMessage(2, LogLevel.Trace, "Unmapped {Capacity} bytes of {Path}")]
        internal partial void Unmapped(string path, long capacity);

        [LoggerMessage(3, LogLevel.Debug, "Resized the reservation of {Path} from {PreviousCapacity} to {Capacity} bytes")]
        internal partial void Resized(string path, long previousCapacity, long capacity);

        [LoggerMessage(4, LogLevel.Debug, "Set the length of {Path} to {Length} bytes when truncating")]
        internal partial void Truncated(string path, long length);

        [LoggerMessage(5, LogLevel.Trace, "Flushing the {Capacity}-byte view of {Path} on release")]
        internal partial void FlushingOnRelease(string path, long capacity);

        [LoggerMessage(6, LogLevel.Trace, "Sparse status for growth of {Path} to {Length} bytes: {SparseStatus}")]
        internal partial void SparseGrowth(string path, long length, SparseFileStatus sparseStatus);

        [LoggerMessage(7, LogLevel.Debug, "Extending {Path} to {Length} bytes through a new mapping because a view is open")]
        internal partial void GrowingThroughMapping(string path, long length);

        [LoggerMessage(8, LogLevel.Warning, "Failed to resize the reservation of {Path} from {PreviousCapacity} to {Capacity} bytes")]
        internal partial void ResizeFailed(string path, long previousCapacity, long capacity, Exception error);

        [LoggerMessage(9, LogLevel.Warning, "An error occurred while releasing the {Capacity}-byte view of {Path}")]
        internal partial void ViewReleaseFailed(string path, long capacity);

        [LoggerMessage(10, LogLevel.Trace, "Flushed {Length} bytes at offset {Offset} of {Path}")]
        internal partial void Flushed(string path, long offset, long length);

        [LoggerMessage(11, LogLevel.Trace, "Synced {Path} to disk")]
        internal partial void Synced(string path);

        [LoggerMessage(12, LogLevel.Trace, "Appended {Length} bytes at offset {Offset} of {Path}")]
        internal partial void Appended(string path, long offset, int length);

        [LoggerMessage(13, LogLevel.Debug, "Changed the length of {Path} to {Length} bytes")]
        internal partial void LengthChanged(string path, long length);

        // Keep resize, rollback, and cleanup running when a logging provider throws.
        private sealed class SafeLogger(ILogger logger) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => logger.BeginScope(state);

            public bool IsEnabled(LogLevel logLevel)
            {
                try
                {
                    return logger.IsEnabled(logLevel);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                try
                {
                    logger.Log(logLevel, eventId, state, exception, formatter);
                }
                catch (Exception)
                {
                    // Storage operations report their own failures.
                }
            }
        }
    }
}
