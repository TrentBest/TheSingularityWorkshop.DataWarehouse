# 03 — Handles, generations, and lifetime

## 00 Identity

A `DataHandle` is a compact, process-local identity for one incarnation of one slot in one shelf. It is not a pointer, persistent key, or domain identifier. It lets a shelf validate that a caller refers to the same live record lifetime that was originally allocated.

The handle contains three values: **Shelf ID** (the `DataShelf<T>` instance), **Slot** (the position within that shelf), and **Generation** (the current lifetime of that position).

## 01 Why a slot number is not enough

A slot index is reusable. If a caller retains only slot 12, frees its record, and later sees slot 12 allocated again, the index alone cannot distinguish the old record from the new one.

Generation tracking closes that gap:

1. A new shelf initializes each slot generation to 1.
2. Allocation returns a handle containing shelf ID, slot index, and current generation.
3. Freeing a live slot clears alive and dirty state, advances its generation, and returns the slot to the free stack.
4. A later allocation may reuse that slot, but it receives the advanced generation.
5. The old handle no longer validates.

A slot already at `int.MaxValue` is retired rather than wrapped. This prevents an ancient handle from becoming valid again through integer rollover, at the cost of permanently removing that exhausted slot from reuse.

## 02 Validation and access

Validation checks that the shelf is not disposed, the shelf ID matches, the slot is within capacity, the generation matches, and the alive bit is set.

A valid handle resolves without a dictionary lookup:

`address = shelfBase + slot × sizeof(T)`

The algorithmic validation path is O(1), not a latency guarantee. It still performs field and metadata reads.

- `GetRef(handle)` returns mutable access and marks the slot dirty before exposing the ref.
- `Read(handle)` returns a read-only ref without marking the slot dirty.
- `TryGetHandle(slot, out handle)` resolves a currently live slot index to its current generation-checked identity.

## 03 Handles and growth

`EnsureCapacity(minimumCapacity)` replaces the shelf's contiguous page run with a larger one. It copies record bytes and side-band metadata while preserving shelf identity, existing slot indexes and generations, alive/dirty bits, and live payloads. Existing handles therefore remain valid after supported growth.

That guarantee does **not** extend to refs or raw addresses. Refs returned by `GetRef` or `Read`, the `BaseAddress` value, and pointers derived from it refer to the old allocation. They become invalid after growth. The caller must quiesce all access and stop using outstanding refs and pointers before growth begins.

This is a caller-enforced lifetime boundary. The library cannot discover every escaped managed ref or copied native address.

## 04 Disposal and ownership

A shelf owns its current page-run allocation and managed slot metadata. The lake owns the backing region containing that run. The warehouse tracks shelves created through its factory.

Normal aggregate shutdown is:

1. `DataWarehouse.Dispose()` prevents new shelf creation.
2. The warehouse disposes registered shelves in reverse creation order.
3. Each shelf returns its page run once and unregisters from the warehouse.
4. The warehouse disposes the lake.
5. The lake releases its regions when no outstanding allocations remain.

Directly disposing the publicly exposed lake while shelves remain alive closes it to new allocations, but does not immediately free memory still owned by those shelves. Existing shelves can continue to use and return their allocations; the final return allows the disposed lake to release its regions.

A disposed shelf's `BaseAddress` reports zero. A previously copied address remains a stale pointer; no safety is added to copies held by callers.

## 05 Domain identity belongs above the handle

Handles are unsuitable as application identity. They are process-local, tied to a shelf lifetime, and may become invalid when the record is freed. A consumer should keep its own stable domain ID and map that ID to the current DataWarehouse handle.

Do not serialize handles, expose shelf IDs as business IDs, or use raw addresses as identity. Persistence, stable identity, authorization, and recovery belong to a higher-level system.

## 06 Verification map

The implementation contract is exercised by tests for cross-shelf rejection; default, out-of-range, stale, and non-live rejection; generation advancement and exhaustion; dirty-slot-to-handle resolution; handle and payload preservation across growth; and shelf/warehouse disposal behavior.

See [DataHandle](../api/DataHandle.md), [DataShelf](../api/DataShelf.md), [DataWarehouse](../api/DataWarehouse.md), and [Verification and Invariants](../Verification-and-Invariants.md).

## 07 Boundaries

DataWarehouse does not provide durable handles, object identity, a key/value index, transactions, serialization, persistence, or authorization. Generation tracking prevents stale in-process slot reuse from being mistaken for the current slot lifetime; it is not a security feature or a cross-process identity scheme.

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
