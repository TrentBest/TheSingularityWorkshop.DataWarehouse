# DataWarehouse Theory

This is the modular learning path for the storage and retrieval problems owned by DataWarehouse. Chapters teach the reasoning behind the model; the [API contracts](../api/) define exact member behavior, and the [verification plan](../Verification-and-Invariants.md) records invariants and tests.

## Learning path

| Chapter | Subject | Status |
|---|---|---|
| [01 — Fixed records, shelves, and side-band state](01-Fixed-Records-Shelves-and-Sideband-State.md) | Why fixed-size records and external lifecycle/change metadata form a useful storage model | Source-checked; implementation and tests verified at `e0b3adaf9f73249ccf277b98d2f15315dad34dbf` |
| [02 — Pages, alignment, and shared regions](02-Pages-Alignment-and-Shared-Regions.md) | Page geometry, buddy allocation, fragmentation, reuse, and reclamation | Source-checked; allocator contract tests pass at `e0b3adaf9f73249ccf277b98d2f15315dad34dbf` |
| [03 — Handles, generations, and lifetime](03-Handles-Generations-and-Lifetime.md) | Process-local identity, stale-handle rejection, growth, and raw-reference hazards | Source-checked |
| [04 — Dirty tracking and change discovery](04-Dirty-Tracking-and-Change-Discovery.md) | Side-band bitmaps, enumeration, density, and consumer acknowledgement | Source-checked |
| [05 — Concurrency and ownership boundaries](05-Concurrency-and-Ownership-Boundaries.md) | Independent shelf ownership, serialized allocation, quiescent growth/disposal, and caller synchronization | Source-checked |
| [06 — Measuring memory systems](06-Measuring-Memory-Systems.md) | Reproducible benchmarks, workload equivalence, memory accounting, and evidence quality | Source-checked; benchmark evidence reviewed in the companion laboratory |

## How to use this book

Read the chapters in order for a first introduction, or select an individual chapter when investigating a specific design question. Each chapter is independently linkable and should identify its assumptions, implementation mapping, verification evidence, limitations, and further reading.

**Evidence labels matter:** source-checked means the implementation was inspected; verified means the named build/tests were run; measured means a benchmark report exists for the exact source and harness revisions. A passing unit test is not a performance measurement.

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
