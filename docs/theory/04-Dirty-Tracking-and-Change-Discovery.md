# 04 — Dirty tracking and change discovery

## 00 Identity

Each `DataShelf<T>` owns two side-band bitmaps:

- **Alive** — whether a slot currently contains an allocated record.
- **Dirty** — whether a live slot is currently marked for downstream processing or acknowledgement.

Each bit represents one slot. The bitmaps are separate from `T`, so storage-control state does not become part of the record author's unmanaged payload layout.

## 01 Why track state outside the record

Embedding allocator flags or processing markers in every record couples the payload schema to the storage engine. Side-band tracking keeps those concerns separate.

For a shelf of capacity `N`, each bitmap uses `ceil(N / 64)` 64-bit words. Alive and dirty counters expose current counts without requiring a full bitmap scan for each count query. These counters and bitmaps are mutable shelf state; they are not independently synchronized for concurrent access.

## 02 State transitions

| Operation | Alive state | Dirty state | Meaning |
|---|---|---|---|
| Shelf creation | clear | clear | Every slot begins unallocated and clean |
| `TryAllocate` | set | set | A slot becomes live and is marked for processing |
| `GetRef` | unchanged | set | Requesting mutable access marks the slot dirty |
| `Read` | unchanged | unchanged | Read-only access does not request change processing |
| `MarkClean` | unchanged | clear | Acknowledge the slot's current dirty mark |
| `TryFree` | clear | clear | Remove the live record and advance its generation |
| Slot reuse | set | set | A new record lifetime starts dirty |

The dirty bit is set when mutable access is requested, before the ref is returned. The library cannot observe writes made later through that ref. Dirty therefore means **mutable access was requested and has not been acknowledged**, not that the library maintains a write journal or identifies every changed byte.

Calling `MarkClean` is an acknowledgement by the consumer. It does not prove that downstream work completed, and it does not create a transaction or delivery guarantee.

## 03 Discovering dirty work

`CopyDirtySlots(destination)` scans the dirty bitmap and copies slot indexes into caller-provided memory. It does not allocate a result collection, return handles, clear dirty bits, or create a stable snapshot.

The destination controls how many indexes can be returned. If the buffer fills before the scan ends, only the indexes copied so far are returned. A consumer should size or repeat discovery according to its own processing policy.

Each copied index is only a candidate at the time it was observed. Resolve it with `TryGetHandle(slot, out handle)` before processing. That produces the current live generation-checked handle. The consumer must still obey the shelf's external synchronization contract between discovery and use.

A typical single-owner processing sequence is:

1. Copy dirty slot indexes into caller-owned storage.
2. Resolve each index with `TryGetHandle`.
3. Read or mutate the record through its current handle.
4. Acknowledge the record with `MarkClean` after the consumer's processing policy says it is complete.

This assumes one owner or external synchronization. If another actor mutates, frees, or reuses a slot between enumeration and acknowledgement, the consumer needs a higher-level coordination policy. The shelf does not promise a transactional snapshot.

## 04 Complexity and memory

The dirty bitmap contains `ceil(N / 64)` words. `CopyDirtySlots` scans bitmap words and emits indexes until the destination fills or the scan completes. Its cost depends on bitmap words scanned and indexes emitted; it is not O(1) with respect to shelf capacity.

Each alive or dirty bitmap requires approximately `ceil(N / 64) × 8` bytes of element storage. `DataShelf<T>.MetadataBytes` reports the element storage for both integer arrays and both bitmap arrays, but excludes CLR object/array headers and allocator metadata.

The counters make `AliveCount` and `DirtyCount` direct reads, while transitions maintain those counters. This is explicit in-memory state bookkeeping, not a background change-discovery service.

## 05 Growth and preservation

`EnsureCapacity` copies both bitmaps and preserves existing alive/dirty state for every prior slot. New slots begin with generation 1 and clear alive/dirty bits, and are added to the free-slot stack.

Growth relocates the payload allocation and requires quiescent access. Handles survive supported growth; refs and raw addresses do not.

## 06 Verification map

The current suite covers allocation setting alive/dirty state; mutable access marking dirty; read-only access preserving clean state; repeated mutable access and cleaning without double-counting; freeing clearing both states; dirty enumeration into empty, undersized, and exact-size destinations; bitmap word-boundary capacities 63, 64, 65, 127, 128, and 129; resolving dirty indexes to current handles; and preserving bitmap state across growth.

See [Verification and Invariants](../Verification-and-Invariants.md), [DataShelf API contract](../api/DataShelf.md), and [DataShelf lifecycle](../UML/DataShelf-Lifecycle.md).

## 07 Boundaries

Dirty tracking is not an event stream, write-ahead log, subscription system, work queue, durable change feed, or proof of downstream completion. It is a compact in-memory marker that a consumer can inspect and acknowledge under an explicit ownership and synchronization policy.

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
