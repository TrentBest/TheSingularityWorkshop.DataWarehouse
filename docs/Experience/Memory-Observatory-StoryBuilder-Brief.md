<p align="center"><a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize"><img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" /></a></p>

# Memory Observatory — StoryBuilder experience brief

> **Experience contract · Active direction · Not a deployment claim**

## 00 — Identity

The Memory Observatory is DataWarehouse's public Pages experience. Its job is to make a low-level storage engine understandable by letting visitors explore its ownership, allocation, slot identity, change tracking, and lifetime rules.

StoryBuilder coordinates the shared visitor journey and Workshop continuity. DataWarehouse remains authoritative for its domain vocabulary, implementation truth, test evidence, and technical boundaries. This brief is the handoff contract between those responsibilities.

## 01 — What the visitor should understand

The visitor enters a memory lake, watches page regions become available, follows an allocation into a typed shelf, selects a record bay, and then sees how a handle remains valid—or becomes stale—as the record changes lifetime.

The experience must communicate these distinctions:

- **Lake vs. shelf:** the lake owns shared native regions; each shelf owns one active contiguous page run and its own managed metadata.
- **Payload vs. metadata:** fixed-size unmanaged records are stored contiguously; free slots, generations, alive bits, and dirty bits live outside the record payload.
- **Address vs. identity:** a raw address is tied to the current allocation lifetime; a handle identifies a shelf/slot/generation and survives supported shelf growth.
- **Alive vs. dirty:** liveness means a slot contains an allocated record; dirty means it needs downstream processing or acknowledgement.
- **Growth vs. stability:** `EnsureCapacity` preserves payloads and handles but relocates storage, invalidating previously obtained refs and raw addresses.
- **Algorithm vs. measurement:** O(1) slot calculation is an algorithmic statement, not a promise of a particular nanosecond latency.

## 02 — Why this experience exists

Memory allocators and fixed-record storage are often explained through source code alone. The Observatory should make the trade-offs visible before asking a visitor to read implementation details.

Use the physical vocabulary as a teaching analogy, then identify where it stops matching reality. A shelf is not a physical warehouse rack, a handle is not a pointer, and an animated slot is not live process telemetry.

The experience should reward curiosity: every visual action should reveal a real contract, a limitation, a test, or a deeper explanation.

## 03 — How the experience should unfold

### Opening: enter the lake

A short, cinematic arrival introduces the shared backing region. The visitor can skip the opener immediately. The first visible frame should establish the product identity and the main action rather than burying the visitor in a long title sequence.

### Scene 1: region allocation

Show one shared region divided into page blocks. Demonstrate a buddy allocation splitting a larger free block to satisfy a shelf request, then show reclamation and coalescing. Distinguish reserved bytes from bytes assigned to shelf allocations.

Evidence route: [DataLake contract](../api/DataLake.md) and [region-allocation sequence](../UML/DataLake-Region-Allocation.md).

### Scene 2: typed shelves

Let the visitor switch between two record types and inspect fixed-size slots. Explain the address calculation:

`address = shelfBase + slot × sizeof(T)`

Show that the payload is contiguous while free-slot, generation, alive, and dirty metadata are side-band structures.

Evidence route: [DataShelf contract](../api/DataShelf.md) and [fixed-record theory](../theory/01-Fixed-Records-Shelves-and-Sideband-State.md).

### Scene 3: handle identity

Let the visitor allocate, inspect, mutate, clean, free, and reuse a slot. Show the handle's shelf identity, slot index, and generation changing only when the slot is freed and reused. Make stale-handle rejection explicit.

Evidence route: [DataHandle contract](../api/DataHandle.md) and [DataShelf lifecycle](../UML/DataShelf-Lifecycle.md).

### Scene 4: growth and relocation

Animate a shelf receiving a replacement page run, copying payload bytes and metadata, preserving handle identity, and returning the old allocation. Visually invalidate old raw-address/ref markers. Explain that callers must quiesce access during growth.

Evidence route: [DataShelf contract](../api/DataShelf.md), especially `EnsureCapacity`.

### Scene 5: ownership and shutdown

Show the warehouse registering shelves, an individually disposed shelf unregistering immediately, and aggregate disposal releasing remaining shelves before closing the lake. Make deferred region release visible when the lake closes while allocations remain outstanding.

Evidence route: [DataWarehouse contract](../api/DataWarehouse.md) and [DataLake contract](../api/DataLake.md).

### Exit: inspect the evidence

End with direct routes to source, tests, invariant coverage, benchmark reports, and the next Workshop experience. Do not present planned work as shipped functionality.

## 04 — Interaction and presentation contract

- The experience is a responsive cockpit/observatory, not a conventional scrolling README.
- Render the shared **👐 JAZZ HANDS** signature visibly on the page, link it to the StoryBuilder Pages experience, and keep its reduced-motion behavior intact.
- Provide skip, replay, and direct scene navigation; no visitor should be trapped in a timed sequence.
- Keyboard users must be able to reach every action and understand the current selection.
- Reduced-motion preferences must suppress nonessential animation.
- Every visual needs a concise text equivalent; audio is optional and never the only carrier of information.
- Prefer focused, high-contrast labels and progressive disclosure over dense paragraphs.
- Keep the main experience usable on narrow screens without horizontal overflow.
- Use no fabricated live telemetry, performance numbers, test counts, or runtime state.
- Clearly label deterministic teaching simulations as simulations.
- Show build, test, Pages-artifact, and deployment states separately. A successful artifact build is not a deployment.
- Keep direct source and test links close to the feature they substantiate.

## 05 — Cinematic and navigation alignment

The shared [StoryBuilder Repository Cinematic and Navigation Contract](https://github.com/TrentBest/StoryBuilder/blob/development/docs/REPOSITORY_CINEMATIC_AND_NAVIGATION_CONTRACT.md) is the cross-repository reference. The Observatory's domain-specific interpretation is:

### Opening sequence (target 20–45 seconds)

1. **Threshold — the memory lake:** enter a dark, quiet field of aligned regions; introduce the question, “Where does a record live, and how does its identity survive change?”
2. **Reveal — allocation:** a large free page block splits into a smaller buddy run; label the lake as the shared native-region owner.
3. **Demonstration — one record lifetime:** a slot is allocated, mutated, marked dirty, cleaned, freed, and reused with a new generation. Make stale-handle rejection the visual payoff.
4. **Identity — Memory Infrastructure Chamber:** name DataWarehouse and state its promise: fixed-record storage with explicit allocation, identity, and lifetime.
5. **Invitation — take the console:** hand control to the visitor and open the interactive Observatory.

The sequence is a deterministic browser teaching simulation, not a live allocator, process-memory inspector, or GPU-rendered scene. Every beat needs captions/text equivalents. Do not autoplay sound; the opening must be complete and understandable without audio. Provide Skip and Replay, and respect reduced-motion preferences.

### Navigation model

Use a **storage-operations console** as the justified alternative to FPS/RPG navigation. This is an instrument for inspecting allocation and record lifecycle, not a traversable world. Visitors navigate by keyboard- and touch-accessible scene controls, architecture-layer tabs, and the lifecycle stepper. A selected scene should expose its action, state transition, consequence, and source/test evidence. No avatar, pointer capture, simulated walking, or world-pathfinding is implied.

### Current implementation status

The Pages source implements the five-beat, silent browser arrival sequence with timed progression, manual Continue, Skip, Replay, Escape-to-skip, arrow-key beat navigation, and a reduced-motion mode that disables timed progression. The visitor can dismiss the arrival immediately and use direct station navigation for the five architecture layers, alongside the lifecycle stepper.

The Observatory now includes five interactive deterministic teaching models. The 16-page buddy-allocation lab lets visitors request 1-, 2-, or 4-page blocks, observe splits, release the latest allocation, and watch free buddies coalesce. The four-slot handle identity lab issues `(shelf, slot, generation)` tokens, frees and reuses a slot, advances its generation, and demonstrates rejection of stale-generation and cross-shelf handles. The type inspector switches between two illustrative unmanaged record layouts (16-byte PositionRecord and 32-byte AgentRecord) and calculates fixed slot strides, payload totals, and offsets. These are visitor examples, not library-provided record types. The shelf-relocation lab captures a borrowed ref/address token, grows capacity, and demonstrates that payload, side-band state, and handle identity survive while the old ref/address becomes invalid. The ownership lab demonstrates individual shelf unregistration, direct lake closure with outstanding allocations, deferred region release, and aggregate shelf-before-lake shutdown. All four are browser-side deterministic simulations—not live allocator telemetry, process-memory inspectors, or byte-for-byte mirrors of runtime state. Their transitions are grounded in `DataLakeRegion`, `DataShelf<T>`, `DataHandle`, and `DataWarehouse`; C# implementation and contract tests remain authoritative.

This is the sixth experience milestone, with allocation, handle identity, type-generic slot layout, relocation, and ownership/shutdown now represented by interactive teaching models. The type inspector illustrates the generic DataShelf<T> contract; it does not add built-in record types or alter the library API. The Pages workflow validates static structure and local links; it does not certify browser interaction, keyboard behavior, or accessibility. The new labs are source-grounded demonstrations, not substitutes for C# contract tests.

## 06 — Proof and acceptance

The Observatory is ready for a public deployment candidate when:

1. Every scene maps to a current source contract and test or is clearly marked conceptual.
2. The 16-page region model demonstrates split, allocate, free, and coalesce without implying live telemetry or claiming to reproduce a runtime region's exact geometry. The type inspector demonstrates at least two unmanaged record sizes, byte strides, and payload calculations while clearly labelling the layouts as illustrative.
3. The handle journey demonstrates generation-checked identity and stale-handle rejection.
4. The relocation lab demonstrates handle/payload preservation and borrowed-ref/raw-address invalidation.
5. The ownership lab demonstrates individual unregistration, deferred region release, and aggregate shelf-before-lake shutdown.
6. No performance statement appears without a named workload, environment, configuration, and source revision.
7. Keyboard navigation, reduced motion, text equivalents, responsive layout, and skip/replay are verified. The Pages workflow statically checks that the type-inspector controls and readouts are present; real browser interaction and accessibility verification remain separate gates.
8. The Pages workflow validates the built artifact and emits source-SHA-bound build evidence.
9. Deployment remains behind an explicit owner-authorized action; CI success never deploys by itself.

## StoryBuilder handoff

StoryBuilder owns shared visitor continuity, reusable presentation patterns, and coordination across Workshop experiences. It does not own DataWarehouse's memory model or evidence. The DataWarehouse page should feel like another chamber in one connected Workshop—not a disconnected microsite and not a generic StoryBuilder template.

The active cross-repository coordination record is [StoryBuilder issue #21](https://github.com/TrentBest/StoryBuilder/issues/21), where DataWarehouse's role, authoritative domain data, Memory Observatory navigation choice, exact-commit evidence, and integration boundaries are recorded. [StoryBuilder issue #23](https://github.com/TrentBest/StoryBuilder/issues/23) separately coordinates Warehouse Studio as a future logistics Experience; it is not evidence that the Observatory is backed by live DataWarehouse records.

**Authoritative sources:** [DataWarehouse repository](https://github.com/TrentBest/TheSingularityWorkshop.DataWarehouse), [Memory Observatory source](../../site/index.html), [StoryBuilder](https://github.com/TrentBest/StoryBuilder), [Pages validation workflow](../../.github/workflows/pages.yml).
