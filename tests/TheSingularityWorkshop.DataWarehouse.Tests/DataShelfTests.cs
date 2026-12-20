using System.Runtime.InteropServices;
using TheSingularityWorkshop.DataWarehouse;
using Xunit;

namespace TheSingularityWorkshop.DataWarehouse.Tests;

public sealed class DataShelfTests
{
    private struct Record
    {
        public long Id;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential, Size = 8192)]
    private struct LargeRecord
    {
        public byte Value;
    }

    [StructLayout(LayoutKind.Sequential, Size = 5000)]
    private struct NonPageMultipleLargeRecord
    {
        public byte Value;
    }

    [Fact]
    public void ShelfBaseAddress_IsPageAligned()
    {
        using var warehouse = new DataWarehouse(4096);
        using var shelf = warehouse.CreateShelf<Record>(1000);
        Assert.Equal(0, (long)shelf.BaseAddress % shelf.PageSize);
    }

    [Fact]
    public void Allocation_IsAliveAndDirty_AndMutableAccessIsDirect()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(8);

        Assert.True(shelf.TryAllocate(out var handle));
        Assert.True(shelf.IsAlive(handle));
        Assert.True(shelf.IsDirty(handle));
        shelf.GetRef(handle).Id = 42;
        shelf.GetRef(handle).State = 7;

        Assert.Equal(42, shelf.Read(handle).Id);
        Assert.Equal(7, shelf.Read(handle).State);
        Assert.Equal(1, shelf.AliveCount);
        Assert.Equal(1, shelf.DirtyCount);
    }

    [Fact]
    public void MarkClean_AndFree_UpdateExternalBitTrackers()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(8);
        Assert.True(shelf.TryAllocate(out var handle));
        Assert.True(shelf.MarkClean(handle));
        Assert.False(shelf.IsDirty(handle));
        Assert.Equal(0, shelf.DirtyCount);

        Assert.True(shelf.TryFree(handle));
        Assert.False(shelf.IsAlive(handle));
        Assert.Equal(0, shelf.AliveCount);
        Assert.False(shelf.TryFree(handle));
    }

    [Fact]
    public void ReuseInvalidatesStaleGeneration()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var original));
        Assert.True(shelf.TryFree(original));
        Assert.True(shelf.TryAllocate(out var replacement));

        Assert.Equal(original.Slot, replacement.Slot);
        Assert.NotEqual(original.Generation, replacement.Generation);
        Assert.False(shelf.IsAlive(original));
        Assert.Throws<InvalidOperationException>(() => ReadValue(shelf, original));
    }

    [Fact]
    public void ExhaustedShelfReturnsFalseWithoutAllocating()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out _));
        Assert.False(shelf.TryAllocate(out var failed));
        Assert.True(failed.IsDefault);
    }

    [Fact]
    public void WrongShelfHandleIsRejected()
    {
        using var warehouse = new DataWarehouse();
        using var first = warehouse.CreateShelf<Record>(2);
        using var second = warehouse.CreateShelf<Record>(2);
        Assert.True(first.TryAllocate(out var handle));
        Assert.Throws<InvalidOperationException>(() => ReadValue(second, handle));
    }

    [Fact]
    public void DirtySlotsCanBeCopiedWithoutPerRecordObjects()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(130);
        Assert.True(shelf.TryAllocate(out var first));
        Assert.True(shelf.TryAllocate(out var second));
        Assert.True(shelf.MarkClean(first));

        Span<int> dirty = stackalloc int[4];
        var count = shelf.CopyDirtySlots(dirty);
        Assert.Equal(1, count);
        Assert.Equal(second.Slot, dirty[0]);
    }

    [Theory]
    [InlineData(64, 128)]
    [InlineData(4096, 4096)]
    [InlineData(16384, 16384)]
    public void Allocation_RoundsExtentToConfiguredPageSize(int pageSize, long expectedBytes)
    {
        using var warehouse = new DataWarehouse(pageSize);
        using var shelf = warehouse.CreateShelf<Record>(5);

        Assert.Equal(expectedBytes, shelf.AllocatedBytes);
        Assert.Equal(expectedBytes, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, (long)shelf.BaseAddress % pageSize);
    }

    [Fact]
    public void ShelfDispose_ReleasesAllocationExactlyOnce()
    {
        using var warehouse = new DataWarehouse();
        var shelf = warehouse.CreateShelf<Record>(17);
        var allocated = shelf.AllocatedBytes;

        Assert.True(allocated > 0);
        Assert.Equal(allocated, warehouse.Lake.AllocatedBytes);

        shelf.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, shelf.AliveCount);
        Assert.Equal(0, shelf.DirtyCount);

        shelf.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void WarehouseDispose_ReleasesAllOutstandingShelfAllocations()
    {
        var warehouse = new DataWarehouse();
        _ = warehouse.CreateShelf<Record>(3);
        _ = warehouse.CreateShelf<Record>(19);

        Assert.True(warehouse.Lake.AllocatedBytes > 0);
        warehouse.Dispose();

        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        warehouse.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void PartialPageAllocation_UsesRoundedAllocationAccounting()
    {
        using var warehouse = new DataWarehouse(4096);
        using var shelf = warehouse.CreateShelf<Record>(1);

        Assert.Equal(4096, shelf.AllocatedBytes);
        Assert.Equal(shelf.AllocatedBytes, warehouse.Lake.AllocatedBytes);

        shelf.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }


    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(63)]
    [InlineData(65)]
    [InlineData(4095)]
    public void ShelfRejectsInvalidPageSizes(int pageSize)
    {
        using var warehouse = new DataWarehouse();
        Assert.Throws<ArgumentOutOfRangeException>(() => warehouse.CreateShelf<Record>(1, pageSize));
    }

    [Fact]
    public void ElementLargerThanPageSize_RoundsAllocationExtentToPageMultiple()
    {
        using var warehouse = new DataWarehouse(4096);
        using var shelf = warehouse.CreateShelf<LargeRecord>(1);

        Assert.Equal(8192, shelf.ElementSize);
        Assert.Equal(8192, shelf.AllocatedBytes);
        Assert.Equal(8192, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, (long)shelf.BaseAddress % shelf.PageSize);
    }

    [Fact]
    public void MultipleLargeElements_RoundTotalExtentToPageMultiple()
    {
        using var warehouse = new DataWarehouse(4096);
        using var shelf = warehouse.CreateShelf<NonPageMultipleLargeRecord>(2);

        Assert.Equal(5000, shelf.ElementSize);
        Assert.Equal(16384, shelf.AllocatedBytes);
        Assert.Equal(16384, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, (long)shelf.BaseAddress % shelf.PageSize);
    }


    [Fact]
    public void GenerationExhaustion_RetiresSlotInsteadOfRevalidatingOldHandles()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var handle));

        var generationsField = typeof(DataShelf<Record>).GetField(
            "_generations",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var generations = (int[])generationsField.GetValue(shelf)!;
        generations[handle.Slot] = int.MaxValue;

        var exhaustedHandle = handle with { Generation = int.MaxValue };
        Assert.True(shelf.TryFree(exhaustedHandle));
        Assert.False(shelf.IsAlive(exhaustedHandle));
        Assert.False(shelf.TryAllocate(out _));
    }

    [Fact]
    public void LakeDispose_PreventsNewAllocationsButExistingShelfCanReleaseMemory()
    {
        using var warehouse = new DataWarehouse();
        var shelf = warehouse.CreateShelf<Record>(2);
        Assert.True(shelf.TryAllocate(out var handle));

        warehouse.Lake.Dispose();

        Assert.Equal(42, SetAndRead(shelf, handle, 42));
        Assert.Throws<ObjectDisposedException>(() => warehouse.CreateShelf<Record>(1));

        shelf.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }


    [Fact]
    public void NewAndReusedSlots_AreZeroInitialized()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);

        Assert.True(shelf.TryAllocate(out var first));
        shelf.GetRef(first).Id = 99;
        shelf.GetRef(first).State = 7;
        Assert.True(shelf.TryFree(first));

        Assert.True(shelf.TryAllocate(out var second));
        Assert.Equal(0, shelf.Read(second).Id);
        Assert.Equal(0, shelf.Read(second).State);
    }

    [Fact]
    public void Read_DoesNotMarkCleanRecordDirty()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var handle));
        Assert.True(shelf.MarkClean(handle));

        _ = shelf.Read(handle).Id;

        Assert.False(shelf.IsDirty(handle));
        Assert.Equal(0, shelf.DirtyCount);
    }

    [Fact]
    public void RepeatedMutableAccess_OnlyCountsOneDirtyTransition()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var handle));
        Assert.Equal(1, shelf.DirtyCount);

        _ = shelf.GetRef(handle).Id;
        _ = shelf.GetRef(handle).State;

        Assert.Equal(1, shelf.DirtyCount);
        Assert.True(shelf.MarkClean(handle));
        Assert.False(shelf.MarkClean(handle));
        Assert.Equal(0, shelf.DirtyCount);
    }

    [Fact]
    public void CopyDirtySlots_EmptyAndUndersizedBuffersHaveDefinedBehavior()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(4);
        Assert.True(shelf.TryAllocate(out _));
        Assert.True(shelf.TryAllocate(out _));
        Assert.True(shelf.TryAllocate(out _));

        Span<int> empty = Span<int>.Empty;
        Assert.Equal(0, shelf.CopyDirtySlots(empty));

        Span<int> one = stackalloc int[1];
        Assert.Equal(1, shelf.CopyDirtySlots(one));
        Assert.Equal(0, one[0]);
    }

    [Fact]
    public void CopyDirtySlots_WhenEveryLiveSlotIsCleanReturnsImmediately()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(4096);
        Assert.True(shelf.TryAllocate(out var first));
        Assert.True(shelf.TryAllocate(out var second));
        Assert.True(shelf.MarkClean(first));
        Assert.True(shelf.MarkClean(second));
        Assert.Equal(0, shelf.DirtyCount);

        Span<int> destination = stackalloc int[2];
        destination[0] = 123;
        destination[1] = 456;

        Assert.Equal(0, shelf.CopyDirtySlots(destination));
        Assert.Equal(123, destination[0]);
        Assert.Equal(456, destination[1]);
    }

    [Theory]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    public void DirtyBitmap_WordBoundariesEnumerateCorrectSlots(int capacity)
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(capacity);
        for (var i = 0; i < capacity; i++)
        {
            Assert.True(shelf.TryAllocate(out var handle));
            if (i != 0 && i != capacity - 1)
                Assert.True(shelf.MarkClean(handle));
        }

        Span<int> dirty = stackalloc int[2];
        var count = shelf.CopyDirtySlots(dirty);

        Assert.Equal(capacity == 1 ? 1 : 2, count);
        Assert.Equal(0, dirty[0]);
        if (capacity > 1)
            Assert.Equal(capacity - 1, dirty[1]);
    }

    [Fact]
    public void InvalidDefaultAndOutOfRangeHandlesAreRejected()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<Record>(2);
        Assert.True(shelf.TryAllocate(out var valid));

        Assert.False(shelf.IsAlive(default));
        Assert.Throws<InvalidOperationException>(() => ReadValue(shelf, default));
        Assert.Throws<InvalidOperationException>(() => ReadValue(shelf, valid with { Slot = 2 }));
        Assert.Throws<InvalidOperationException>(() => ReadValue(shelf, valid with { Generation = 0 }));
    }

    [Fact]
    public void ShelfOperations_ThrowAfterDisposal()
    {
        using var warehouse = new DataWarehouse();
        var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var handle));
        shelf.Dispose();

        Assert.False(shelf.IsAlive(handle));
        Assert.Throws<ObjectDisposedException>(() => ReadValue(shelf, handle));
        Assert.Throws<ObjectDisposedException>(() => shelf.TryAllocate(out _));
        Assert.Throws<ObjectDisposedException>(() => shelf.CopyDirtySlots(Span<int>.Empty));
    }

    [Fact]
    public void WarehouseAndShelfRejectInvalidCapacitiesAndPageSizes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataWarehouse(63));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataWarehouse(65));

        using var warehouse = new DataWarehouse();
        Assert.Throws<ArgumentOutOfRangeException>(() => warehouse.CreateShelf<Record>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => warehouse.CreateShelf<Record>(-1));
    }

    [Fact]
    public void IndividualShelfDisposal_UpdatesAggregateLakeAccounting()
    {
        using var warehouse = new DataWarehouse();
        var first = warehouse.CreateShelf<Record>(2);
        var second = warehouse.CreateShelf<Record>(3);
        var expected = first.AllocatedBytes + second.AllocatedBytes;
        Assert.Equal(expected, warehouse.Lake.AllocatedBytes);

        first.Dispose();

        Assert.Equal(second.AllocatedBytes, warehouse.Lake.AllocatedBytes);
        second.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }


    [Fact]
    public void MultipleShelves_SuballocateFromOneSharedBackingRegion()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var first = warehouse.CreateShelf<Record>(1);
        using var second = warehouse.CreateShelf<Record>(1);

        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(16384, warehouse.Lake.ReservedBytes);
        Assert.Equal(first.AllocatedBytes + second.AllocatedBytes, warehouse.Lake.AllocatedBytes);
        Assert.NotEqual(first.BaseAddress, second.BaseAddress);
    }

    [Fact]
    public void FreedBuddyPages_CoalesceForLargerShelfAllocation()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var first = warehouse.CreateShelf<Record>(1);
        var second = warehouse.CreateShelf<Record>(1);
        Assert.Equal(1, warehouse.Lake.RegionCount);

        first.Dispose();
        second.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);

        using var larger = warehouse.CreateShelf<Record>(257); // 4,112 payload bytes => two pages.
        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(8192, larger.AllocatedBytes);
        Assert.Equal(8192, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void EnsureCapacity_GrowsShelfAndPreservesExistingHandlesAndState()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var original));
        shelf.GetRef(original).Id = 1234;
        shelf.GetRef(original).State = 9;
        Assert.True(shelf.MarkClean(original));

        var previousAddress = shelf.BaseAddress;
        shelf.EnsureCapacity(257);

        Assert.Equal(257, shelf.Capacity);
        Assert.NotEqual(previousAddress, shelf.BaseAddress);
        Assert.True(shelf.IsAlive(original));
        Assert.False(shelf.IsDirty(original));
        Assert.Equal(1234, shelf.Read(original).Id);
        Assert.Equal(9, shelf.Read(original).State);

        Assert.True(shelf.TryAllocate(out var added));
        Assert.Equal(1, added.Slot);
        Assert.Equal(0, shelf.Read(added).Id);
        Assert.Equal(0, shelf.Read(added).State);
        Assert.Equal(2, shelf.AliveCount);
        Assert.Equal(1, shelf.DirtyCount);
    }

    [Fact]
    public void EnsureCapacity_NoOpsForExistingCapacityAndRejectsInvalidValues()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(4);
        var address = shelf.BaseAddress;

        shelf.EnsureCapacity(4);
        shelf.EnsureCapacity(2);

        Assert.Equal(4, shelf.Capacity);
        Assert.Equal(address, shelf.BaseAddress);
        Assert.Throws<ArgumentOutOfRangeException>(() => shelf.EnsureCapacity(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shelf.EnsureCapacity(-1));
    }

    [Fact]
    public void LakeDispose_DefersRegionReleaseUntilEveryShelfReturnsItsPages()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var first = warehouse.CreateShelf<Record>(1);
        var second = warehouse.CreateShelf<Record>(1);

        warehouse.Lake.Dispose();

        Assert.True(warehouse.Lake.IsDisposed);
        Assert.Equal(16384, warehouse.Lake.ReservedBytes);
        Assert.Throws<ObjectDisposedException>(() => warehouse.CreateShelf<Record>(1));

        first.Dispose();
        Assert.Equal(16384, warehouse.Lake.ReservedBytes);
        second.Dispose();

        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, warehouse.Lake.ReservedBytes);
        Assert.Equal(0, warehouse.Lake.RegionCount);
    }

    [Fact]
    public void OversizedShelf_ReceivesDedicatedPowerOfTwoBackingRegion()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(1025); // 16,400 bytes => five pages.

        Assert.Equal(32768, shelf.AllocatedBytes);
        Assert.Equal(32768, warehouse.Lake.ReservedBytes);
        Assert.Equal(1, warehouse.Lake.RegionCount);
    }

    [Fact]
    public void LakeRetainsFreedRegionsForReuseUntilDisposed()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var first = warehouse.CreateShelf<Record>(1);
        var address = first.BaseAddress;
        first.Dispose();

        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(16384, warehouse.Lake.ReservedBytes);
        Assert.Equal(1, warehouse.Lake.RegionCount);

        using var second = warehouse.CreateShelf<Record>(1);
        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(address, second.BaseAddress);
    }


    [Fact]
    public void FreedPages_AreClearedBeforeAnotherShelfReusesThem()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var first = warehouse.CreateShelf<Record>(1);
        Assert.True(first.TryAllocate(out var firstHandle));
        first.GetRef(firstHandle).Id = 0x5A5A5A5A;
        var releasedAddress = first.BaseAddress;
        first.Dispose();

        using var second = warehouse.CreateShelf<Record>(1);
        Assert.Equal(releasedAddress, second.BaseAddress);
        Assert.True(second.TryAllocate(out var secondHandle));
        Assert.Equal(0, second.Read(secondHandle).Id);
    }

    [Fact]
    public void BuddyAllocator_RandomizedAllocationsDoNotOverlapAndFullyCoalesce()
    {
        using var warehouse = new DataWarehouse(4096, 1024 * 1024);
        var random = new Random(19771123);
        var shelves = new List<DataShelf<Record>>();
        var ranges = new List<(nuint Start, nuint End)>();

        for (var i = 0; i < 80; i++)
        {
            var shelf = warehouse.CreateShelf<Record>(random.Next(1, 300));
            var start = (nuint)shelf.BaseAddress;
            var end = checked(start + (nuint)shelf.AllocatedBytes);

            foreach (var existing in ranges)
                Assert.False(start < existing.End && existing.Start < end, "Live shelf allocations must never overlap.");

            ranges.Add((start, end));
            shelves.Add(shelf);
        }

        foreach (var shelf in shelves.OrderBy(_ => random.Next()))
            shelf.Dispose();

        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(warehouse.Lake.ReservedBytes, warehouse.Lake.FreeBytes);

        using var probe = warehouse.CreateShelf<Record>(1024);
        Assert.Equal(1, warehouse.Lake.RegionCount);
    }

    [Fact]
    public void EnsureCapacity_CrossesBitmapWordsAndPreservesDirtyState()
    {
        using var warehouse = new DataWarehouse(4096, 65536);
        using var shelf = warehouse.CreateShelf<Record>(65);
        var handles = new DataHandle[65];

        for (var i = 0; i < handles.Length; i++)
        {
            Assert.True(shelf.TryAllocate(out handles[i]));
            shelf.GetRef(handles[i]).Id = i + 100;
            if (i % 2 == 0)
                Assert.True(shelf.MarkClean(handles[i]));
        }

        shelf.EnsureCapacity(129);

        Assert.Equal(65, shelf.AliveCount);
        Assert.Equal(32, shelf.DirtyCount);
        for (var i = 0; i < handles.Length; i++)
        {
            Assert.True(shelf.IsAlive(handles[i]));
            Assert.Equal(i % 2 != 0, shelf.IsDirty(handles[i]));
            Assert.Equal(i + 100, shelf.Read(handles[i]).Id);
        }

        Span<int> dirty = stackalloc int[32];
        Assert.Equal(32, shelf.CopyDirtySlots(dirty));
        for (var i = 0; i < dirty.Length; i++)
            Assert.Equal((i * 2) + 1, dirty[i]);

        Assert.True(shelf.TryAllocate(out var firstAdded));
        Assert.Equal(65, firstAdded.Slot);
    }

    [Fact]
    public void ShelfAlignmentOverride_CanExceedLakeBasePageSize()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(1, pageSize: 8192);

        Assert.Equal(0, (long)shelf.BaseAddress % 8192);
        Assert.True(shelf.AllocatedBytes >= 8192);
    }

    [Fact]
    public void EnsureCapacity_AfterLakeCloseFailsWithoutChangingExistingShelf()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(1);
        Assert.True(shelf.TryAllocate(out var handle));
        shelf.GetRef(handle).Id = 77;

        warehouse.Lake.Dispose();

        Assert.Throws<ObjectDisposedException>(() => shelf.EnsureCapacity(257));
        Assert.Equal(1, shelf.Capacity);
        Assert.Equal(77, shelf.Read(handle).Id);
    }

    [Fact]
    public void WarehouseRejectsInvalidRegionGeometry()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataWarehouse(4096, 10000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataWarehouse(8192, 4096));
    }


    [Fact]
    public void TryGetHandle_ResolvesLiveDirtySlotsAndRejectsFreedSlots()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(4);
        Assert.True(shelf.TryAllocate(out var original));

        Span<int> dirtySlots = stackalloc int[4];
        Assert.Equal(1, shelf.CopyDirtySlots(dirtySlots));
        Assert.Equal(original.Slot, dirtySlots[0]);

        Assert.True(shelf.TryGetHandle(dirtySlots[0], out var resolved));
        Assert.Equal(original, resolved);

        Assert.True(shelf.TryFree(original));
        Assert.False(shelf.TryGetHandle(original.Slot, out var freed));
        Assert.True(freed.IsDefault);
        Assert.False(shelf.TryGetHandle(-1, out _));
        Assert.False(shelf.TryGetHandle(shelf.Capacity, out _));
    }


    [Fact]
    public void IndividuallyDisposedShelves_AreUnregisteredFromWarehouse()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var first = warehouse.CreateShelf<Record>(1);
        var second = warehouse.CreateShelf<Record>(1);
        Assert.Equal(2, warehouse.ShelfCount);

        first.Dispose();
        Assert.Equal(1, warehouse.ShelfCount);
        first.Dispose();
        Assert.Equal(1, warehouse.ShelfCount);

        second.Dispose();
        Assert.Equal(0, warehouse.ShelfCount);

        using var third = warehouse.CreateShelf<Record>(1);
        Assert.Equal(1, warehouse.ShelfCount);
        warehouse.Dispose();
        Assert.Equal(0, warehouse.ShelfCount);
    }


    [Fact]
    public void CopyDirtySlots_ExactSizeBufferReturnsEveryDirtyIndex()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<Record>(3);
        for (var i = 0; i < 3; i++)
            Assert.True(shelf.TryAllocate(out _));

        Span<int> exact = stackalloc int[3];
        Assert.Equal(3, shelf.CopyDirtySlots(exact));
        Assert.Equal(new[] { 0, 1, 2 }, exact.ToArray());
    }

    [Fact]
    public void IndependentShelves_CanBeCreatedAndDisposedConcurrently()
    {
        using var warehouse = new DataWarehouse(4096, 1024 * 1024);

        Parallel.For(0, 128, _ =>
        {
            var shelf = warehouse.CreateShelf<Record>(8);
            Assert.True(shelf.TryAllocate(out var handle));
            shelf.GetRef(handle).Id = handle.Slot;
            shelf.Dispose();
        });

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(1, warehouse.Lake.RegionCount);
    }

    [Fact]
    public async Task WarehouseDispose_RacingShelfCreationReturnsEveryAllocation()
    {
        var warehouse = new DataWarehouse(4096, 16384);
        using var start = new ManualResetEventSlim(false);

        var workers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            start.Wait();
            for (var i = 0; i < 64; i++)
            {
                try
                {
                    var shelf = warehouse.CreateShelf<Record>(2);
                    if (shelf.TryAllocate(out var handle))
                        shelf.GetRef(handle).Id = i;
                    shelf.Dispose();
                }
                catch (ObjectDisposedException)
                {
                    // Expected once aggregate disposal closes the warehouse or lake.
                }
            }
        })).ToArray();

        start.Set();
        warehouse.Dispose();
        await Task.WhenAll(workers);

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, warehouse.Lake.ReservedBytes);
        Assert.Equal(0, warehouse.Lake.RegionCount);
    }

    [Fact]
    public void BuddyAllocator_RandomAllocateFreeInterleavingAcrossRegionsRemainsConsistent()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        var random = new Random(20261123);
        var live = new List<DataShelf<Record>>();

        for (var operation = 0; operation < 500; operation++)
        {
            if (live.Count == 0 || random.Next(100) < 62)
            {
                var shelf = warehouse.CreateShelf<Record>(random.Next(1, 500));
                var start = (nuint)shelf.BaseAddress;
                var end = checked(start + (nuint)shelf.AllocatedBytes);

                foreach (var existing in live)
                {
                    var otherStart = (nuint)existing.BaseAddress;
                    var otherEnd = checked(otherStart + (nuint)existing.AllocatedBytes);
                    Assert.False(start < otherEnd && otherStart < end, "Live buddy allocations must not overlap.");
                }

                live.Add(shelf);
            }
            else
            {
                var index = random.Next(live.Count);
                live[index].Dispose();
                live.RemoveAt(index);
            }
        }

        foreach (var shelf in live)
            shelf.Dispose();

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(warehouse.Lake.ReservedBytes, warehouse.Lake.FreeBytes);
        Assert.True(warehouse.Lake.RegionCount > 1);
    }

    [Theory]
    [InlineData(1, 24)]
    [InlineData(64, 528)]
    [InlineData(65, 552)]
    [InlineData(129, 1080)]
    public void MemoryFootprintDiagnostics_ReportPayloadAndSidecarArrayBytes(int capacity, long expectedMetadataBytes)
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<int>(capacity);

        Assert.Equal((long)capacity * sizeof(int), shelf.PayloadBytes);
        Assert.Equal(expectedMetadataBytes, shelf.MetadataBytes);
        Assert.Equal(shelf.AllocatedBytes, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void MemoryFootprintDiagnostics_TrackCapacityGrowth()
    {
        using var warehouse = new DataWarehouse(4096, 16384);
        using var shelf = warehouse.CreateShelf<int>(65);

        var initialPayloadBytes = shelf.PayloadBytes;
        var initialMetadataBytes = shelf.MetadataBytes;

        shelf.EnsureCapacity(129);

        Assert.Equal(129L * sizeof(int), shelf.PayloadBytes);
        Assert.Equal(1080, shelf.MetadataBytes);
        Assert.True(shelf.PayloadBytes > initialPayloadBytes);
        Assert.True(shelf.MetadataBytes > initialMetadataBytes);
    }

    [Fact]
    public void EnsureCapacity_NativeReplacementAllocationFailurePreservesOriginalShelf()
    {
        var nativeMemory = new FailAfterFirstNativeMemory();
        using var lake = new DataLake(4096, 4096, nativeMemory);
        using var shelf = new DataShelf<Record>(lake, 1, 4096);

        Assert.True(shelf.TryAllocate(out var handle));
        shelf.GetRef(handle).Id = 8675309;
        shelf.GetRef(handle).State = 17;
        var originalAddress = shelf.BaseAddress;
        var originalExtent = shelf.AllocatedBytes;

        Assert.Throws<OutOfMemoryException>(() => shelf.EnsureCapacity(257));

        Assert.Equal(2, nativeMemory.AllocationAttempts);
        Assert.Equal(1, shelf.Capacity);
        Assert.Equal(originalAddress, shelf.BaseAddress);
        Assert.Equal(originalExtent, shelf.AllocatedBytes);
        Assert.Equal(8675309, shelf.Read(handle).Id);
        Assert.Equal(17, shelf.Read(handle).State);
        Assert.Equal(1, lake.RegionCount);
        Assert.Equal(originalExtent, lake.AllocatedBytes);
        Assert.Equal(originalExtent, lake.ReservedBytes);
        Assert.Equal(0, nativeMemory.FreeAttempts);

        shelf.Dispose();
        lake.Dispose();
        Assert.Equal(1, nativeMemory.FreeAttempts);
    }

    private sealed class FailAfterFirstNativeMemory : IDataLakeNativeMemory
    {
        public int AllocationAttempts { get; private set; }
        public int FreeAttempts { get; private set; }

        public nint AllocateAligned(nuint byteCount, nuint alignment)
        {
            AllocationAttempts++;
            return AllocationAttempts == 1
                ? NativeDataLakeMemory.Instance.AllocateAligned(byteCount, alignment)
                : 0;
        }

        public void FreeAligned(nint address)
        {
            FreeAttempts++;
            NativeDataLakeMemory.Instance.FreeAligned(address);
        }
    }

    [Fact]
    public void SharedLake_HighContentionShelfLifecyclePreservesIsolationAndAccounting()
    {
        using var warehouse = new DataWarehouse(4096, 1024 * 1024);
        const int shelfCount = 512;
        var shelves = new DataShelf<Record>[shelfCount];
        var handles = new DataHandle[shelfCount];

        // Keep every allocation live until the complete address set can be checked.
        // This exercises the shared allocator gate under contention without introducing
        // unsupported concurrent mutation of any individual shelf.
        Parallel.For(0, shelfCount, index =>
        {
            var shelf = warehouse.CreateShelf<Record>(1 + (index % 31));
            shelves[index] = shelf;

            Assert.True(shelf.TryAllocate(out var handle));
            handles[index] = handle;
            shelf.GetRef(handle).Id = index + 1;
            shelf.GetRef(handle).State = index ^ 0x5A5A;
        });

        var ranges = shelves
            .Select(shelf =>
            {
                var start = (nuint)shelf.BaseAddress;
                return (Start: start, End: checked(start + (nuint)shelf.AllocatedBytes));
            })
            .OrderBy(range => range.Start)
            .ToArray();

        for (var index = 1; index < ranges.Length; index++)
            Assert.True(ranges[index - 1].End <= ranges[index].Start,
                "Concurrent live shelf allocations must never overlap.");

        Assert.Equal(shelves.Sum(shelf => shelf.AllocatedBytes), warehouse.Lake.AllocatedBytes);
        Assert.Equal(shelfCount, warehouse.ShelfCount);

        Parallel.For(0, shelfCount, index =>
        {
            var shelf = shelves[index];
            var handle = handles[index];
            var record = shelf.Read(handle);

            Assert.Equal(index + 1, record.Id);
            Assert.Equal(index ^ 0x5A5A, record.State);
            Assert.True(shelf.MarkClean(handle));
            Assert.False(shelf.IsDirty(handle));
        });

        Parallel.For(0, shelfCount, index => shelves[index].Dispose());

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(warehouse.Lake.ReservedBytes, warehouse.Lake.FreeBytes);
        Assert.True(warehouse.Lake.RegionCount > 0);
    }

    [Fact]
    public void MixedRecordTypesAndPageAlignmentsRemainIsolatedAcrossSharedLakeAndGrowth()
    {
        using var warehouse = new DataWarehouse(4096, 65536);
        using var records = warehouse.CreateShelf<Record>(96, pageSize: 4096);
        using var counters = warehouse.CreateShelf<long>(96, pageSize: 8192);

        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(0, (long)records.BaseAddress % records.PageSize);
        Assert.Equal(0, (long)counters.BaseAddress % counters.PageSize);

        var recordHandles = new DataHandle[96];
        var counterHandles = new DataHandle[96];
        for (var index = 0; index < 96; index++)
        {
            Assert.True(records.TryAllocate(out recordHandles[index]));
            Assert.True(counters.TryAllocate(out counterHandles[index]));
            records.GetRef(recordHandles[index]).Id = 100_000 + index;
            records.GetRef(recordHandles[index]).State = index * 3;
            counters.GetRef(counterHandles[index]) = 9_000_000L + index;
        }

        Assert.Throws<InvalidOperationException>(() => counters.Read(recordHandles[0]));
        Assert.Throws<InvalidOperationException>(() => records.Read(counterHandles[0]));

        var counterAddress = counters.BaseAddress;
        var counterAllocation = counters.AllocatedBytes;
        Assert.True(records.MarkClean(recordHandles[0]));
        records.EnsureCapacity(257);

        Assert.Equal(257, records.Capacity);
        Assert.True(records.IsAlive(recordHandles[0]));
        Assert.False(records.IsDirty(recordHandles[0]));
        Assert.Equal(100_000, records.Read(recordHandles[0]).Id);
        Assert.Equal(0, records.Read(recordHandles[0]).State);
        Assert.Equal(counterAddress, counters.BaseAddress);
        Assert.Equal(counterAllocation, counters.AllocatedBytes);

        for (var index = 0; index < 96; index++)
        {
            Assert.Equal(100_000 + index, records.Read(recordHandles[index]).Id);
            Assert.Equal(index * 3, records.Read(recordHandles[index]).State);
            Assert.Equal(9_000_000L + index, counters.Read(counterHandles[index]));
        }

        Assert.Equal(records.AllocatedBytes + counters.AllocatedBytes, warehouse.Lake.AllocatedBytes);
    }

    private static long SetAndRead(DataShelf<Record> shelf, DataHandle handle, long value)
    {
        shelf.GetRef(handle).Id = value;
        return shelf.Read(handle).Id;
    }

    private static long ReadValue(DataShelf<Record> shelf, DataHandle handle) => shelf.Read(handle).Id;
    [Theory]
    [InlineData(64)]
    [InlineData(4096)]
    [InlineData(8192)]
    [InlineData(16384)]
    public void ByteShelf_ExactPageAndFirstSpillUseExpectedBuddyExtents(int pageSize)
    {
        using var warehouse = new DataWarehouse(pageSize, checked(pageSize * 4));
        using var exact = warehouse.CreateShelf<byte>(pageSize);
        using var spill = warehouse.CreateShelf<byte>(pageSize + 1);

        Assert.Equal((long)pageSize, exact.PayloadBytes);
        Assert.Equal((long)pageSize, exact.AllocatedBytes);
        Assert.Equal(pageSize + 1L, spill.PayloadBytes);
        Assert.Equal(pageSize * 2L, spill.AllocatedBytes);
        Assert.Equal(0, (long)exact.BaseAddress % pageSize);
        Assert.Equal(0, (long)spill.BaseAddress % pageSize);
        Assert.Equal(exact.AllocatedBytes + spill.AllocatedBytes, warehouse.Lake.AllocatedBytes);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(4096)]
    [InlineData(8192)]
    [InlineData(16384)]
    public void Int64Shelf_ExactPageAndFirstSpillUseExpectedBuddyExtents(int pageSize)
    {
        using var warehouse = new DataWarehouse(pageSize, checked(pageSize * 4));
        var recordsPerPage = pageSize / sizeof(long);
        using var exact = warehouse.CreateShelf<long>(recordsPerPage);
        using var spill = warehouse.CreateShelf<long>(recordsPerPage + 1);

        Assert.Equal((long)pageSize, exact.PayloadBytes);
        Assert.Equal((long)pageSize, exact.AllocatedBytes);
        Assert.Equal(pageSize + (long)sizeof(long), spill.PayloadBytes);
        Assert.Equal(pageSize * 2L, spill.AllocatedBytes);
        Assert.Equal(0, (long)exact.BaseAddress % pageSize);
        Assert.Equal(0, (long)spill.BaseAddress % pageSize);
        Assert.Equal(exact.AllocatedBytes + spill.AllocatedBytes, warehouse.Lake.AllocatedBytes);
    }


    [Fact]
    public void LakeInitialRegionAllocationFailureLeavesNoReservationAndAllowsRetry()
    {
        var nativeMemory = new FailFirstNativeMemory();
        using var lake = new DataLake(4096, 16384, nativeMemory);

        Assert.Throws<OutOfMemoryException>(() => lake.AllocateAligned(4096, 4096));

        Assert.Equal(1, nativeMemory.AllocationAttempts);
        Assert.Equal(0, nativeMemory.FreeAttempts);
        Assert.Equal(0, lake.RegionCount);
        Assert.Equal(0, lake.ReservedBytes);
        Assert.Equal(0, lake.AllocatedBytes);

        var allocation = lake.AllocateAligned(4096, 4096);
        Assert.Equal(2, nativeMemory.AllocationAttempts);
        Assert.Equal(1, lake.RegionCount);
        Assert.Equal(16384, lake.ReservedBytes);
        Assert.Equal(4096, lake.AllocatedBytes);

        lake.FreeAligned(allocation);
        Assert.Equal(0, lake.AllocatedBytes);
        lake.Dispose();

        Assert.Equal(1, nativeMemory.FreeAttempts);
        Assert.Equal(0, lake.RegionCount);
        Assert.Equal(0, lake.ReservedBytes);
    }

    private sealed class FailFirstNativeMemory : IDataLakeNativeMemory
    {
        public int AllocationAttempts { get; private set; }
        public int FreeAttempts { get; private set; }

        public nint AllocateAligned(nuint byteCount, nuint alignment)
        {
            AllocationAttempts++;
            return AllocationAttempts == 1
                ? 0
                : NativeDataLakeMemory.Instance.AllocateAligned(byteCount, alignment);
        }

        public void FreeAligned(nint address)
        {
            FreeAttempts++;
            NativeDataLakeMemory.Instance.FreeAligned(address);
        }
    }

}
