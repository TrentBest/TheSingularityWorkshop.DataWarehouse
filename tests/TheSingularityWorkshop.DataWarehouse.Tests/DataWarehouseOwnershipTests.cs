using TheSingularityWorkshop.DataWarehouse;
using Xunit;

namespace TheSingularityWorkshop.DataWarehouse.Tests;

public sealed class DataWarehouseOwnershipTests
{
    private struct Record
    {
        public long Id;
        public int State;
    }

    [Fact]
    public void ShelfCountTracksOnlyLiveRegisteredShelvesAcrossIndividualAndAggregateDisposal()
    {
        var warehouse = new DataWarehouse(defaultRegionSize: 16 * 1024);
        var first = warehouse.CreateShelf<Record>(2);
        var second = warehouse.CreateShelf<Record>(3);
        var third = warehouse.CreateShelf<Record>(4);

        Assert.Equal(3, warehouse.ShelfCount);
        Assert.True(warehouse.Lake.AllocatedBytes > 0);

        second.Dispose();

        Assert.Equal(2, warehouse.ShelfCount);
        Assert.Equal(first.AllocatedBytes + third.AllocatedBytes, warehouse.Lake.AllocatedBytes);

        // Unregistration and native release are both idempotent.
        second.Dispose();
        Assert.Equal(2, warehouse.ShelfCount);

        warehouse.Dispose();

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
        Assert.Equal(0, warehouse.Lake.ReservedBytes);
        Assert.Throws<ObjectDisposedException>(() => first.TryAllocate(out _));
        Assert.Throws<ObjectDisposedException>(() => third.TryAllocate(out _));
        Assert.Throws<ObjectDisposedException>(() => warehouse.CreateShelf<Record>(1));

        // Disposing shelves after aggregate shutdown is harmless.
        first.Dispose();
        third.Dispose();
        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);
    }

    [Fact]
    public void IndividuallyDisposedShelfDoesNotRemainInWarehouseOwnershipList()
    {
        using var warehouse = new DataWarehouse();

        var shelf = warehouse.CreateShelf<Record>(8);
        Assert.Equal(1, warehouse.ShelfCount);

        shelf.Dispose();

        Assert.Equal(0, warehouse.ShelfCount);
        Assert.Equal(0, warehouse.Lake.AllocatedBytes);

        var replacement = warehouse.CreateShelf<Record>(8);
        Assert.Equal(1, warehouse.ShelfCount);
        replacement.Dispose();
        Assert.Equal(0, warehouse.ShelfCount);
    }
}
