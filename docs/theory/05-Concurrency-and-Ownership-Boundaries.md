# 05 — Concurrency and ownership boundaries

## 00 Identity

DataWarehouse supports concurrent work across independently owned shelves, but it does not make a single shelf safe for concurrent mutation. Its synchronization boundary is intentionally split:

- `DataLake` serializes backing-region allocation, reclamation, accounting, and disposal.
- Each `DataShelf<T>` owns its record slots and side-band metadata without a per-record lake lock.
- Callers coordinate shared access to a shelf and quiesce all access before relocation or disposal.

This design keeps allocator coordination away from ordinary record access while making ownership responsibilities explicit.

## 01 Independent shelves

Separate shelves can be created, used, and disposed by independent workers. Their record metadata is separate; requests for backing page runs pass through the lake's allocation gate.

The warehouse also protects its shelf-registration list. Shelf creation and aggregate disposal coordinate through the warehouse gate, and a shelf created during a disposal race is returned before creation fails. Individually disposed shelves unregister so the warehouse does not retain every shelf ever created.

These guarantees concern independent shelf lifecycles. They do not imply that two workers can safely mutate the same shelf.

## 02 The shared-shelf boundary

A shelf's free-slot stack, generation array, alive bitmap, dirty bitmap, and counters are ordinary mutable state. Operations such as allocation, freeing, mutable access, cleaning, and dirty enumeration can interact with those structures.

No internal lock makes a returned ref safe for arbitrary concurrent use. In particular:

- A mutable ref can be written after `GetRef` returns.
- A read-only ref can remain in use after `Read` returns.
- Dirty enumeration does not produce an atomic snapshot.
- A slot can be freed and reused after a caller observes its index unless the caller coordinates the lifecycle.
- A caller can retain a raw address independently of the method that returned it.

Use one owner per shelf, partition work across independent shelves, or provide external synchronization at the application layer. Do not infer lock-free or thread-safe mutation from the fact that the lake itself uses a lock.

## 03 Quiescent operations

Two operations change the lifetime of memory that callers may have observed:

### Capacity growth

`EnsureCapacity` allocates a replacement page run, copies payload and metadata, commits the new allocation, and returns the old page run. Existing handles survive, but all refs and raw addresses obtained before growth become invalid.

The caller must stop all workers using the shelf and ensure every outstanding ref and pointer is no longer in use before growth begins.

### Disposal

Shelf disposal returns its page run to the lake. No ref or raw address into that allocation may be used after disposal. Aggregate warehouse disposal disposes registered shelves before closing the lake.

A lake disposed directly while shelves remain active rejects new allocations but retains backing regions until those shelves return their allocations. This deferred release protects outstanding owners; it does not authorize continued use after an individual shelf has been disposed.

## 04 Ownership topology

The responsibilities are deliberately layered:

| Owner | Synchronization responsibility | Does not synchronize |
|---|---|---|
| DataWarehouse | Shelf registration and aggregate disposal coordination | Record reads/writes |
| DataLake | Region allocation, reclamation, accounting, and lake disposal | Shelf slot operations |
| DataShelf<T> | No shared-mutation lock; caller owns coordination | Escaped refs and raw pointers |
| Consumer/application | Shared-shelf policy, worker quiescence, stable domain identity | Native region allocator internals |

A consumer should assign stable application identity outside the storage handle and define who may allocate, mutate, enumerate, clean, free, grow, or dispose each shelf.

## 05 Verification map

The current verification plan records tests for parallel creation/disposal of independent shelves and a warehouse-disposal-versus-shelf-creation race. It also records remaining gaps: higher-contention long-duration soak tests, deterministic fault injection, and broader platform/alignment matrices.

See [Verification and Invariants](../Verification-and-Invariants.md), [DataWarehouse contract](../api/DataWarehouse.md), [DataLake contract](../api/DataLake.md), and [DataShelf contract](../api/DataShelf.md).

## 06 Boundaries

DataWarehouse does not provide shared-shelf thread safety, lock-free mutation, worker scheduling, transactions, atomic dirty snapshots, or automatic lifetime tracking for escaped refs. Those policies belong to the consumer that owns the workload.

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
