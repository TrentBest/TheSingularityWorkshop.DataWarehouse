<p align="center">
  <a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize">
    <img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" />
  </a>
</p>

# TheSingularityWorkshop.DataWarehouse

[![Tests](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/tests.yml/badge.svg?branch=development)](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/tests.yml)
[![Pages](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/pages.yml/badge.svg?branch=development)](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/pages.yml)
[![Browser acceptance](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/browser-tests.yml/badge.svg?branch=development)](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/browser-tests.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Last commit](https://img.shields.io/github/last-commit/TrentBest/TheSingularityWorkshop.DataWarehouse/development)](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/commits/development)

[![Sith Policy](assets/sith-policy.svg)](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse/actions/workflows/sith-policy.yml)

## Branch policy

This repository follows the two-branch Sith policy:

- **`development`** is the active integration branch for current source, dependency integration, builds, tests, and documentation.
- **`master`** is the release-aligned branch and preserves the last published/released state. It is not the place for ongoing development work.

Keep routine changes on `development`. Promotion to `master`, package publication, releases, and deployments are separate governed actions and are never implied by a passing build.

**[Enter the Memory Observatory](https://trentbest.github.io/TheSingularityWorkshop.DataWarehouse/)** — explore the lake, typed shelves, an illustrative record-layout inspector, handles, side-band trackers, buddy allocation, shelf relocation, and ownership shutdown in five deterministic interactive labs.

The visualization is conceptual rather than live telemetry or a byte-accurate memory map; the source, tests, and architecture documentation remain authoritative.
**A platform-neutral, page-aligned unmanaged data store designed for direct, predictable access.**

## 00 Identity

DataWarehouse reconstructs the low-level memory technology from an earlier Unity-era implementation. Its vocabulary is physical on purpose: a **lake** owns allocation, **shelves** hold fixed-size records, **slots** are bays, and **handles** identify records across allocation lifetimes.

DataWarehouse is an independent Workshop library with a deliberately narrow responsibility: predictable, fixed-record memory storage. Its public contract is defined by this repository's implementation, tests, and documentation.

## A visual tour

The diagrams below make allocation ownership, fixed-size records, side-band tracking, and handle lifetime visible before diving into implementation details.

<p align="center">
  <img src="docs/assets/DataWarehouse-Architecture.svg" alt="DataWarehouse shared DataLake regions divided into buddy-managed page blocks and allocated to multiple typed shelves with slot metadata" width="100%" />
</p>

*Conceptual, source-checked architecture view. It is not a byte-accurate memory-layout diagram or a measured performance result.*

## 01 What

DataWarehouse stores fixed-size unmanaged records in page runs carved from shared, aligned DataLake regions. A handle identifies a shelf, slot, and generation; separate bitmaps track slot liveness and dirty state.

The core address calculation is:

`address = shelfBase + slot × sizeof(T)`

The slot calculation is constant-time in the algorithmic sense. Handle validation and memory access have real costs, and practical latency depends on CPU caches, memory topology, and workload.

## 02 Why

General-purpose object graphs and hash lookups are convenient, but may introduce indirection and per-object overhead in hot paths. DataWarehouse explores a more explicit trade-off: fixed-size records, predictable slot addressing, and lifecycle metadata kept outside the record payload. Its design bias is **time over space**: spend bounded backing-region and side-band metadata capacity to make access paths and lifecycle operations explicit and predictable. The cost is documented and measured rather than hidden.

The goal is not to declare every workload faster. The goal is to make the storage model measurable and to establish where it helps.

## 03 How

- **Data Lake** — shared aligned backing regions with buddy-managed page allocation and reclamation.
- **DataWarehouse** — owns the lake and creates shelves.
- **Data Shelf** — growable contiguous slots for one unmanaged record type, backed by a page run from the shared lake. `EnsureCapacity` preserves handles and payloads but invalidates old refs and raw addresses.
- **Slot / bay** — one fixed-size record position.
- **Alive tracker** — external bitmap for allocated slots.
- **Dirty tracker** — external bitmap for changed or pending slots.
- **Data handle** — shelf identity + slot index + generation; supports constant-time validation and stale-handle rejection.

Current implementation includes shared backing regions, buddy page splitting/coalescing, free-stack slot allocation, alive and dirty bitmaps, generation-checked handles, dirty-slot enumeration into caller-provided memory, shelf capacity growth that preserves handles and payloads, immediate unregistration of individually disposed shelves, deferred region disposal, and unit tests.

<p align="center">
  <img src="docs/assets/DataWarehouse-Handle-Lifecycle.svg" alt="DataWarehouse handle lifecycle from allocation through mutation and cleaning to freeing and generation-advancing slot reuse" width="100%" />
</p>

*Source-checked lifecycle summary. The detailed sequence and caveats live in [DataShelf lifecycle](docs/UML/DataShelf-Lifecycle.md).*

Its concurrency contract is **independent shelf ownership**: separate shelves may be processed in parallel, while concurrent mutation or mutable tracking operations on the same shelf require caller-provided synchronization. The lake serializes allocation, reclamation, accounting, and disposal; that does not make a shelf's slot operations thread-safe. The library does not currently provide variable-size allocation, persistence, serialization, compaction, GPU interop, or general-purpose object-database behavior.

## 04 See it in a minute

Requires the .NET 10 SDK.

```csharp
using TheSingularityWorkshop.DataWarehouse;

struct AgentState
{
    public int Mode;
    public float X;
    public float Y;
}

using var warehouse = new DataWarehouse(defaultPageSize: 4096);
var agents = warehouse.CreateShelf<AgentState>(capacity: 100_000);

if (!agents.TryAllocate(out var handle))
    throw new InvalidOperationException("No free slots.");

agents.GetRef(handle).Mode = 2; // Mutable access marks the slot dirty.
agents.GetRef(handle).X = 12.5f;

ref readonly var state = ref agents.Read(handle);
Console.WriteLine(state.Mode);

agents.MarkClean(handle); // Acknowledge processing.
agents.TryFree(handle);   // Reclaims the slot; old handles become invalid.
```

Run the .NET contract tests:

```sh
dotnet test tests/TheSingularityWorkshop.DataWarehouse.Tests/TheSingularityWorkshop.DataWarehouse.Tests.csproj -c Release
```

The Memory Observatory also has a pinned Chromium acceptance suite covering its five browser labs, arrival and keyboard behavior, typed-slot calculations, relocation, and ownership shutdown. See [browser test source](tests/browser/observatory.browser.test.cjs) and the [Browser Tests workflow](.github/workflows/browser-tests.yml).

The [DataWarehouse benchmark laboratory](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse) measures named access and lifecycle workloads. Its latest published [measurement-quality review](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/blob/development/docs/DATAWAREHOUSE_FINDINGS_2026-12-07_RUN_47722467513.md) is historical evidence against DataWarehouse source `53d18f3`, not a current-source performance baseline; it disqualifies several overhead-dominated microbenchmark rows. The corrected batched benchmark workflow completed successfully in [run 48249888890](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/actions/runs/48249888890), with a retained raw-results artifact. It pins DataWarehouse source `e0b3ada`. At the time of the benchmark review, `development` was 11 commits ahead; Git comparison showed that the intervening changes affected CI packaging, documentation, and package metadata only, leaving the storage implementation unchanged. Subsequent changes have also been documentation-only. This establishes source continuity, not measurement quality: the runner exposed only 4 logical / 2 physical CPUs in a virtualized environment, BenchmarkDotNet could not raise process priority (`Permission denied`), and dirty-slot enumeration reported multimodal distributions. Several access-path measurements are sub-nanosecond and should be treated as harness-sensitive microbenchmarks, not end-to-end latency. The retained artifact is useful for identifying follow-up workloads (especially dirty enumeration and growth), but do not quote its ratios as product claims without a controlled rerun and workload-level validation. The retained artifact contains 54 completed benchmark cases and an environment manifest. Its measurements are diagnostic, not yet a publishable performance baseline: the runner exposed only 4 logical / 2 physical CPUs in a virtualized environment, BenchmarkDotNet could not raise process priority (`Permission denied`), and it reported multimodal distributions for dirty-slot enumeration cases. Several access-path measurements are sub-nanosecond and should be treated as harness-sensitive microbenchmarks, not end-to-end latency. The artifact is useful for identifying follow-up workloads (especially dirty enumeration and growth), but do not quote its ratios as product claims without a controlled rerun and workload-level validation.

## 05 Choose your next step

Choose the path that matches the question you are trying to answer. The links below are the authoritative deeper explanations, exact contracts, runnable evidence, and applied experience briefs.

### Architecture and exact contracts

- [Architecture and complete domain model](docs/Architecture-and-Domain.md) — storage responsibilities, ownership topology, lifecycle, concurrency, and non-goals
- [DataWarehouse aggregate ownership and factory contract](docs/api/DataWarehouse.md)
- [DataLake allocation and ownership contract](docs/api/DataLake.md)
- [DataShelf API and operational contract](docs/api/DataShelf.md)
- [DataHandle identity and validity contract](docs/api/DataHandle.md)
- [Fixed-record design and memory patterns](docs/Record-Design-and-Memory-Patterns.md)
- [Host/device resource-region lifetime design](docs/design/Host-Device-Resource-Region-Lifetime.md) — future provider/lease contract; GPU interop is not implemented

### Learn the theory

- [Theory learning path](docs/theory/README.md) — modular chapters from page geometry through measurement and concurrency
- [DataLake region-allocation lifecycle](docs/UML/DataLake-Region-Allocation.md)
- [DataShelf lifecycle sequence](docs/UML/DataShelf-Lifecycle.md)
- [Documentation inventory and diagram status](docs/DocumentationInventory.md)

### Explore the experience

- [Memory Observatory StoryBuilder brief](docs/Experience/Memory-Observatory-StoryBuilder-Brief.md) — visitor journey, scene contracts, evidence routes, accessibility, and deployment acceptance
- [Warehouse Studio — Interactive Operations Experience](docs/Experience/Warehouse-Studio-Interactive-Operations-Experience.md) — planned logistics puzzle and package-proof roadmap; not an implemented game or adapter
- [SURPS sourcebooks](docs/SURPS/README.md) — domain scenarios and educational reference material

### Verify, reproduce, and contribute

- [Verification plan and invariants](docs/Verification-and-Invariants.md)
- [Browser acceptance source](tests/browser/observatory.browser.test.cjs) and [Browser Tests workflow](.github/workflows/browser-tests.yml)
- [Unit tests](tests/TheSingularityWorkshop.DataWarehouse.Tests/)
- [Benchmark laboratory](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse) — named workloads and evidence; review workload validity before interpreting results
- [Source code](src/TheSingularityWorkshop.DataWarehouse/)
- [Visual assets](docs/assets/)

DataWarehouse owns low-level memory layout, slot lifecycle, and direct access. It does not require Unity, FSM_COS, MicroBundleDomain, Ontology, or a UI framework. The package contract targets .NET 10 and pins the initial package validation version to `1.0.0`, with MIT licensing, repository provenance, XML API documentation, and the package README included. CI creates a `1.0.0` package artifact for validation only; this is not a NuGet publication or release. The version must not be incremented, published, or promoted to `master` without the owner's separate release authorization. No prerelease version or premature `2.x` identifier is used. Complexity statements describe algorithmic structure, not guaranteed wall-clock speed; benchmark claims must name their workload and environment.
 
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
