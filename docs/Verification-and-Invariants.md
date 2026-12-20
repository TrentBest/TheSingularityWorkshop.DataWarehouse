<p align="center"><a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize"><img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" /></a></p>

# DataWarehouse — verification plan and invariants

## 00 Identity

This document maps the storage domain to properties that can be tested or otherwise verified. It separates current test evidence from important gaps. A documented invariant is not considered verified merely because it appears in this file.

## 01 Core invariants

| ID | Invariant | Current evidence | Verification gap |
|---|---|---|---|
| DW-001 | Every shelf has positive fixed capacity | Constructor guard; zero and negative capacity tests | No known basic boundary gap |
| DW-002 | Page alignment is a power of two and at least 64 | Constructor guards; invalid default and override tests | Broader valid page-size matrix remains useful |
| DW-003 | Shelf base address satisfies requested alignment | Alignment tests | Multiple types and page sizes |
| DW-004 | Allocation extent is a power-of-two buddy block covering payload and alignment | Extent tests and oversized-region test | Very large overflow boundaries |
| DW-005 | New and reused record slots are zeroed | Allocation path plus new/reused slot test | Rounded padding bytes are not directly inspected |
| DW-006 | Only one unmanaged T occupies a shelf | Generic constraint | Compile-time contract |
| DW-007 | A live handle matches shelf, slot, generation, and alive bit | Validate | Invalid bounds/default/stale/foreign matrix |
| DW-008 | Allocate increases alive and dirty counts exactly once | Allocation test | Repeated allocate/clean/reallocate matrix |
| DW-009 | Mutable access marks dirty before exposing ref | Access test | Repeated access does not double count |
| DW-010 | Read-only access does not mark dirty | Dedicated read-only test | None identified for single-threaded behavior |
| DW-011 | MarkClean decrements dirty count only on transition | Repeated clean/idempotence test | None identified for single-threaded behavior |
| DW-012 | Free clears alive and dirty state | Free test | Free both clean and dirty records |
| DW-013 | Reuse advances generation | Stale-handle test | Repeated reuse test |
| DW-014 | Generation never wraps and exhausted slots retire | Reflection-assisted test | Documented exceptional boundary |
| DW-015 | Dirty-slot copy emits only dirty indexes | Empty/undersized destination tests and 63/64/65/127/128/129 capacity boundaries | Concurrent mutation remains outside contract |
| DW-016 | Shelf disposal releases allocation exactly once | Exact-once release and operations-after-dispose tests | Raw ref/address use after disposal cannot be made safe by this API |
| DW-017 | Warehouse disposal releases every registered shelf | Aggregate, repeated, and individual-shelf accounting tests | Deterministic owner-registration allocation failure remains uninjectable |
| DW-018 | Lake rejects allocations after disposal | Lifecycle test | Accounting under mixed allocation/free |
| DW-019 | Existing shelves can release memory after lake close | Lifecycle test | Already represented by current test |
| DW-020 | No shared-shelf concurrency guarantee is claimed | API contract | Documentation and examples must remain explicit |
| DW-021 | Multiple shelves share native backing regions | Shared-region test | Mixed allocation pressure across many regions |
| DW-022 | Buddy blocks split to satisfy requests and coalesce on free | Buddy coalescing and randomized allocation tests | Broader randomized allocate/free interleaving |
| DW-023 | Freed blocks are cleared before a new shelf receives them | Same-shelf and cross-shelf zeroed reuse tests | Full-block byte scan is not exposed by the public API |
| DW-024 | Shelf growth preserves live payload, handles, generations, and bitmaps | EnsureCapacity growth and 65-to-129 bitmap-boundary tests | Growth across several repeated reallocations |
| DW-025 | Shelf growth returns the old block only after replacement is committed | EnsureCapacity implementation, successful growth test, and injected replacement-allocation failure preserving the original shelf | Failure after pointer/metadata commit is not independently injectable |
| DW-026 | Disposed lake defers region release until all shelves return allocations | Deferred-disposal test with multiple live shelves | Multiple regions with mixed outstanding allocations |
| DW-027 | Regions larger than the default are allocated as power-of-two backing blocks | Oversized shelf region test | Very large page-index limits |
| DW-028 | Live shelf page runs never overlap | Deterministic randomized range-overlap test | More randomized seeds and mixed frees |
| DW-029 | Reclaimed buddy blocks remain reusable and fully coalesce | Randomized release and subsequent larger allocation | Stress over multiple region sizes |
| DW-030 | Larger shelf alignment overrides are honored by the lake | 8 KiB override over 4 KiB base-page test | More alignment ratios and platform validation |
| DW-031 | Dirty slot indexes can be resolved to current live handles | TryGetHandle test | Concurrent changes remain externally synchronized |
| DW-032 | Individually disposed shelves unregister from warehouse ownership | ShelfCount lifecycle test | None identified for single-threaded lifecycle |
| DW-033 | Independent shelves can be created and disposed concurrently | Parallel lifecycle, 512-shelf high-contention isolation/accounting test, and aggregate-disposal race | Long-duration soak and architecture-diverse runners |
| DW-034 | Warehouse disposal racing shelf creation returns every page allocation | Warehouse dispose/create race test | Repeated stress runs and owner-registration failure injection |
| DW-035 | Failed native region reservation leaves lake membership and accounting unchanged and frees no unowned pointer | Deterministic failing native-memory provider test | Managed metadata allocation failure remains uninjectable |

## 02 Required state relationships

For every shelf at a quiescent point:

- `0 ≤ AliveCount ≤ Capacity`
- `0 ≤ DirtyCount ≤ AliveCount`
- The alive counter equals the number of set bits in the alive bitmap.
- The dirty counter equals the number of set bits in the dirty bitmap.
- Every live slot has a positive current generation.
- Every free-stack entry refers to a non-live, non-retired slot and appears at most once.
- Every retired generation-exhausted slot is non-live and absent from the free stack.
- Every returned handle identifies exactly one live shelf/slot incarnation.

For every backing region:

- Every page belongs to exactly one live allocation block or one free buddy block.
- Free and allocated blocks do not overlap and together cover the region.
- A block start is aligned to its power-of-two page extent.
- No pair of same-order free buddy blocks remains uncoalesced.
- `AllocatedBytes` equals the sum of live buddy-block extents; `ReservedBytes` equals the sum of region extents.

The quiescent-point qualification matters: the current implementation does not synchronize concurrent reads and writes of a shelf's slot structures.

## 03 Current automated test coverage

The current test suite exercises:

- Page-aligned base addresses.
- Allocation, zero initialization on new and reused slots, alive and dirty state, mutable access, and readback.
- Read-only access preserving clean state; repeated mutable access and repeated clean transitions.
- Clean and free transitions.
- Stale generation rejection after slot reuse.
- Capacity exhaustion and default failure handle.
- Cross-shelf handle rejection.
- Dirty slot enumeration with empty, undersized, and exact-size destinations and bitmap word-boundary capacities.
- Default and out-of-range handle rejection; live handle resolution from dirty slot indexes; shelf operations after disposal.
- Rounded allocation extents and accounting.
- Invalid page-size rejection.
- Records larger than the configured page size.
- Exact-once shelf disposal, post-disposal behavior, aggregate warehouse disposal, and mixed individual-shelf allocation accounting.
- Warehouse default-page-size and shelf-capacity validation.
- Individual shelf disposal unregistering ownership and keeping the warehouse's active ShelfCount accurate.
- Generation exhaustion and slot retirement.
- Shared-region allocation, buddy coalescing, randomized non-overlapping allocations, freed-region reuse, cross-shelf stale-byte clearing, oversized backing regions, and deferred region disposal after lake closure.
- Shelf capacity growth preserving existing handles, payloads, and side-band state across a bitmap-word boundary.
- Deterministic native region reservation failure leaving region count, reserved/allocated bytes, and ownership unchanged.
- Failed replacement allocation during `EnsureCapacity` preserving the original address, capacity, live payload, handle validity, and lake accounting; the original native region is freed exactly once at final disposal.
- Larger shelf alignment overrides and growth rejection after lake closure.
- Random allocate/free interleaving across multiple regions with live allocation overlap checks.
- Concurrent creation/disposal of independent shelves, a 512-shelf simultaneous-live allocation/read/clean/dispose stress test with address non-overlap and accounting assertions, and aggregate disposal racing new shelf creation.

Test sources: `tests/TheSingularityWorkshop.DataWarehouse.Tests/DataShelfTests.cs` covers shelf behavior and retains the warehouse creation/disposal race tests; [`DataWarehouseOwnershipTests.cs`](../tests/TheSingularityWorkshop.DataWarehouse.Tests/DataWarehouseOwnershipTests.cs) provides focused active-ownership-count, immediate-unregistration, idempotent-disposal, and aggregate-shutdown coverage; `DataLakeContractTests.cs` covers shared-region allocation, deferred disposal, growth accounting, and region reuse; `DataLakeSizingTests.cs` covers pure sizing boundaries.

## 04 Remaining verification before declaring the domain complete

1. Broader page-size and record-size combinations, including architecture-sensitive alignment cases beyond the current Linux/Windows x64 matrix.
2. Pure, allocation-free boundary tests for checked capacity × record-size arithmetic and buddy-order calculations. `DataLakeSizing.CalculatePayloadBytes` now isolates checked native-size multiplication and is exercised at ordinary, zero, and overflow boundaries without allocating memory. Broader architecture-specific page-size and alignment matrices remain part of item 1.
3. Native region allocation failure now has a narrow internal memory-provider seam and deterministic rollback coverage, including `EnsureCapacity` replacement failure. Managed metadata allocation failure remains uninjectable without a broader allocator abstraction; do not add that abstraction solely for test coverage.
4. A deterministic failure-injection test for warehouse ownership registration remains open. The code returns the shelf allocation if registration fails, but the managed collection/node-allocation failure is not currently injectable.
5. Long-duration independent-shelf soak tests and architecture-diverse runners remain open. A deterministic 512-shelf high-contention regression now holds all allocations live together, verifies native-range non-overlap and per-shelf payload isolation, exercises clean transitions, then disposes shelves in parallel and checks aggregate accounting.

The public `BaseAddress` diagnostic pointer and `DataWarehouse.Lake` property are deliberately retained. Their unsafe/lifecycle semantics are documented: the address is not a safe record API, and directly disposing the lake closes new allocations while deferring region release until shelves return their pages.

Concurrent mutation of one shelf remains unsupported and requires external synchronization. The implemented concurrency contract is independent shelf ownership; the tests now cover 512 simultaneously live shelves under parallel creation, isolated access, and disposal, as well as warehouse disposal racing shelf creation.

## 05 Latest CI evidence

The latest fully verified implementation revision is `e285131efe95aa15775c888f966527202e1da6db`. All four repository workflows completed successfully against that exact commit:

- [DataWarehouse Tests run 48947594483](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/48947594483): **104 passed, 0 failed, 0 skipped on Ubuntu and Windows** (.NET 10). Both builds and test jobs succeeded. The Ubuntu job also completed package packing, restored/compiled/executed an external consumer against the locally packed `1.0.0` validation package, and uploaded the package artifact. The package was **not published**.
- [Browser acceptance run 48947594412](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/48947594412): **5 passed, 0 failed, 0 skipped** in headless Chromium. It exercises intro skip/replay/Escape and focus restoration; all five labs and scene controls; buddy allocation/coalescing; stale and cross-shelf handle rejection; typed record stride/payload/slot offset; shelf relocation and handle preservation; deferred backing-region release; keyboard focus visibility; and a narrow 390px viewport.
- [Sith Policy run 48947594446](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/48947594446): passed; the repository remains on exactly `development` and `master`.
- [DataWarehouse Pages run 48947594685](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/48947594685): Memory Observatory assembled, structurally validated, and uploaded as a Pages artifact. Validation includes all five lab/control groups, inline JavaScript syntax, HTML structure, Jazz Hands signature, and local-link audit. The `deploy` job was skipped; no public deployment is claimed.

The native allocation failure tests use an internal-only provider seam; the public API remains unchanged and no public allocator/provider abstraction is exposed. Managed metadata allocation failure and warehouse owner-registration allocation failure remain explicit gaps. The documentation-only follow-up head `df1165aeacd9f1700caa5c738e9d042f4f02b00a` also passed all four exact-head workflows: tests 104/104 on Ubuntu and Windows, browser acceptance 5/5, Sith Policy, and Pages artifact validation. That follow-up changed only API/verification documentation; the implementation and tests described above remain the verified `e285131` code revision. Deployment remained skipped.

The 512-shelf stress regression proves only the independent-shelf concurrency contract on the tested Ubuntu/Windows x64 runners. A mixed-type shared-lake regression separately verifies 4 KiB and 8 KiB shelf alignment, foreign-handle rejection across `DataShelf<T>` types, payload preservation through growth, and unchanged neighboring-shelf address/accounting. It does not imply concurrent mutation safety within a shelf. The browser suite is an interaction/accessibility smoke test, not a complete WCAG audit or a cross-browser/device matrix. The five browser labs remain deterministic teaching models, not live runtime telemetry. The type inspector switches between two illustrative record layouts to explain generic slot stride and byte offsets; those are not library-provided application types. The C# suite remains the authority for storage behavior.

## 06 Evidence rules

- A passing test proves only the tested behavior on that revision and environment.
- A workflow badge is not proof that a particular commit passed unless its run and commit SHA are inspected.
- A structural complexity statement is not a benchmark.
- A benchmark result must identify revision, runtime, machine, workload, record size, capacity, and measurement method.
- A source-checked diagram is not generated documentation.
- Planned capabilities must remain labeled planned until implemented and verified.

## 07 Completion gate

The DataWarehouse domain is ready for a consumer/use-case discussion only when:

- Every public type and public member has an accurate contract.
- Every lifecycle and ownership transition is described.
- Every state invariant has test coverage or an explicit reason it cannot be tested.
- Failure, disposal, and overflow behavior are documented.
- Memory and metadata costs are explained without overstating performance.
- Thread-safety and raw-pointer boundaries are unmistakable.
- README, API docs, diagrams, inventory, and tests agree with source.
- Current exact-commit build/test evidence is available.

This gate deliberately precedes downstream integration and consumer discovery.

<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>

## 06 Warehouse ownership regression evidence — 2026-12-12

The focused warehouse ownership tests and their API-documentation link were added in [commit 962d516](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/962d516b37c94867e7cec48b460e5df75085f087). All four repository workflows passed against that exact source/test candidate:

- [DataWarehouse Tests #300](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49022557447): **106 passed, 0 failed, 0 skipped on Ubuntu and Windows** (.NET 10). Ubuntu package packing and external consumer smoke test passed; package not published.
- [Browser acceptance #41](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49022557437): **5 passed, 0 failed**, headless Chromium.
- [Sith Policy #309](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49022557486): passed; exactly two branches remain, `development` and `master`.
- [Pages artifact #108](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49022557751): Memory Observatory assembled and validated; artifact uploaded; deploy job skipped.

A subsequent verification-inventory-only documentation correction is [commit 717b1a6](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/717b1a6216f17d7934b7a7471345810779a991cb). It changes no source or tests; the four runs above are evidence for the immediately preceding source/test candidate, not a claim that the documentation-only follow-up itself was rerun.


## 08 Mixed typed shelf isolation regression evidence — 2026-12-12

The mixed-type shared-lake regression was added in [source/test commit a48e4f8](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/a48e4f89e585e8c619ccce688e860aec144823ce). All four repository workflows completed successfully against that exact source/test candidate:

- [DataWarehouse Tests #303](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49073812536): Ubuntu and Windows test jobs passed. Ubuntu also completed package packing and the external-consumer smoke test; the package was not published.
- [Browser acceptance #44](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49073812522): **5 passed, 0 failed**, headless Chromium.
- [Sith Policy #312](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49073812525): passed.
- [Pages artifact #111](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/49073812766): Memory Observatory assembled and validated; artifact uploaded; deploy job skipped.

The follow-up API contract clarification is [commit bd03cfa](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/bd03cfa7b6dbbfe390a8eb0227b92fc8112240f3); the verification narrative update is [commit 935a48f](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/935a48fe1c63f57cfa40a948ba30bfcb26293bd0). Both are documentation-only and do not change source or tests. The runs above are exact evidence for a48e4f8, not a claim that those earlier runs tested later documentation commits.


## 09 Page-size and record-stride boundary matrix — 2026-12-19

The ByteShelf_ExactPageAndFirstSpillUseExpectedBuddyExtents and Int64Shelf_ExactPageAndFirstSpillUseExpectedBuddyExtents theories exercise 64-byte, 4-KiB, 8-KiB, and 16-KiB configured page/alignment units. For each geometry they compare an exact-one-page payload with the first payload that exceeds one page, assert the expected one-page versus two-page buddy extents, verify base-address alignment, and reconcile the two live allocations against lake accounting.

This is a deterministic boundary matrix for byte and 64-bit record strides. It does not establish OS virtual-memory page semantics, cache-line alignment, architecture diversity, or performance. The configured page size remains the allocator's logical minimum allocation/alignment unit.


## 10 Page-size and record-stride boundary matrix — exact CI evidence — 2026-12-19

The source/test revision is [e330579d82f006bb413815f2d8482bd02e50d555](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/e330579d82f006bb413815f2d8482bd02e50d555). All four repository workflows completed successfully against this exact revision:

- [DataWarehouse Tests #50540860967](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50540860967): **115 passed, 0 failed, 0 skipped on Ubuntu and Windows** (.NET 10). Ubuntu package packing and external-consumer smoke test passed; the package was not published.
- [Browser acceptance #50540860958](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50540860958): passed in headless Chromium.
- [Sith Policy #50540860966](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50540860966): passed; exactly two branches remain, development and master.
- [Pages artifact #50540861270](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50540861270): Memory Observatory assembled and validated; artifact uploaded; deploy job skipped.

The later documentation-only commits record this evidence and do not change the tested source/test revision. No NuGet package was published and no Pages deployment occurred.


## 11 Initial native-region reservation rollback — exact CI evidence — 2026-12-19

The source/test revision is [9bf435afaedfecf9e0e6d15d64b7e78ca09b5ce2](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commit/9bf435afaedfecf9e0e6d15d64b7e78ca09b5ce2). The new deterministic test forces the first native backing-region reservation to fail, verifies that region membership and reserved/allocated accounting remain zero and that no unowned pointer is freed, then retries successfully and verifies the resulting allocation is reclaimed exactly once when the lake closes.

All four repository workflows completed successfully against this exact revision:

- [DataWarehouse Tests #50567351510](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50567351510): **116 passed, 0 failed, 0 skipped on Ubuntu and Windows** (.NET 10). Ubuntu package packing and external-consumer smoke test passed; the package was not published.
- [Browser acceptance #50567351464](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50567351464): passed in headless Chromium.
- [Sith Policy #50567351577](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50567351577): passed.
- [Pages artifact #50567351693](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/runs/50567351693): Memory Observatory assembled and validated; deployment remained skipped.

The change is test-only. It adds no public API, changes no package version, and does not claim a Pages deployment or NuGet publication.
