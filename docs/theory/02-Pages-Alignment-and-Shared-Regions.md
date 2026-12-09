# 02 — Pages, alignment, and shared regions

> **Chapter status:** Source-checked and allocator contract tests verified at DataWarehouse development commit [`e0b3adaf9f73249ccf277b98d2f15315dad34dbf`](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/e0b3adaf9f73249ccf277b98d2f15315dad34dbf).
>
> This chapter explains the current implementation. It is not a benchmark report, an operating-system virtual-memory specification, or a claim that the allocator has fixed latency.

## 1. The problem: many shelves, one backing store

A typed shelf needs a contiguous address range: its slot at index `i` is addressed from one base pointer plus `i × sizeof(T)`. Allocating every shelf as an independent native block is simple, but it makes the shelf itself the unit of native allocation and gives the lake little opportunity to reuse space between shelves.

DataWarehouse instead separates two responsibilities:

- **DataLake** owns native backing regions and allocates/reclaims page runs within them.
- **DataShelf<T>** owns one typed slot space and its side-band metadata; it receives one contiguous page run from the lake.

Several shelves can therefore occupy different blocks in the same region. The lake does not know the record type, slot count, handle, or dirty state.

**Implementation:** `DataLake`, `DataLakeRegion`, and `DataLakeAllocation` in `src/TheSingularityWorkshop.DataWarehouse/`.

## 2. Page size is an allocation unit, not a promise about the OS

The lake is configured with a base `PageSize` and a normal `RegionSize`.

- The default base page size is 4,096 bytes.
- The default normal region size is 4 MiB.
- Both values must be powers of two.
- The region size must be at least one page and an exact multiple of the page size.
- The implementation permits a minimum page size of 64 bytes.

Here, *page* means the allocator's configurable unit. It should not be read as a promise that the value equals the host operating system's virtual-memory page size. The region is obtained through `NativeMemory.AlignedAlloc`; DataWarehouse does not currently expose OS reserve/commit, NUMA placement, page locking, or device registration.

A shelf may request a larger alignment. The lake uses the greater of the requested alignment and its base page size, then reserves a sufficiently large buddy block to satisfy both the payload extent and that alignment.

## 3. Regions and buddy blocks

A region is one aligned native allocation divided into a power-of-two number of base pages. Its free space is represented by one free-block set per buddy order.

For a region with 1,024 pages, the largest block is order 10 (1,024 pages); order 0 represents one page, order 1 represents two pages, order 2 represents four pages, and so on.

The allocator rounds the request upward:

1. Convert payload bytes to the number of pages required, rounding up.
2. Convert the requested alignment to an equivalent page count, also rounding up.
3. Take the larger of those two page counts.
4. Find the smallest power-of-two block that covers that count.
5. Search the region's free lists from that order upward for a block.

The requested payload is not padded record-by-record. Only the shelf's overall page-run extent is rounded. A record can cross a page boundary, and a buddy block can contain unused bytes beyond the logical payload.

## 4. Splitting a larger block

If the smallest suitable free block is larger than the request, the allocator splits it in half repeatedly. At each split, one half remains the candidate allocation and the other half is returned to the free list at the next smaller order.

For example, a request for three pages needs a four-page block:

```text
Free block: 8 pages
       /             \\
   4 pages         4 pages
   /    \\
2 pages  2 pages
       /    \\
   1 page  1 page
```

The selected allocation is the smallest power-of-two block that covers the request; the unselected buddies remain available. The implementation's block starts are aligned to their block extent in page units. The region base is aligned to the region extent, so the resulting block start preserves the requested power-of-two alignment.

The allocator searches existing regions first. If none can satisfy the request, the lake creates a new region whose page count is the next power of two large enough for the normal region size, the payload, and the alignment requirement. Oversized shelves can therefore receive a dedicated larger region.

## 5. Freeing and coalescing

A shelf returns the exact allocation token it received. The token identifies the region, starting page, buddy order, pointer, and allocated byte extent.

The region verifies that the start-page/order pair is currently allocated. It then:

1. Removes that allocation from the active-allocation map.
2. Computes the block's buddy at the same order.
3. If that buddy is free, removes it and merges the two blocks into their parent.
4. Repeats at the next order until the buddy is not free or the region's maximum order is reached.
5. Adds the resulting merged block to the appropriate free list.

Coalescing matters because total free bytes alone do not describe whether a large contiguous request can be served. Several small free blocks may add up to a large byte count without forming one suitable buddy block.

## 6. Reuse, accounting, and disposal

The lake reports three byte totals:

| Property | Meaning |
|---|---|
| `AllocatedBytes` | Buddy-block bytes currently assigned to live shelf allocations, including rounding |
| `ReservedBytes` | Native bytes held by all backing regions |
| `FreeBytes` | Reserved bytes not currently assigned to shelf allocations |

The invariant is:

`ReservedBytes = AllocatedBytes + FreeBytes`

This is an accounting identity, not a promise that all free bytes can satisfy one request. Buddy fragmentation can prevent a large allocation even when the aggregate free total is sufficient.

Freed blocks are retained in their region for reuse. Returning the last shelf does not automatically release an otherwise empty region. Calling `DataLake.Dispose()` closes the lake to new allocations; if shelves remain, their regions stay alive until every outstanding page run is returned. The final return releases the regions. This lets existing shelves finish their lifetime without allowing new allocation after closure.

The normal aggregate order is:

```text
DataWarehouse.Dispose()
  ├─ dispose registered shelves
  │    └─ return each page run to DataLake
  └─ dispose DataLake
       └─ release backing regions
```

The lake serializes allocation, reclamation, accounting, and disposal under its allocation gate. Record access does not take that gate. This keeps allocator coordination out of the per-record read/write path; it does not make concurrent mutation of one shelf safe.

## 7. Growth is relocation, not in-place expansion

A shelf's current allocation is one contiguous page run. `EnsureCapacity` obtains a replacement run large enough for the new capacity, copies the old payload, commits the new metadata and pointer, then returns the old run.

Existing handles remain valid because shelf identity, slot indexes, and generations are preserved. References and raw addresses obtained before growth do not remain valid. The caller must quiesce access and stop using every escaped ref/address before growth begins.

Growth can temporarily require both the old and new allocations to coexist. If the existing regions cannot supply the replacement block, the lake may reserve another region. This temporary peak is part of the memory cost and should be measured in the benchmark laboratory.

## 8. Failure and synchronization boundaries

The implementation prepares shelf sidecar arrays before acquiring native memory. Region metadata is also created before its native region is reserved. During buddy split/free operations, collection capacity is reserved before allocator state is mutated, reducing the risk of leaving a partially updated free-list structure after a managed allocation failure.

The lake lock serializes page allocation and reclamation across shelves. The shelf's slot free stack, generations, counters, and bitmaps remain ordinary mutable data. Independent shelves can be assigned to independent workers; shared-shelf mutation and disposal/growth while another worker can still use a ref or address are unsupported without external coordination.

These are ownership and synchronization boundaries, not a claim of lock-free behavior or fixed allocation latency.

## 9. Verification map

The current test suite includes focused checks for:

- Shared-region accounting across multiple shelves.
- Retaining regions until the final outstanding shelf returns its allocation after lake disposal.
- Replacing a shelf's page run during growth without leaking lake accounting.
- Reusing returned page runs before reserving another region.
- Checked payload sizing, page-count rounding, buddy-order selection, and supported region-size boundaries.
- Shelf allocation alignment and rounded allocation accounting.

See:

- `tests/TheSingularityWorkshop.DataWarehouse.Tests/DataLakeContractTests.cs`
- `tests/TheSingularityWorkshop.DataWarehouse.Tests/DataLakeSizingTests.cs`
- `tests/TheSingularityWorkshop.DataWarehouse.Tests/DataShelfTests.cs`
- `docs/api/DataLake.md`
- `docs/UML/DataLake-Region-Allocation.md`

The DataWarehouse Tests workflow passed for source commit `1b0a54084c6359b9b382b276d8033048592d381a` on 2026-12-05. That is build/test evidence for the implementation revision, not a performance measurement.

## 10. What remains to measure

The design creates concrete questions for the benchmark laboratory:

- How does region size affect reservation count, retained memory, fragmentation, and allocation throughput?
- How does multi-region search scale as the number of regions grows?
- What is the cost of the per-order `HashSet<int>` free lists and active-allocation dictionary?
- How often do representative shelf workloads split and coalesce blocks?
- What is the peak memory cost of `EnsureCapacity` while old and replacement runs coexist?
- How do different record sizes and requested alignments affect buddy rounding?

Do not infer answers from the data structures alone. Record exact source and harness revisions, runtime, OS, CPU, page/region geometry, request sizes, and allocation/free patterns. Keep setup outside measured methods unless setup itself is the subject of the benchmark.

---

**Next chapter:** handles, generations, growth, and the lifetime hazards of escaped references.
