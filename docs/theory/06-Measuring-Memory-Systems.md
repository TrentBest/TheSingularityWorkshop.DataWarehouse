# 06 — Measuring memory systems

## 00 Identity

DataWarehouse makes structural trade-offs that should be measured rather than marketed. Fixed-size records, side-band metadata, page allocation, dirty enumeration, and capacity growth are different workloads. No single timing can represent the whole library.

This chapter defines the evidence discipline for evaluating those workloads. The benchmark harness and raw artifacts live in the separate [DataWarehouse benchmark laboratory](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse).

## 01 Separate algorithm from measurement

An O(1) operation has a bounded algorithmic path with respect to shelf capacity; it is not free and it is not a nanosecond claim. For example:

- Handle validation reads identity and slot metadata.
- Mutable access may update a dirty bit and counter.
- Allocation clears `sizeof(T)` bytes, so work depends on record size.
- Dirty enumeration scans bitmap words and emits indexes.
- Capacity growth copies payload and metadata and temporarily holds old and replacement allocations.
- Lake allocation searches regions and buddy orders, and may create a native backing region.

Each benchmark must name the operation and include the work that the method actually performs.

## 02 Workload equivalence

A useful comparison defines equivalent work on both sides. Record type, payload size, capacity, occupancy, dirty density, allocation/reuse pattern, growth target, and lifecycle scope can materially change the result.

Distinguish isolated access from end-to-end operations. A benchmark that creates and disposes shelves includes managed metadata allocation and lifecycle work. A benchmark that reuses a warehouse and region measures a different path from one that creates and releases a native region on every invocation.

Report parameters and setup behavior rather than collapsing unlike workloads into a single score.

## 03 Benchmark harness requirements

Tiny operations can be shorter than the harness overhead. A valid microbenchmark should:

1. Batch enough operations inside each invocation to rise above the harness-overhead floor.
2. Declare `OperationsPerInvoke` to express the number of operations represented by a batch.
3. Make results observable through a checksum or benchmark consumer so work cannot be optimized away.
4. Keep setup and teardown boundaries explicit.
5. Inspect raw workload and overhead samples, not only the summary table.
6. Reject zero, implausible sub-nanosecond, or overhead-collapsed results.
7. Repeat runs before using a result as a regression threshold.

An empty-path or no-op branch can be useful as a specifically named experiment. It must not be presented as representative enumeration or access latency.

## 04 Current evidence and its limits

The historical evidence review in the benchmark repository records a run against DataWarehouse source `53d18f3` whose build and execution succeeded but whose tiny-operation measurements were dominated by harness overhead. That report is not a current-source baseline; several access, tracking, lifecycle, and empty-enumeration rows are explicitly disqualified as per-operation latency claims.

Longer dirty-enumeration and shared-lake/growth observations are retained as exploratory single-run measurements only. They are not stable regression thresholds and should not be generalized beyond their named workloads and environment.

The same review evaluates a benchmark-only hierarchical dirty-word summary prototype. The evidence is not sufficient to justify adding that structure to production: enumeration improvements are distribution-dependent, while the prototype's mutation-cost microbenchmark is itself overhead-dominated. Keep the production bitmap implementation unchanged until both mutation and enumeration are measured validly.

The corrected batched suite completed successfully in [benchmark run #48249888890](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/actions/runs/48249888890), pinned to DataWarehouse source `e0b3ada`. Its retained artifact contains 54 completed benchmark cases and an environment manifest. The measured run is diagnostic, not an accepted performance baseline: the runner exposed only 4 logical / 2 physical CPUs in a virtualized environment, BenchmarkDotNet could not raise process priority (`Permission denied`), and dirty-slot enumeration reported multimodal distributions. Several access-path measurements are sub-nanosecond and remain harness-sensitive microbenchmarks, not end-to-end latency.

The current DataWarehouse `development` head is 11 commits ahead of `e0b3ada`; comparison confirms those intervening changes touch CI packaging, documentation, and package metadata only. The storage implementation is unchanged from the benchmarked source, but that does not remove the run's environment and workload limitations. Use the artifact to identify follow-up workloads—especially dirty enumeration and growth—not to publish speed ratios or claim a general performance advantage. A controlled rerun and workload-level validation are still required.

See the [historical measurement-quality review](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/blob/development/docs/DATAWAREHOUSE_FINDINGS_2026-12-07_RUN_47722467513.md), the [corrected benchmark workflow](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/actions/runs/48249888890), and the [tracked benchmark methodology issue](https://github.com/TrentBest/TheSingularityWorkshop.Benchmarks.DataWarehouse/issues/3).

## 05 Required evidence identity

Every report used to support a performance conclusion should identify:

- DataWarehouse source commit SHA;
- benchmark harness commit SHA;
- .NET SDK and runtime;
- operating system, architecture, CPU, and relevant runner allocation;
- BenchmarkDotNet version and configuration;
- workload parameters and setup/teardown scope;
- raw artifacts and environment manifest;
- whether the result is exploratory, comparable, or accepted as a regression baseline.

A green workflow means the configured benchmark executed. It does not prove that the measurement is valid.

## 06 Verification and decision boundary

Performance-driven changes should follow this sequence:

1. State the suspected cost and the workload where it matters.
2. Add or correct a benchmark that isolates or explicitly includes that cost.
3. Validate the raw measurement quality.
4. Compare repeated results against the same source and environment where possible.
5. Add correctness tests for the proposed implementation.
6. Adopt the optimization only when the evidence shows a meaningful improvement without unacceptable regressions.

Do not introduce summary bitmaps, allocator complexity, cache-line padding, or other optimizations merely because they sound faster.

## 07 Boundaries

This chapter does not claim that DataWarehouse is faster than a general-purpose collection for every workload. It defines how to measure a specific trade-off honestly. Performance claims remain tied to their source revision, harness, parameters, and environment.

<!-- THE SINGULARITY WORKSHOP FOOTER -->
<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
