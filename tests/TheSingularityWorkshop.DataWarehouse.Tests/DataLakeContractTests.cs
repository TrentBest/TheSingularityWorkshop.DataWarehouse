using TheSingularityWorkshop.DataWarehouse;
using Xunit;

namespace TheSingularityWorkshop.DataWarehouse.Tests;

public sealed class DataLakeContractTests
{
    private struct SmallRecord
    {
        public long Id;
        public int State;
    }

    [Fact]
    public void NativeRegionAllocationFailure_LeavesLakeUnchangedAndDoesNotFreeUnownedMemory()
    {
        var nativeMemory = new FailingNativeMemory();
        using var lake = new DataLake(4096, 16384, nativeMemory);

        Assert.Throws<OutOfMemoryException>(() =>
            lake.AllocateAligned((nuint)4096, (nuint)4096));

        Assert.Equal(1, nativeMemory.AllocationAttempts);
        Assert.Equal(0, nativeMemory.FreeAttempts);
        Assert.Equal(0, lake.RegionCount);
        Assert.Equal(0, lake.ReservedBytes);
        Assert.Equal(0, lake.AllocatedBytes);
    }

    private sealed class FailingNativeMemory : IDataLakeNativeMemory
    {
        public int AllocationAttempts { get; private set; }
        public int FreeAttempts { get; private set; }

        public nint AllocateAligned(nuint byteCount, nuint alignment)
        {
            AllocationAttempts++;
            return 0;
        }

        public void FreeAligned(nint address) => FreeAttempts++;
    }

    [Fact]
    public void SharedRegion_AccountsForMultipleShelvesAndReleasesAfterFinalLakeDisposal()
    {
        var warehouse = new DataWarehouse();
        var first = warehouse.CreateShelf<SmallRecord>(32);
        var second = warehouse.CreateShelf<SmallRecord>(64);

        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(warehouse.Lake.AllocatedBytes, first.AllocatedBytes + second.AllocatedBytes);
        Assert.Equal(warehouse.Lake.ReservedBytes, warehouse.Lake.AllocatedBytes + warehouse.Lake.FreeBytes);
        Assert.True(warehouse.Lake.FreeBytes > 0);

        first.Dispose();
        Assert.Equal(second.AllocatedBytes, warehouse.Lake.AllocatedBytes);
        Assert.Equal(1, warehouse.Lake.RegionCount);

        second.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.True(warehouse.Lake.ReservedBytes > 0);
        Assert.Equal(1, warehouse.Lake.RegionCount);

        warehouse.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, warehouse.Lake.ReservedBytes);
        Assert.Equal(0, warehouse.Lake.RegionCount);
    }

    [Fact]
    public void LakeDisposal_DefersRegionReleaseUntilEveryShelfReturnsItsAllocation()
    {
        var warehouse = new DataWarehouse();
        var first = warehouse.CreateShelf<SmallRecord>(8);
        var second = warehouse.CreateShelf<SmallRecord>(16);
        var reservedBeforeClose = warehouse.Lake.ReservedBytes;

        warehouse.Lake.Dispose();

        Assert.True(warehouse.Lake.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => warehouse.CreateShelf<SmallRecord>(1));
        Assert.Equal(reservedBeforeClose, warehouse.Lake.ReservedBytes);
        Assert.True(warehouse.Lake.AllocatedBytes > 0);

        first.Dispose();
        Assert.True(warehouse.Lake.AllocatedBytes > 0);
        Assert.Equal(reservedBeforeClose, warehouse.Lake.ReservedBytes);

        second.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, warehouse.Lake.ReservedBytes);
        Assert.Equal(0, warehouse.Lake.RegionCount);

        warehouse.Dispose();
    }

    [Fact]
    public void ShelfGrowth_ReplacesItsPageRunWithoutLeakingLakeAccounting()
    {
        using var warehouse = new DataWarehouse();
        using var shelf = warehouse.CreateShelf<SmallRecord>(8);

        Assert.True(shelf.TryAllocate(out var handle));
        shelf.GetRef(handle).Id = 42;
        shelf.GetRef(handle).State = 7;

        shelf.EnsureCapacity(4096);

        Assert.Equal(4096, shelf.Capacity);
        Assert.Equal(42, shelf.Read(handle).Id);
        Assert.Equal(7, shelf.Read(handle).State);
        Assert.Equal(shelf.AllocatedBytes, warehouse.Lake.AllocatedBytes);
        Assert.Equal(warehouse.Lake.ReservedBytes, warehouse.Lake.AllocatedBytes + warehouse.Lake.FreeBytes);

        shelf.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void ReturnedPageRuns_AreReusedBeforeAnotherRegionIsReserved()
    {
        using var warehouse = new DataWarehouse();
        var first = warehouse.CreateShelf<SmallRecord>(32);
        var reservedBytes = warehouse.Lake.ReservedBytes;

        first.Dispose();
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);

        using var second = warehouse.CreateShelf<SmallRecord>(32);

        Assert.Equal(1, warehouse.Lake.RegionCount);
        Assert.Equal(reservedBytes, warehouse.Lake.ReservedBytes);
        Assert.Equal(second.AllocatedBytes, warehouse.Lake.AllocatedBytes);
    }
}
