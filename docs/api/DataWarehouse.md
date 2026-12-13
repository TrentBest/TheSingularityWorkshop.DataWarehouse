<p align="center"><a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize"><img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" /></a></p>

# DataWarehouse — aggregate ownership and factory contract

## 00 — Identity

`DataWarehouse` is the aggregate owner and factory for a shared `DataLake` and the typed `DataShelf<T>` instances created from it. It provides one place to configure backing-region geometry, create shelves, observe active shelf ownership, and dispose the storage domain in a defined order.

It is not a record query engine, object database, transaction manager, or persistence boundary.

## 01 — What

The warehouse coordinates three ownership layers:

- The lake owns native backing regions and the page allocator that suballocates them.
- A shelf owns one active page-run allocation plus its managed slot metadata.
- The warehouse coordinates the lifetime of all shelves created through its factory.

## 02 — Why

Keeping these responsibilities separate allows several typed shelves to share backing regions without making the lake understand record types or the warehouse manage individual slots. It also makes shutdown order explicit: shelves return their page runs before the lake releases native regions.

## 03 — How

### Construction

```csharp
using var warehouse = new DataWarehouse(
    defaultPageSize: 4096,
    defaultRegionSize: 4 * 1024 * 1024);
```

The constructor creates a `DataLake` using the supplied geometry. The lake is the canonical validator for page and region constraints.

### Public properties

| Member | Contract |
|---|---|
| `Lake` | Shared `DataLake` owned by this warehouse |
| `DefaultPageSize` | Default page alignment passed to new shelves |
| `DefaultRegionSize` | Normal backing-region size configured for the lake |
| `ShelfCount` | Number of shelves currently registered for aggregate disposal |

`ShelfCount` is the active ownership count, not the total number of shelves ever created. Individually disposed shelves unregister immediately.

### CreateShelf<T>

```csharp
DataShelf<T> CreateShelf<T>(int capacity, int? pageSize = null)
    where T : unmanaged;
```

Creates a typed shelf using the shared lake. The optional `pageSize` overrides the warehouse default for that shelf. The generic constraint ensures every record has an unmanaged, fixed-size representation.

The warehouse rejects creation after disposal. Shelf construction happens before registration; registration is protected by the warehouse ownership gate. If disposal wins the race, the newly created shelf is disposed before the exception is returned. If registration itself fails, the shelf returns its page run to the lake before the failure propagates.

### Disposal

`Dispose` is idempotent. It closes the warehouse to new shelf creation, disposes registered shelves in reverse creation order, and then disposes the lake.

The order matters: shelves return their page-run allocations before the lake releases its native regions. Individually disposed shelves have already unregistered and are not retained in the ownership list.

### Ownership lifecycle

```mermaid
sequenceDiagram
    participant Client
    participant Warehouse as DataWarehouse
    participant Lake as DataLake
    participant Shelf as DataShelf<T>

    Client->>Warehouse: CreateShelf<T>(capacity)
    Warehouse->>Shelf: construct with shared lake
    Shelf->>Lake: AllocateAligned(payload, alignment)
    Lake-->>Shelf: page-run allocation
    Warehouse->>Warehouse: register shelf
    Warehouse-->>Client: typed shelf

    opt Individual shelf disposal
        Client->>Shelf: Dispose()
        Shelf->>Lake: FreeAligned(allocation)
        Shelf->>Warehouse: unregister ownership node
    end

    Client->>Warehouse: Dispose()
    Warehouse->>Warehouse: reject future creation
    loop Remaining registered shelves, newest first
        Warehouse->>Shelf: Dispose()
        Shelf->>Lake: FreeAligned(allocation)
    end
    Warehouse->>Lake: Dispose()
    Lake->>Lake: release regions when no allocations remain
```

## 04 — See it in a minute

```csharp
struct AgentState
{
    public int Mode;
    public float X;
}

using var warehouse = new DataWarehouse();
var agents = warehouse.CreateShelf<AgentState>(capacity: 256);
var telemetry = warehouse.CreateShelf<float>(capacity: 1024, pageSize: 8192);

Console.WriteLine(warehouse.ShelfCount); // 2

agents.TryAllocate(out var agent);
agents.GetRef(agent).Mode = 1;

// Disposing one shelf immediately unregisters it.
telemetry.Dispose();
Console.WriteLine(warehouse.ShelfCount); // 1

// The warehouse disposes remaining shelves, then closes the shared lake.
```

The exact allocation and reclamation behavior is verified in the DataLake and DataShelf contract tests, plus [dedicated warehouse ownership lifecycle tests](../../tests/TheSingularityWorkshop.DataWarehouse.Tests/DataWarehouseOwnershipTests.cs). These tests assert active `ShelfCount` transitions, immediate unregistration, idempotent disposal, aggregate shutdown, and zero outstanding native allocation/reservation accounting. The broader `DataShelfTests.cs` suite also verifies mixed unmanaged record types sharing one lake, distinct 4 KiB/8 KiB shelf alignment, cross-type handle rejection, and isolation of the untouched shelf while its neighbor grows.

## 05 — Choose your next step

- [Architecture and complete domain model](../Architecture-and-Domain.md) — ownership topology and responsibility boundaries
- [DataLake contract](DataLake.md) — native regions, buddy allocation, accounting, and deferred disposal
- [DataShelf contract](DataShelf.md) — slot operations, handles, dirty state, growth, and lifetime
- [Verification and invariants](../Verification-and-Invariants.md) — current evidence and remaining verification gaps

## Limits and concurrency

The warehouse serializes its own shelf registration and aggregate disposal. The lake serializes region allocation and reclamation. These locks do not make an individual shelf safe for concurrent mutation. Callers must externally coordinate access to a shared shelf, and must quiesce all refs and raw addresses before capacity growth or disposal.

The warehouse does not own consumer identity, authorization, provenance, persistence policy, serialization, schema evolution, transactions, or domain-specific workflows.

<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
