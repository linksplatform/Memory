using System;
using System.Runtime.InteropServices;
using Xunit;

namespace Platform.Memory.Tests
{
    public class DemandPagedMemoryTests
    {
        [Fact]
        public unsafe void AccessesUntouchedPagesAcrossAnUnalignedRange()
        {
            long page = Environment.SystemPageSize;
            using var memory = new DemandPagedMemory(4 * page + 1);
            Assert.Equal(4 * page + 1, memory.Capacity);

            nint firstAddress = 0;
            memory.Access(page - 1, 2, bytes =>
            {
                fixed (byte* address = bytes)
                {
                    firstAddress = (nint)address;
                    Assert.Equal(0, address[0]);
                    Assert.Equal(0, address[1]);
                    address[0] = 17;
                    address[1] = 42;
                }
            });
            memory.Access(4 * page, 1, bytes =>
            {
                Assert.Equal(0, bytes[0]);
                bytes[0] = 99;
            });
            memory.Access(page - 1, 2, bytes =>
            {
                fixed (byte* address = bytes)
                {
                    Assert.Equal(firstAddress, (nint)address);
                    Assert.Equal(17, address[0]);
                    Assert.Equal(42, address[1]);
                }
            });
            memory.Access(4 * page, 1, bytes => Assert.Equal(99, bytes[0]));
        }

        [Fact]
        public void ChecksExactBoundsWithoutAddingOffsetAndLength()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DemandPagedMemory(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DemandPagedMemory(-1));
            using var memory = new DemandPagedMemory(5);
            memory.Access(5, 0, bytes => Assert.True(bytes.IsEmpty));
            Action<Span<byte>> unexpectedAccess = _ => Assert.Fail("Invalid range reached the callback.");
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(-1, 0, unexpectedAccess));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(0, -1, unexpectedAccess));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(4, 2, unexpectedAccess));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(5, int.MaxValue, unexpectedAccess));
            Assert.Throws<ArgumentOutOfRangeException>(() => memory.Access(long.MaxValue, 1, unexpectedAccess));
        }

        [Fact]
        public void DisposalKeepsAnActiveCallbackAliveAndRejectsNewAccess()
        {
            using var memory = new DemandPagedMemory(1);
            memory.Access(0, 1, bytes =>
            {
                memory.Dispose();
                Assert.Throws<ObjectDisposedException>(() => memory.Access(0, 1, _ => { }));

                // Volatile access exercises the mapping even after the owner has been disposed.
                ref var value = ref MemoryMarshal.GetReference(bytes);
                System.Threading.Volatile.Write(ref value, (byte)42);
                Assert.Equal(42, System.Threading.Volatile.Read(ref value));
            });
            Assert.Throws<ObjectDisposedException>(() => memory.Access(0, 0, _ => { }));
        }

        [Fact]
        public void CallbackFailureAllowsSubsequentAccess()
        {
            using var memory = new DemandPagedMemory(1);
            Assert.Throws<InvalidOperationException>(() => memory.Access(0, 1, bytes =>
            {
                bytes[0] = 42;
                throw new InvalidOperationException();
            }));
            memory.Access(0, 1, bytes => Assert.Equal(42, bytes[0]));
        }
    }
}
