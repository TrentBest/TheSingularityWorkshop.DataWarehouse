# Warehouse Studio — Interactive Operations Experience

<p align="center">
  <a href="https://github.com/TrentBest/TheSingularityWorkshop.Visualize">
    <img src="https://raw.githubusercontent.com/TrentBest/TheSingularityWorkshop.Visualize/development/docs/assets/moniker.svg" alt="The Singularity Workshop" width="720" />
  </a>
</p>

> **Experience brief · Planned · Not an implementation claim**

## 1. The idea

**Warehouse Studio** is a playable logistics-management and systems-design experience hosted by The Singularity Workshop. The player inherits a badly designed warehouse and must make it work before expanding it into a high-throughput operation.

The reference feel is an approachable base-building game: a persistent site, visible operations, a steady stream of jobs, upgrade choices, and a reason to return. The distinctive mechanic is that progress comes from understanding and improving material flow. The player should be able to see a poor design fail, diagnose why it fails, and reconfigure the operation.

This is not a warehouse-themed menu or passive dashboard. The player directly interacts with the gate, vehicles, docks, cargo, sorters, storage zones, and dispatch lanes.

## 2. The player fantasy

The player is the owner/operator of a small logistics site. They inherit a cramped property with an awkward layout, a single unreliable dock, confusing traffic routes, and an undersized sorting area.

They learn the operation one interaction at a time:

1. Inspect the incoming vehicle and its manifest at the guard shack.
2. Admit or hold the vehicle.
3. Assign it to a compatible receiving dock.
4. Direct the truck into the dock and secure it.
5. Start unloading and inspect the arriving cargo.
6. Watch cargo enter the warehouse, get identified, sorted, and placed.
7. Build outbound orders from available stock.
8. Route picked cargo to staging, assign a shipping dock, load a vehicle, and dispatch it.
9. Diagnose queues, congestion, mis-sorts, blocked aisles, and equipment bottlenecks.
10. Refit the site, add equipment, buy adjacent land, and expand.

The player should understand that inbound and outbound are competing flows through shared space and resources. A layout that maximizes one side can cripple the other.

## 3. The core loop

**Observe → Decide → Route → Operate → Measure → Improve**

- **Observe:** Watch vehicles, queues, inventory, work-in-progress, equipment state, and deadlines.
- **Decide:** Admit, hold, prioritize, assign, reroute, repair, or upgrade.
- **Route:** Move vehicles and cargo through a layout with finite capacity.
- **Operate:** Interact with people, vehicles, docks, conveyors, sorters, storage, and dispatch.
- **Measure:** Read throughput, queue time, travel distance, utilization, mis-sort rate, blocked time, and order completion.
- **Improve:** Change the layout, rules, equipment, staffing, and capacity, then compare the result.

A player must be able to pause, inspect, and step through events. Later scenarios can introduce time pressure, but the first lessons should reward understanding rather than frantic clicking.

## 4. The first playable puzzle: make the inherited site work

The opening site should be intentionally bad, but fair. The player sees the consequences and has enough information to find the cause.

### Starting layout

- One narrow entrance shared by inbound and outbound traffic.
- One guard shack that can process one vehicle at a time.
- Two docks, both initially configured for inbound receiving.
- A single central aisle that crosses the receiving-to-storage route.
- A small receiving buffer directly in front of the main aisle.
- One low-capacity sorter with a poor default destination rule.
- Storage zones placed far from receiving and outbound staging.
- Outbound staging positioned where it blocks the turning path of incoming trucks.

### Scripted opening jobs

1. An inbound truck arrives with mixed cargo and requests a receiving dock.
2. A second inbound truck queues behind it.
3. An outbound carrier arrives for a scheduled pickup.
4. The player admits the first truck, but a bad dock assignment sends it across the outbound staging route.
5. Unloading begins; the sorter sends two categories to the wrong zones.
6. Storage access becomes congested and the outbound pickup misses its ready window.

The game should not simply flash “wrong.” It should expose causal evidence: the gate queue grew, the selected dock was incompatible or inefficient, the shared aisle became occupied, the sorter rule caused rehandling, and outbound staging was blocked.

### First corrective actions

The player can:
- Change one dock to outbound or make it a flexible dock with a trade-off.
- Separate inbound and outbound vehicle routes.
- Move outbound staging away from the turning path.
- Add or reposition a receiving buffer.
- Correct sorter destination rules.
- Reassign storage zones to reduce travel and crossing.
- Set an admission policy so a vehicle is held when its destination is unavailable.

The player then replays the same job sequence and compares results. The initial puzzle must have a deterministic replay option so one design change can be evaluated at a time.

## 5. The warehouse as a set of playable stations

### Guard shack — admission and scheduling

The guard shack is the site's traffic-control station. A vehicle presents a manifest, destination, appointment window, vehicle dimensions/capabilities, and current load.

Player actions:
- Inspect and validate the arrival.
- Admit, hold, reject, or redirect.
- Assign a queue lane and destination dock.
- Prioritize urgent or compatible jobs.
- Inspect the reason a vehicle cannot be admitted.

Rules:
- A vehicle cannot be admitted into a full or blocked site queue.
- Admission does not mean a dock is ready.
- A vehicle must have a feasible route to its assigned dock.
- Holding a vehicle preserves its job and queue position according to the selected policy.

### Yard and vehicle — movement and docking

Vehicles are active objects, not just counters. The player selects a truck, chooses a valid destination, and watches or controls its movement.

Player actions:
- Select a vehicle and inspect its job.
- Assign a dock or holding position.
- Direct it along an allowed route.
- Stop, reroute, or wait.
- Align and secure it at a dock.
- Release it after loading/unloading is complete.

The initial 2D prototype can use discrete lanes and occupancy cells. Physics-based movement, collision, turning envelopes, and docking precision can be introduced as an optional simulation layer later. Do not imply that a visual path is physically validated unless the Physics adapter actually validates it.

### Loading dock — transfer control

A dock has a type/capability, approach path, occupancy state, service equipment, and work queue.

Player actions:
- Configure dock purpose: inbound, outbound, or flexible.
- Assign a vehicle.
- Start, pause, and complete loading or unloading.
- Inspect transfer progress and exceptions.
- Upgrade dock equipment or add staging capacity.

A dock is a constrained resource. A truck cannot unload merely because it is nearby; the dock, vehicle, and transfer operation must all be in compatible states.

### Internal warehouse — storage and sortation

The internal view is the heart of the experience. It should transition from the site overview into a readable cutaway/plan view showing cargo moving through receiving, identification, sorting, storage, picking, packing, and outbound staging.

Player actions:
- Inspect a cargo unit and its manifest/classification.
- Configure sorter rules and destination lanes.
- Change storage-zone assignments.
- Add or remove conveyor segments and sorters.
- Set priorities and exception handling.
- Inspect equipment health, capacity, utilization, and jams.
- Re-route cargo or send it to manual handling.

Bad designs should be playable:
- A sorter with ambiguous or incomplete rules creates an exception queue.
- A fast sorter feeding a slow conveyor merely moves the bottleneck downstream.
- A storage zone with insufficient access creates blocked picks.
- A shared aisle causes inbound put-away and outbound picking to interfere.
- Excessive automation can be a poor investment when volume is too low or maintenance capacity is inadequate.

### Outbound — order assembly and dispatch

Outbound work turns stored inventory into carrier-ready shipments.

Player actions:
- Select orders and priorities.
- Allocate available inventory.
- Pick and consolidate cargo.
- Route cargo to packing and staging.
- Assign a compatible outbound dock and carrier.
- Load, verify, and dispatch.

A shipment is not complete merely because it reaches the dock. The game should distinguish picked, packed, staged, loaded, departed, and delivered states.

## 6. Make the design problem visible

The player needs enough operational telemetry to diagnose the system without being buried in charts.

Always-visible site measures:
- Vehicles waiting at the gate.
- Vehicles in the yard and docks occupied.
- Inbound units received per simulation interval.
- Outbound units dispatched per simulation interval.
- Average and worst queue time.
- Work-in-progress by zone.
- Sorter and conveyor utilization.
- Blocked time and rehandling count.
- Orders at risk of missing their dispatch window.
- Available capacity versus occupied capacity.

The site should communicate the current bottleneck visually. Highlight a growing queue, starved machine, blocked route, overflowing buffer, or idle downstream station. Selecting the warning should take the player to the responsible object and show the causal chain.

Do not collapse all performance into a single score. A high throughput score that hides missed shipments, unsafe congestion, or excessive rehandling is a bad incentive.

## 7. Progression and ownership

Progression should expand the design space, not just inflate numbers.

### Early game — stabilize
- Learn gate, vehicle, dock, unload, sorter, storage, and dispatch interactions.
- Fix the inherited layout.
- Complete repeatable inbound and outbound job waves.
- Earn the first equipment and layout budget.

### Mid game — specialize
- Add dedicated inbound/outbound docks.
- Configure multiple sorter routes.
- Introduce distinct cargo classes and handling constraints.
- Add forklifts, pallet staging, packing stations, and maintenance capacity.
- Handle peak periods, urgent jobs, returns, and exceptions.

### Expansion — buy land and refit
- Purchase adjacent parcels.
- Expand the yard, docks, building footprint, and storage.
- Rebuild traffic circulation.
- Replace or relocate equipment.
- Choose between manual, semi-automated, and automated processes.
- Compare construction cost, operating cost, throughput, reliability, and flexibility.

### Advanced scenarios — operate a network
- Multiple buildings or sites.
- Different vehicle and cargo classes.
- Seasonal demand and variable arrival patterns.
- Equipment failures and maintenance windows.
- Supplier/customer service commitments.
- Optional contracts and competitive challenges.

The game should preserve a sandbox mode. Puzzle missions teach specific concepts; free-build mode lets players create their own layouts and deliberately test bad ones.

## 8. Difficulty and puzzle design

A good puzzle has:
- A clear objective and measurable success conditions.
- A visible starting layout and operating policy.
- A reproducible sequence of arrivals, orders, and incidents.
- More than one plausible solution.
- Explicit constraints and costs.
- Diagnostic evidence after failure.
- A reset/replay path.
- A comparison of the baseline and candidate design.

Avoid solutions that depend on hidden rules, arbitrary timers, or a single pixel-perfect layout. Reward resilient designs, not only peak throughput.

Scenario authors should be able to vary demand, arrival sequence, vehicle capability, cargo mix, equipment faults, deadlines, and budget without changing the core simulation engine.

## 9. Architecture and package proof

The Experience owns the logistics domain and composes reusable capabilities. DataWarehouse remains a storage substrate.

| Package / system | Intended role in the showcase | Boundary |
|---|---|---|
| **DataWarehouse** | Store compact live operational records: vehicles, jobs, cargo units, slots, equipment state, and work queues | In-memory fixed-record storage only; no logistics rules, persistence, or UI |
| **FSM_API** | Drive explicit state transitions for vehicle jobs, dock service, cargo handling, and equipment lifecycle | State-machine execution; domain policy remains in Warehouse Studio |
| **Physics** | Optional spatial movement, turning, collision, load, and machinery behavior | Only use physical results when the Physics model is actually connected and validated |
| **GUI** | Semantic interaction contracts for selecting, inspecting, assigning, configuring, and manipulating domain objects | UI presentation must not own logistics state |
| **Renderer / Visualize** | Site plan, cutaway, flow overlays, equipment state, and live diagnostics | Projection of domain state, not a second source of truth |
| **Economy** | Construction budgets, contracts, costs, income, and upgrade trade-offs | Economic policy remains above DataWarehouse |
| **StoryBuilder** | Author tutorial missions, scenario incidents, contracts, and narrative context | Scenario content is data; it does not silently override simulation rules |
| **CiAi** | Validate builds, tests, Pages evidence, and cross-repository integration status | No autonomous publish, release, deploy, or branch deletion |
| **Workshop / Experiences host** | Discover and compose the Warehouse Studio tools and present the experience in 2D, then spatially/VR | Authoritative host and composition surface; domain semantics remain in their owning systems |

### DataWarehouse demonstration targets

The showcase should deliberately exercise real library capabilities with representative records:

- Many compact vehicle, cargo, order, and equipment records in typed shelves.
- Generation-checked handles for live slot identity and safe reuse.
- Alive/dirty side-band tracking for lifecycle and work-to-process visibility.
- Dirty-slot enumeration to find operational records that need downstream evaluation.
- Capacity growth as the simulated site expands.
- Multiple shelves for independent record families.
- Allocation, reuse, and disposal under repeated scenario resets.

The showcase must not expose DataHandle, shelf IDs, native pointers, or raw memory addresses as game-domain identity. The domain layer owns stable IDs and maps them to current in-memory records. It must not assume DataShelf supports concurrent mutation. If workers process independent shelves, ownership and lifetime must be explicit; shared-shelf mutation requires coordination above the library.

### A useful proof, not a staged animation

The visual experience must be driven by actual domain state transitions and operations. If an animation is illustrative, label it as such. The first prototype may use a deterministic browser simulation to validate interactions, but it must clearly identify that it is not yet backed by the .NET DataWarehouse library. A later host adapter can replace the fixture while preserving the same domain contract.

## 10. Implementation sequence

1. **Playable paper design:** finalize the first site, object vocabulary, state machines, and scripted arrival wave.
2. **Deterministic 2D vertical slice:** gate admission, vehicle-to-dock assignment, unload, sort, storage, outbound staging, loading, and dispatch.
3. **Bad-design puzzle:** ship the intentionally flawed site, causal diagnostics, reset/replay, and before/after comparison.
4. **DataWarehouse adapter:** back high-volume live operational records with real typed shelves; test handle mapping, dirty processing, growth, reset, and disposal.
5. **FSM_API integration:** make operational state transitions inspectable and testable.
6. **Layout editor and upgrades:** move/replace equipment, configure routes and sorter rules, then add land and refit mechanics.
7. **Physics and richer presentation:** add spatial behavior where it materially improves the experience; keep 2D and VR interaction semantics aligned.
8. **Scenario authoring and evidence:** integrate StoryBuilder-authored scenarios and CiAi validation evidence.

Each step must have its own acceptance tests. Do not claim package integration because a page merely names the package.

## 11. First vertical-slice acceptance

The first playable build is ready for review when a player can:

- Admit an inbound vehicle through the guard shack.
- Assign it to a valid inbound dock.
- Route it through the yard without occupying blocked space.
- Start and complete unloading.
- Observe cargo being classified and routed by configurable sorter rules.
- Place cargo into storage and inspect its location.
- Create an outbound shipment from available stock.
- Stage, dock, load, verify, and dispatch an outbound vehicle.
- Observe at least one deliberately bad layout create a diagnosable bottleneck.
- Change the layout or rules, replay the same scenario, and compare measurable results.
- Reset without corrupting the baseline scenario.

The first vertical slice does not require land purchases, multiplayer, persistent economy, full physics, or VR. Those are progression milestones, not prerequisites for proving the core warehouse-flow puzzle.

## 12. Boundaries and open decisions

- This document is an experience proposal, not evidence that the game or any adapter exists.
- DataWarehouse does not become a durable game database or logistics domain model.
- DataWarehouse does not gain dependencies on FSM_API, Physics, GUI, Renderer, Economy, StoryBuilder, or Workshop.
- No thread-safety guarantee is inferred from multiple shelves; shelf access and disposal rules still apply.
- No performance claim is made until the real adapter is benchmarked against a named workload and source revision.
- The first 2D prototype should validate the interaction loop before investing in full 3D/VR presentation.
- Exact progression balance, currency, construction pricing, and scenario difficulty should be tuned from playtests, not invented as production economics.

## 13. Related source material

- [DataWarehouse architecture and domain model](../Architecture-and-Domain.md)
- [DataWarehouse API and lifecycle contract](../api/DataShelf.md)
- [SURPS warehouse and data-center sourcebooks](../SURPS/README.md)
- [SURPS facility scenario packs](../SURPS/Facility-Scenario-Packs-Inventories-Rosters-Schedules-and-Incidents.md)
- [The Singularity Workshop](https://github.com/TrentBest/TheSingularityWorkshop.Workshop)

<p align="center"><img src="https://raw.githubusercontent.com/TrentBest/FSM_API/master/Documentation/Branding/TheSingularityWorkshop.png" alt="The Singularity Workshop" width="200" /></p>
