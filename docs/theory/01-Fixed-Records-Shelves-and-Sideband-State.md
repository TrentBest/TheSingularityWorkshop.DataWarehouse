# 01 — Fixed Records, Shelves, and Side-Band State

**Evidence status:** Source-checked and test-verified against DataWarehouse development commit [`e0b3adaf9f73249ccf277b98d2f15315dad34dbf`](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/e0b3adaf9f73249ccf277b98d2f15315dad34dbf). The chapter explains the current implementation; it does not claim that this design is universally faster than managed collections.

## 01 — What: the problem of many small, regularly shaped records

Imagine a simulation maintaining hundreds of thousands of agents. Each agent has the same fields: a mode, a position, a velocity, and a few flags. The application repeatedly asks questions such as:

- Which slots currently contain agents?
- Which agents changed since the previous processing pass?
- Can a record be found directly from a compact reference?
- Can storage be expanded without changing the identity of existing records?

A general object collection can answer these questions, but its object and collection model may introduce indirection and per-object overhead. A dictionary can resolve keys, but a hash lookup is a different operation from calculating an address from a slot number. Those trade-offs may be entirely acceptable for many workloads. DataWarehouse explores a narrower alternative for fixed-layout, unmanaged records.

A **shelf** is a contiguous sequence of fixed-size slots for one record type. A **slot** is one position in that sequence. A **handle** identifies a live slot using shelf identity, slot index, and generation. A **lake** owns page-aligned native memory and assigns page runs to shelves.

The warehouse analogy is useful for ownership: the lake owns backing regions; shelves own allocations within those regions; slots hold payloads. It stops being literal at the memory boundary. A shelf is not a durable file, and a handle is not a human or business identity.

## 02 — Why: keep payload layout separate from lifecycle metadata

A record's domain payload and the store's bookkeeping answer different questions.

- Payload answers: *what values does this record contain?*
- Alive state answers: *does this slot currently represent an allocated record?*
- Dirty state answers: *has this slot been marked as changed since it was last acknowledged?*
- Generation answers: *is this handle referring to the current incarnation of this slot?*

Embedding all of this state in every caller-defined record would couple the payload layout to one storage implementation. DataWarehouse instead keeps alive and dirty state in separate bitmaps and keeps generation and free-slot information in managed side arrays.

This is a deliberate trade-off, not free metadata. The current shelf uses an `int[]` free-slot stack, an `int[]` generation table, and two `ulong[]` bitmaps. The implementation exposes `MetadataBytes` as the element storage occupied by those arrays; that diagnostic excludes CLR object/array headers and the allocator's own collections.

For capacity (N), the current side-array element footprint is:

[
8N + 16leftlceil rac{N}{64} ightceil 	ext{ bytes}
]

The first term is two 32-bit integer arrays per slot. The second is two 64-bit bitmap words per 64 slots. This formula describes array elements only; it is not the total managed heap cost.

## 03 — How: resolve a slot and track its state

For a valid slot index (i), the payload address is calculated as:

[
	ext{address}(i) = 	ext{shelfBase} + i 	imes operatorname{sizeof}(T)
]

The algorithm does not need a per-record object lookup. A handle is validated against the shelf's process-local ID, slot bounds, generation table, and alive bitmap before the shelf exposes a reference.

Allocation pops an index from the free-slot stack, sets its alive and dirty bits, increments the live/dirty counts as needed, clears the slot's payload bytes, and returns a handle with the slot's current generation. Mutable `GetRef` access marks a live slot dirty before returning a mutable reference. Read-only `Read` access validates the handle without changing the dirty bit. `MarkClean` clears a dirty bit, and `TryFree` clears alive/dirty state before advancing the generation and returning the slot to the free stack.

A generation is never allowed to wrap. When a slot reaches `int.MaxValue`, freeing it retires that slot rather than placing it back on the free stack. This prevents an old handle from becoming valid again because a finite counter wrapped around.

## 04 — See it in a minute: a small record lifecycle

The following is a runnable shape of the public API. It assumes a .NET 10 project referencing the DataWarehouse project.

```csharp
using TheSingularityWorkshop.DataWarehouse;

public struct AgentState
{
    public int Mode;
    public float X;
    public float Y;
}

using var warehouse = new DataWarehouse();
using var agents = warehouse.CreateShelf<AgentState>(capacity: 1024);

if (!agents.TryAllocate(out var agent))
    throw new InvalidOperationException("No free slot.");

agents.GetRef(agent).Mode = 2;       // Mutable access marks the slot dirty.
agents.GetRef(agent).X = 12.5f;

ref readonly var snapshot = ref agents.Read(agent);
Console.WriteLine(snapshot.Mode);

agents.MarkClean(agent);             // The consumer acknowledges the update.
agents.TryFree(agent);               // The slot is reclaimed; this handle becomes stale.
```

The example demonstrates the API sequence, not a benchmark. The simplest verification command from the repository root is:

```sh
dotnet test tests/TheSingularityWorkshop.DataWarehouse.Tests/TheSingularityWorkshop.DataWarehouse.Tests.csproj -c Release
```

## 05 — Implementation mapping

| Concept | Implementation | Verification |
|---|---|---|
| Typed contiguous shelf | `DataShelf<T>` | `DataShelfTests` |
| Slot payload address | `DataShelf<T>.GetRef` / `Read` | read/write and growth-preservation tests |
| Alive and dirty bitmaps | `_alive` / `_dirty` | allocation, clean, free, and dirty-enumeration tests |
| Free-slot reuse | `_freeSlots` / `TryAllocate` / `TryFree` | reuse and exhaustion tests |
| Stale-handle rejection | `DataHandle` and `_generations` | generation-reuse and generation-exhaustion tests |
| Shared native ownership | `DataLake` and `DataLakeRegion` | `DataLakeContractTests` and allocator lifecycle tests |

See the [DataShelf API contract](../api/DataShelf.md), [DataHandle contract](../api/DataHandle.md), and [DataLake contract](../api/DataLake.md) for exact behavior and caveats.

## 06 — Worked reasoning: what happens when a slot is freed?

Suppose slot 12 has generation 4 and is alive.

1. The handle `(shelfId, 12, 4)` passes validation because the shelf ID matches, slot 12 is in range, the generation is 4, and its alive bit is set.
2. `TryFree` clears the alive bit and, if necessary, the dirty bit. The live and dirty counters are adjusted.
3. The generation advances to 5.
4. Slot 12 returns to the free-slot stack.
5. The next allocation may reuse slot 12, but the new handle carries generation 5. The previous generation-4 handle is stale.

The handle is therefore a temporary, process-local access token, not a durable identity. Consumers must keep their own stable domain IDs and map them to current handles as appropriate.

## 07 — Evidence and limits

The source and tests establish the current implementation details above. The development commit named at the top passed the repository's Linux and Windows test jobs and Sith Policy workflow. The added lake contract tests cover shared-region accounting, deferred release while allocations remain outstanding, shelf growth accounting, and page-run reuse.

The design does **not** promise:

- thread-safe concurrent mutation of one shelf;
- safe continued use of a `ref T` after growth or disposal;
- safety for raw addresses obtained through `BaseAddress` beyond the caller-enforced lifetime and bounds;
- persistence, crash recovery, serialization, variable-sized records, compaction, or GPU interop;
- lower wall-clock latency for every workload.

Capacity growth replaces the shelf's page run. Existing handles and copied payload/state are preserved, but all previously obtained references and raw addresses must be treated as invalid. Callers must quiesce access during growth. The allocation/free boundary is serialized by the lake; that does not make record operations on a shared shelf safe for concurrent writers.

The current benchmark workflow is being updated to measure the exact source revision named above. Until that run completes and its reports are inspected, no current allocator performance conclusion should be drawn from the historical benchmark artifact.

## 08 — Practice and assessment

1. Why are alive and dirty state separate concepts? Give an example where a live record is clean.
2. If a freed slot is reused without advancing its generation, what stale-reference failure becomes possible?
3. Calculate the side-array element footprint for a shelf with 1,000 slots. Why is that not the complete managed-memory cost?
4. Which lifetime assumptions must hold while a caller uses a mutable reference returned by `GetRef`?
5. Design a benchmark that compares a dictionary lookup with a shelf read without pretending the two operations have identical semantics.

**Exercise:** extend the sample with two agents. Clean the first, leave the second dirty, copy dirty slot indexes into a caller-provided `Span<int>`, and verify that only the second slot is returned. Then free and reallocate the second slot and confirm that the old handle is rejected.

## 09 — Further reading

- [Theory learning path](README.md)
- [Architecture and domain model](../Architecture-and-Domain.md)
- [Verification and invariants](../Verification-and-Invariants.md)
- [DataShelf lifecycle sequence](../UML/DataShelf-Lifecycle.md)
- [Benchmark laboratory and measurement catalog](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse)
- [DataWarehouse source](../../src/TheSingularityWorkshop.DataWarehouse/)

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
