using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Xunit;

namespace Platform.Memory.Tests
{
    public class ResizableDirectMemoryTests
    {
        [Theory]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        public void ResizeGrowsAndShrinkToFitPreservesUsedBytes(string storage)
        {
            var path = storage == "mapped" ? Path.GetTempFileName() : null;
            try
            {
                using ResizableDirectMemoryBase backing = storage switch
                {
                    "heap" => new HeapResizableDirectMemory(),
                    "mapped" => new FileMappedResizableDirectMemory(path!),
                    "temporary" => new TemporaryFileMappedResizableDirectMemory(),
                    _ => throw new ArgumentOutOfRangeException(nameof(storage))
                };
                IResizableDirectMemory memory = backing;
                memory.Resize(3);
                memory.ShrinkToFit();
                Marshal.WriteByte(memory.Pointer, 2, 42);
                backing.GrowthStep = 4;

                var changes = new List<(long Old, long New, long Size)>();
                memory.CapacityChanged += (oldCapacity, newCapacity) =>
                    changes.Add((oldCapacity, newCapacity, memory.Size));

                memory.Resize(8);
                Assert.Equal(8, memory.Size);
                Assert.Equal(11, memory.ReservedCapacity);
                memory.Resize(3);
                Assert.Equal(11, memory.ReservedCapacity);
                memory.ShrinkToFit();
                memory.ShrinkToFit();

                Assert.Equal(3, memory.ReservedCapacity);
                Assert.Equal(new[] { (3L, 11L, 8L), (11L, 3L, 3L) }, changes);
                Assert.Equal(42, Marshal.ReadByte(memory.Pointer, 2));
                if (path is not null)
                {
                    Assert.Equal(3, new FileInfo(path).Length);
                }

                memory.Resize(0);
                memory.ShrinkToFit();
                Assert.Equal(0, memory.ReservedCapacity);
                Assert.Equal(IntPtr.Zero, memory.Pointer);
            }
            finally
            {
                if (path is not null)
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void ResizeFailureKeepsThePreviousSizeAndAllowsRetry()
        {
            using var memory = new TestResizableMemory { FailResize = false };
            memory.Resize(3);
            memory.FailResize = true;

            Assert.Throws<ArgumentOutOfRangeException>("size", () => memory.Resize(-1));
            Assert.Throws<AllocationException>(() => memory.Resize(4));
            Assert.Equal(3, memory.Size);
            Assert.Equal(3, memory.ReservedCapacity);

            memory.GrowthStep = long.MaxValue;
            Assert.Throws<CapacityOverflowException>(() => memory.Resize(4));
            Assert.Equal(3, memory.Size);

            memory.GrowthStep = 1;
            memory.FailResize = false;
            var handlerError = new InvalidOperationException("Simulated handler failure.");
            memory.CapacityChanged += (_, _) => throw handlerError;
            Assert.Same(handlerError, Assert.Throws<InvalidOperationException>(() => memory.Resize(4)));
            Assert.Equal(4, memory.Size);
            Assert.Equal(4, memory.ReservedCapacity);

            memory.Dispose();
            Assert.Throws<ObjectDisposedException>(() => memory.Resize(0));
            Assert.Throws<ObjectDisposedException>(() => memory.ShrinkToFit());
        }

        [Fact]
        public void DefaultOperationsWorkWithAnImplementationOfTheOriginalInterface()
        {
            using IResizableDirectMemory memory = new LegacyResizableMemory();
            memory.Reserve(10);
            memory.Resize(3);
            memory.ShrinkToFit();
            Assert.Equal(3, memory.ReservedCapacity);

            memory.Resize(4);
            Assert.Equal(4, memory.Size);
            Assert.Equal(4, memory.ReservedCapacity);
        }

#pragma warning disable CS0618 // Exercise the compatibility setters and their existing error contracts.
        private sealed class LegacyResizableMemory : IResizableDirectMemory
        {
            private readonly TestResizableMemory _backing = new() { FailResize = false };

            public long ReservedCapacity
            {
                get => _backing.ReservedCapacity;
                set => _backing.ReservedCapacity = value;
            }

            public long UsedCapacity
            {
                get => _backing.UsedCapacity;
                set => _backing.UsedCapacity = value;
            }

            public long Size => _backing.Size;
            public IntPtr Pointer => _backing.Pointer;

            public event Action<IntPtr, IntPtr>? PointerChanged
            {
                add => _backing.PointerChanged += value;
                remove => _backing.PointerChanged -= value;
            }

            public event Action<long, long>? CapacityChanged
            {
                add => _backing.CapacityChanged += value;
                remove => _backing.CapacityChanged -= value;
            }

            public void Dispose() => _backing.Dispose();
        }

        [Fact]
        public void ReserveUsesSpareCapacityAndDefaultsToExactGrowth()
        {
            using var memory = new TestResizableMemory { FailResize = false, ReservedCapacity = 9, UsedCapacity = 3 };
            Assert.Equal(1, memory.GrowthStep);

            memory.Reserve(0);
            memory.Reserve(6);
            Assert.Equal(9, memory.ReservedCapacity);
            Assert.Equal((0L, 9L), memory.LastResize);

            memory.Reserve(7);
            Assert.Equal(10, memory.ReservedCapacity);
            Assert.Equal(3, memory.UsedCapacity);
            Assert.Equal((9L, 10L), memory.LastResize);
        }

        [Theory]
        [InlineData("heap")]
        [InlineData("mapped")]
        [InlineData("temporary")]
        public void GrowthStepRoundsGrowthFromTheCurrentReservation(string storage)
        {
            var path = storage == "mapped" ? Path.GetTempFileName() : null;
            try
            {
                using (ResizableDirectMemoryBase memory = storage switch
                {
                    "heap" => new HeapResizableDirectMemory(),
                    "mapped" => new FileMappedResizableDirectMemory(path!),
                    "temporary" => new TemporaryFileMappedResizableDirectMemory(),
                    _ => throw new ArgumentOutOfRangeException(nameof(storage))
                })
                {
                    var initial = memory.ReservedCapacity;
                    memory.GrowthStep = 4;
                    Assert.Equal(initial, memory.ReservedCapacity);
                    memory.UsedCapacity = 3;
                    memory.ReservedCapacity = 9;
                    Assert.Equal(9, memory.ReservedCapacity);
                    Marshal.WriteByte(memory.Pointer, 2, 42);

                    IResizableDirectMemory resizable = memory;
                    var changes = new List<(long Old, long New)>();
                    resizable.CapacityChanged += (oldCapacity, newCapacity) => changes.Add((oldCapacity, newCapacity));
                    resizable.Reserve(6);
                    resizable.Reserve(15);
                    Assert.Equal(21, memory.ReservedCapacity);
                    Assert.Equal((9L, 21L), Assert.Single(changes));
                    memory.ReservedCapacity = 25;
                    Assert.Equal(25, memory.ReservedCapacity);
                    memory.ReservedCapacity = 26;
                    Assert.Equal(29, memory.ReservedCapacity);
                    Assert.Equal(3, memory.UsedCapacity);
                    Assert.Equal(42, Marshal.ReadByte(memory.Pointer, 2));
                    if (path is not null)
                    {
                        Assert.Equal(29, new FileInfo(path).Length);
                    }
                }

                if (path is not null)
                {
                    Assert.Equal(new byte[] { 0, 0, 42 }, File.ReadAllBytes(path));
                }
            }
            finally
            {
                if (path is not null)
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void InvalidGrowthRequestsDoNotResize()
        {
            using var memory = new TestResizableMemory
            {
                FailResize = false,
                ReservedCapacity = 9,
                UsedCapacity = 3,
                GrowthStep = long.MaxValue
            };

            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GrowthStep = 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.GrowthStep = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Reserve(-1));
            Assert.Throws<CapacityOverflowException>("additional", () => memory.Reserve(long.MaxValue));
            Assert.Throws<CapacityOverflowException>("value", () => memory.Reserve(7));

            Assert.Equal(long.MaxValue, memory.GrowthStep);
            Assert.Equal(9, memory.ReservedCapacity);
            Assert.Equal(3, memory.UsedCapacity);
            Assert.Equal((0L, 9L), memory.LastResize);
        }

        [Fact]
        public void TryGrowUsesOnlyTheExistingReservation()
        {
            using var memory = new TestResizableMemory { FailResize = false, ReservedCapacity = 9, UsedCapacity = 3 };
            memory.CapacityChanged += (_, _) => Assert.Fail("TryGrow should use the existing reservation.");

            Assert.True(memory.TryGrow(0));
            Assert.False(memory.TryGrow(long.MaxValue));
            Assert.Equal(3, memory.UsedCapacity);
            Assert.True(memory.TryGrow(6));
            Assert.Equal(9, memory.UsedCapacity);
            Assert.False(memory.TryGrow(1));
            Assert.Equal(9, memory.UsedCapacity);
            Assert.Equal((0L, 9L), memory.LastResize);
            Assert.Throws<ArgumentOutOfRangeException>("additional", () => memory.TryGrow(-1));
            Assert.Throws<ArgumentNullException>("memory", () => ResizableDirectMemoryExtensions.TryGrow(null!, 1));
            memory.Dispose();
            Assert.Throws<ObjectDisposedException>(() => memory.TryGrow(0));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReservationNotificationsReportCommittedChanges(bool useFileMapping)
        {
            using IResizableDirectMemory memory = useFileMapping
                ? new TemporaryFileMappedResizableDirectMemory()
                : new HeapResizableDirectMemory();
            var originalPointer = memory.Pointer;
            var originalCapacity = memory.ReservedCapacity;
            var pointers = new List<(IntPtr Old, IntPtr New)>();
            var capacities = new List<(long Old, long New)>();
            Action<IntPtr, IntPtr> pointerChanged = (oldPointer, newPointer) =>
            {
                Assert.Equal(memory.Pointer, newPointer);
                Assert.Equal(pointers.Count, capacities.Count);
                Assert.Equal(pointers.Count == 0 ? 0 : originalCapacity, memory.ReservedCapacity);
                pointers.Add((oldPointer, newPointer));
            };
            memory.PointerChanged += pointerChanged;
            memory.CapacityChanged += (oldCapacity, newCapacity) =>
            {
                Assert.Equal(memory.ReservedCapacity, newCapacity);
                capacities.Add((oldCapacity, newCapacity));
            };

            memory.UsedCapacity = 1;
            memory.ReservedCapacity = originalCapacity;
            Assert.Throws<CapacityBelowUsedException>(() => { memory.ReservedCapacity = 0; });
            memory.UsedCapacity = 0;
            Assert.Empty(pointers);
            Assert.Empty(capacities);

            memory.ReservedCapacity = 0;
            memory.ReservedCapacity = originalCapacity;
            var newPointer = memory.Pointer;
            Assert.NotEqual(IntPtr.Zero, newPointer);
            Assert.Equal(new[] { (originalPointer, IntPtr.Zero), (IntPtr.Zero, newPointer) }, pointers);
            Assert.Equal(new[] { (originalCapacity, 0L), (0L, originalCapacity) }, capacities);

            memory.PointerChanged -= pointerChanged;
            memory.ReservedCapacity = 0;
            Assert.Equal(2, pointers.Count);
            Assert.Equal((originalCapacity, 0L), capacities[2]);
        }

        [Fact]
        public void ReservationNotificationsHandleInPlaceAndFailedResizes()
        {
            using var memory = new TestResizableMemory();
            memory.PointerChanged += (_, _) => Assert.Fail("The address did not change.");
            var capacities = new List<(long Old, long New)>();
            memory.CapacityChanged += (oldCapacity, newCapacity) => capacities.Add((oldCapacity, newCapacity));

            var failure = Assert.ThrowsAny<IOException>(() => { memory.ReservedCapacity = 1; });
            var error = Assert.IsType<AllocationException>(failure);
            Assert.Equal(Assert.IsType<IOException>(error.InnerException).HResult, error.HResult);
            Assert.Equal(0, memory.ReservedCapacity);
            Assert.Empty(capacities);

            memory.FailResize = false;
            memory.ReservedCapacity = 1;
            Assert.Equal((0L, 1L), Assert.Single(capacities));
        }

        [Fact]
        public void ReservationWrapsStorageFailuresAndPropagatesHandlerFailures()
        {
            using var memory = new TestResizableMemory();
            var allocatorError = new OutOfMemoryException("Simulated allocation failure.");
            memory.ResizeFailure = allocatorError;

            var error = Assert.Throws<AllocationException>(() => { memory.ReservedCapacity = 1; });
            Assert.Same(allocatorError, error.InnerException);
            Assert.Equal(0, memory.ReservedCapacity);

            memory.FailResize = false;
            var handlerError = new IOException("Simulated handler failure.");
            memory.CapacityChanged += (_, _) => throw handlerError;

            Assert.Same(handlerError, Assert.Throws<IOException>(() => { memory.ReservedCapacity = 1; }));
            Assert.Equal(1, memory.ReservedCapacity);
        }

        [Fact]
        public void ReservationNotificationsReportAPointerMovedByAFailedResize()
        {
            using var memory = new TestResizableMemory { FailedResizePointer = new IntPtr(64) };
            var pointers = new List<(IntPtr Old, IntPtr New)>();
            memory.PointerChanged += (oldPointer, newPointer) =>
            {
                Assert.Equal(0, memory.ReservedCapacity);
                pointers.Add((oldPointer, newPointer));
            };
            memory.CapacityChanged += (_, _) => Assert.Fail("The resize failed.");

            Assert.Throws<AllocationException>(() => { memory.ReservedCapacity = 1; });
            Assert.Equal((IntPtr.Zero, new IntPtr(64)), Assert.Single(pointers));
            Assert.Equal(new IntPtr(64), memory.Pointer);
            Assert.Equal(0, memory.ReservedCapacity);

            memory.PointerChanged += (_, _) => throw new InvalidOperationException("Simulated handler failure.");
            memory.FailedResizePointer = new IntPtr(128);
            memory.GrowthStep = 4;
            var error = Assert.Throws<AggregateException>(() => memory.Reserve(1));
            Assert.IsType<IOException>(Assert.IsType<AllocationException>(error.InnerExceptions[0]).InnerException);
            Assert.IsType<InvalidOperationException>(error.InnerExceptions[1]);
            Assert.Equal((new IntPtr(64), new IntPtr(128)), pointers[1]);
            Assert.Equal(0, memory.ReservedCapacity);
            memory.ResetPointer();
        }

        private sealed class TestResizableMemory : ResizableDirectMemoryBase
        {
            public bool FailResize { get; set; } = true;
            public Exception ResizeFailure { get; set; } = new IOException("Simulated storage resize failure.");
            public (long OldCapacity, long NewCapacity) LastResize { get; private set; }
            public IntPtr FailedResizePointer { get; set; }
            protected override string ObjectName => nameof(TestResizableMemory);

            public void ResetPointer() => Pointer = IntPtr.Zero;

            protected override void OnReservedCapacityChanged(long oldReservedCapacity, long newReservedCapacity)
            {
                if (FailResize)
                {
                    if (FailedResizePointer != IntPtr.Zero)
                    {
                        Pointer = FailedResizePointer;
                    }
                    throw ResizeFailure;
                }
                LastResize = (oldReservedCapacity, newReservedCapacity);
            }

            protected override void DisposePointer(IntPtr pointer, long usedCapacity) =>
                throw new InvalidOperationException($"Unexpected disposal of {usedCapacity} bytes at {pointer}.");
        }

        [Fact]
        public void UsedCapacityAcceptsZeroAndReservedCapacity()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;

            memory.UsedCapacity = reserved;
            Assert.Equal(reserved, memory.UsedCapacity);
            Assert.Equal(reserved, memory.Size);

            memory.UsedCapacity = 0;
            Assert.Equal(0, memory.UsedCapacity);
            Assert.Equal(0, memory.Size);
            Assert.Equal(reserved, memory.ReservedCapacity);
        }

        [Fact]
        public void UsedCapacityRejectsValuesOutsideTheRange()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;
            memory.UsedCapacity = 1;

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.UsedCapacity = -1; });
            Assert.Equal(1, memory.UsedCapacity);
            var error = Assert.Throws<OverGrowException>("value", () => { memory.UsedCapacity = reserved + 1; });
            Assert.Equal(reserved, error.ToGrow);
            Assert.Equal(reserved - 1, error.Available);
            Assert.Equal(reserved + 1, error.ActualValue);
            Assert.Equal(1, memory.UsedCapacity);
            Assert.Equal(reserved, memory.ReservedCapacity);
        }

        [Fact]
        public void ReservedCapacityRejectsNegativeValuesWhenUnused()
        {
            using IResizableDirectMemory memory = new HeapResizableDirectMemory();
            var reserved = memory.ReservedCapacity;

            Assert.Throws<ArgumentOutOfRangeException>(() => { memory.ReservedCapacity = -1; });

            Assert.Equal(reserved, memory.ReservedCapacity);
            Assert.Equal(0, memory.UsedCapacity);
        }

        [Fact]
        public void ReservedCapacityAcceptsUsedCapacityAndRejectsSmallerValues()
        {
            using IResizableDirectMemory memory = new TemporaryFileMappedResizableDirectMemory();
            const long used = 2;
            memory.UsedCapacity = used;
            memory.ReservedCapacity = used;
            Assert.Equal(used, memory.ReservedCapacity);

            var error = Assert.Throws<CapacityBelowUsedException>("value", () => { memory.ReservedCapacity = used - 1; });
            Assert.Equal(used - 1, error.RequestedCapacity);
            Assert.Equal(used, error.UsedCapacity);

            Assert.Equal(used, memory.ReservedCapacity);
            Assert.Equal(used, memory.UsedCapacity);

            memory.UsedCapacity = 0;
            memory.ReservedCapacity = 0;
            Assert.Equal(0, memory.ReservedCapacity);
            var growthError = Assert.Throws<OverGrowException>(() => { memory.UsedCapacity = 1; });
            Assert.Equal(1, growthError.ToGrow);
            Assert.Equal(0, growthError.Available);
        }

        [Theory]
        [InlineData(nameof(IResizableDirectMemory.ReservedCapacity), typeof(ArgumentOutOfRangeException))]
        [InlineData(nameof(IResizableDirectMemory.ReservedCapacity), typeof(CapacityBelowUsedException))]
        [InlineData(nameof(IResizableDirectMemory.ReservedCapacity), typeof(CapacityOverflowException))]
        [InlineData(nameof(IResizableDirectMemory.ReservedCapacity), typeof(AllocationException))]
        [InlineData(nameof(IResizableDirectMemory.UsedCapacity), typeof(ArgumentOutOfRangeException))]
        [InlineData(nameof(IResizableDirectMemory.UsedCapacity), typeof(OverGrowException))]
        public void CapacityDocumentsItsExceptions(string property, Type exceptionType)
        {
            var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Platform.Memory.xml"));
            var memberName = $"P:{typeof(IResizableDirectMemory).FullName}.{property}";
            var member = doc.Descendants("member").Single(element => (string?)element.Attribute("name") == memberName);

            Assert.Contains(member.Elements("exception"), exception =>
                (string?)exception.Attribute("cref") == $"T:{exceptionType.FullName}");
        }
#pragma warning restore CS0618
    }
}
