<p align="center"><a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize"><img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" /></a></p>

# Host/device resource regions — ownership and lifetime design

> **Status:** Design contract for review. No public resource-provider API or GPU interop is implemented by this document.

## 00 Identity and decision boundary

DataWarehouse currently owns page-aligned native backing regions and typed CPU shelves. NeuralNetworks has a valid downstream requirement for bulk tensor/state storage and eventual GPU-resident representations. That requirement must not be met by leaking BaseAddress, by giving a GPU adapter an unrelated long-lived allocator, or by importing a vendor SDK into the DataWarehouse core.

The design question is not “how does DataWarehouse create a texture?” It is “how does the warehouse remain the authoritative owner of a storage region while a backend temporarily operates on a representation of that region?”

This document defines the ownership invariants a future API must satisfy. It deliberately does not select public type names, method signatures, backend abstractions, or a package version.

## 01 Current implementation boundary

Implemented today:
- DataWarehouse owns its DataLake and tracks typed shelves for aggregate disposal.
- DataLake owns aligned native backing regions and buddy-allocated page runs.
- DataShelf<T> owns a contiguous page-run allocation plus fixed-record slot metadata.
- DataHandle identifies one live shelf/slot/generation incarnation.
- Alive and dirty state are maintained outside the record payload.
- Independent shelves can be assigned to independent workers under an ownership discipline.

Not implemented today:
- A public general-purpose bulk-region lease or registration contract.
- GPU/device allocation, registration, import, or export.
- Host/device coherence or dirty-range transfer semantics.
- Completion-fence ownership or deferred device-resource reclamation.
- Safe concurrent mutation of one shelf.
- A borrow/lease that makes returned refs or raw addresses safe against concurrent disposal or growth.

A DataHandle is not a lease. BaseAddress is an explicitly unsafe escape hatch, not an integration seam. Current shelves remain CPU/native storage.

## 02 Required ownership model

The future design should preserve one authoritative owner and separate logical identity from physical representation:

| Concern | Authority | Responsibility |
|---|---|---|
| Logical region identity and generation | DataWarehouse | Stable process-local resource identity; reject stale region references |
| Storage allocation accounting | DataWarehouse / DataLake | Logical bytes, reserved bytes, allocation extent, alignment, and retained capacity |
| Physical device allocation | Backend provider | Allocate, bind, release, and report backend-specific physical costs |
| Host representation | DataWarehouse | Existing native allocation or a future warehouse-owned region |
| Device representation | Backend provider registered with DataWarehouse | Device handles and API-specific metadata; never expose vendor objects in core |
| Content meaning and layout | Consumer domain (e.g. NeuralNetworks) | Element type, tensor/state semantics, shape, strides, mapping version |
| Scheduling and completion | Execution host + backend adapter | Submit work, report completion, and hold resource leases until safe release |
| Authorization/security | Higher-level composition/policy | Not a DataWarehouse responsibility |

A provider performs backend operations; it does not become a competing lifetime authority. Registration must bind the provider-owned physical representation to a warehouse-issued resource identity and generation. Consumers must not infer device identity from DataHandle, a CPU pointer, or a shelf ID.

## 03 Lifetime and lease invariants

Any future borrow/lease contract must prove these properties:
1. **Acquire before use.** CPU or device work obtains a lease for the exact resource generation before receiving access to a representation.
2. **No new leases after close begins.** Disposing/closing a resource prevents new leases but does not immediately reclaim storage still in use.
3. **Completion precedes release.** A CPU lease ends after CPU access is quiescent. A device lease ends only after the backend completion primitive confirms that submitted work can no longer access the resource.
4. **Reclamation is deferred.** The authoritative owner releases the host allocation and asks the provider to release the device representation only after all relevant leases have ended.
5. **Generation changes on reuse.** Reusing a resource slot must not make an old resource identity valid again. Exhaustion must retire the identity rather than silently wrap.
6. **Exactly-once release.** Provider registration, partial construction failure, cancellation, repeated disposal, and device-loss paths must not double-free or leak the physical resource.
7. **No hidden synchronization promise.** A lease protects lifetime; it does not automatically make simultaneous writes coherent or race-free. Access mode and external synchronization remain explicit.
8. **No escaped unbounded access.** A raw pointer/ref may not outlive its lease. The current DataShelf<T> ref API remains externally quiesced; this design does not retroactively make it lease-safe.

A lease is a lifetime guarantee, not a transaction, lock, authorization grant, or promise that two representations are coherent.

## 04 Host/device coherence and dirty regions

The design must distinguish at least three states:
- **Host authoritative:** the host representation contains the newest committed content.
- **Device authoritative:** a completed device operation contains the newest content for the affected range.
- **In flight / unresolved:** work or transfer may still be accessing or modifying a representation; neither representation may be reclaimed or treated as fully current.

A single boolean dirty flag is insufficient to describe bidirectional host/device coherence. A future contract must identify which representation was modified, the exact byte or logical region affected, the content version/generation, whether a transfer is required and in which direction, whether a transfer/dispatch is in flight, and which completion event makes the new version visible.

The existing shelf dirty bitmap remains a per-slot downstream-processing marker. It must not be overloaded to mean GPU cache coherence. Generic region/range tracking may be considered separately from provider-specific row pitch, tiling, texture subresources, or transfer granularity.

Overlapping writes require an explicit policy: reject them, serialize them above the provider, or provide a documented merge/partition rule. Do not assume that two disjoint logical ranges are physically independent without accounting for backend alignment and layout.

## 05 Independent ownership and parallelism

The current performance model is independent shelf ownership. A future region model should preserve this where possible:
- Partition independently writable data into separately owned regions or disjoint ranges.
- A scheduler grants writable ownership before submitting CPU or device work.
- A region cannot be grown, freed, re-registered, or disposed while any CPU/device lease can still access it.
- Read-only sharing is allowed only for a stable version whose owner prevents mutation/reclamation for the full read phase.
- DataWarehouse must not add a lock or atomic operation to every record access merely to support an optional GPU backend.
- Shared mutation, overlapping transfers, and host/device write races remain higher-layer coordination concerns unless a separately measured contract is approved.

## 06 Accounting contract

Accounting must not collapse unlike quantities into one “memory used” number. At minimum report separately:
- logical payload bytes requested;
- host allocation extent and alignment/buddy-rounding overhead;
- DataShelf side-band metadata and managed-array overhead where measurable;
- reserved host-region bytes and reusable free bytes;
- provider-reported device allocation bytes;
- device tiling/row-pitch/alignment overhead where the backend exposes it;
- staging and transfer buffers;
- registered-resource count and outstanding lease count;
- pending reclamation bytes/resources.

Provider-reported metrics must identify whether they are exact, estimated, or unavailable. DataWarehouse should aggregate normalized accounting records without pretending to know vendor-internal allocation overhead.

## 07 Failure, cancellation, and shutdown scenarios

A conformance suite must exercise at least:
1. Provider registration fails after host allocation: host allocation is returned and no registration remains.
2. Device allocation succeeds but registration fails: provider resource is released exactly once.
3. Resource close races with lease acquisition: either the lease is admitted before close and protects lifetime, or acquisition fails.
4. Close occurs with CPU work outstanding: reclamation waits for CPU quiescence.
5. Close occurs with device work outstanding: provider completion is observed before device and host release.
6. Device loss occurs while work is pending: the provider reports a terminal failure state and the owner can safely abandon/release resources according to backend guarantees.
7. Cancellation is requested after submission: cancellation does not imply GPU completion; the lease remains until actual completion or a documented device-loss terminal state.
8. Repeated close/dispose and duplicate completion notifications: release remains exactly once.
9. Resource slot reuse: stale identities cannot access a new allocation.
10. Warehouse shutdown with several host/device resources: no new work is admitted; all registered resources reach a terminal release state before final owner teardown.

Tests should use a deterministic fake provider and controllable completion signals before any real GPU backend is required.

## 08 Suggested implementation sequence

1. **Consumer scenario:** select one real NeuralNetworks payload and map its logical size, layout, alignment, update pattern, and lifetime.
2. **Contract prototype:** write a small fake provider and test identity, registration rollback, lease close, completion, accounting, and exactly-once release.
3. **Core decision:** decide whether the smallest valid abstraction is a DataWarehouse-owned region registration plus provider interface, or a more limited provider extension. Keep API surface minimal.
4. **Host-only proof:** implement the lifecycle against a host-backed fake/provider path without adding a GPU SDK to core.
5. **Backend proof:** implement one backend adapter only after a target API/device and concrete workload are selected.
6. **Consumer proof:** integrate the selected NeuralNetworks payload, prove exact content round-trips and host/device version transitions, then benchmark transfer/dispatch separately from host access.
7. **Documentation and Pages:** update source contracts, tests, diagrams, and Memory Observatory scenes only after the implementation and evidence exist.

## 09 Explicit non-goals

This proposal does not turn DataWarehouse into a tensor library, GPU command scheduler, persistence engine, authorization system, database/query engine, or general object graph. NeuralNetworks owns tensor and model meaning; the backend owns device commands; FSM_Execution owns execution lifecycle; higher-level composition owns policy.

## 10 Consumer evidence checkpoint

The current downstream NeuralNetworks repository confirms the architectural requirement to use DataWarehouse, but its active reference implementation is still CPU-only: graph values and evaluation buffers use IEEE 754 binary64, the accepted graph profile is rank-1 vectors, and no GPU target, device-resident state field, or concrete bulk-payload layout has been selected. Its [DataWarehouse integration decision](https://github.com/TrentBest/TheSingularityWorkshop.FSM_NeuralNetworks/blob/development/Documentation/Architecture/DATAWAREHOUSE_AND_BYTE_STATE_STORAGE.md) explicitly leaves GPU residency and the byte-state sentinel policy unresolved; its [tensor-shape decision](https://github.com/TrentBest/TheSingularityWorkshop.FSM_NeuralNetworks/blob/development/Documentation/Architecture/TENSOR_SHAPE_AND_BATCH_SEMANTICS.md) limits the current evaluator to rank-1 vectors.

This is a valid architectural dependency, but not yet a concrete host/device resource workload. The next step is to agree on one real NeuralNetworks payload, its update/ownership pattern, target device/API, and completion semantics. Until those facts exist, keep the public DataWarehouse API CPU/native-memory-only and do not introduce speculative provider, lease, coherence, or GPU types. The existing `DataShelf<T>` contract and benchmark evidence remain the production scope.

## 11 Open decisions before public API design

- What is the first concrete consumer payload and its exact host/device update pattern?
- Is one resource identity allowed to have multiple simultaneous device representations (e.g. per-adapter/per-device), or is the first contract intentionally one-provider/one-representation?
- What is the minimal completion abstraction that can express multiple submissions without importing a GPU SDK?
- Are leases reference-counted tokens, scoped borrow objects, or scheduler-owned registrations?
- Which accounting fields can every supported provider report accurately?
- Which terminal states are required for device loss and backend shutdown?

Do not implement a broad abstraction until these questions are answered by a concrete consumer and fake-provider tests.

<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>