# RouteGraph Benchmark & Verification Results

- Movement XML: `data/PlayerMovement.PseudoregaliaBaseline.xml` (Loaded: True)
- Core Language Version: C# 9.0 (the same files the Unity demo compiles, `src/RouteGraph.Core/`)
- WallRide: last ability to be acquired (P5), `WallRun` curves integrated directly from XML
- Grapple: Excluded | WallKick + AirKick: Combined (`AbilityMask.WallKick`)

## 1. Core Unit & Edge-Case Checks

- **PASS** `ParallelEdgeCounting`: Paths=1, Plans=2, MinTime=0.5500s
- **PASS** `StartEqualsGoal`: 1 path, 1 empty plan, 0.0s across DFS/Dijkstra/A*
- **PASS** `UnreachableGoal`: 0 paths, 0 plans, no time across DFS/Dijkstra/A*
- **PASS** `AStarConsistencyFallback`: FallbackTriggered=True, A*=2.5000s, Dijkstra=2.5000s
- **PASS** `DfsTimeoutReportsUnknown`: TimedOut=True, PathCount=null, PlanCount=null, Elapsed=50.0ms
- **PASS** `XmlPhysicsSlideJump`: 9.0m OK (0.8262s), 9.5m rejected
- **PASS** `XmlPhysicsWallRide`: 7.5m wall ride OK (1.0543s, integrated from WallRun curves)
- **PASS** `XmlPhysicsAirBackflip`: dy=3.0m OK (0.9941s), dy=3.6m rejected

## 6. Playable Map Support Check

- Anchors checked: **54** | Walk/Slide edges checked: **47** | WallRide/SlideJump gaps checked: **4** | Blocks: **64**
- **PASS** Every anchor and every Walk/Slide edge has ground under it, no walkway is steeper than 45 degrees, and every WallRide/SlideJump edge crosses a real gap.

## 7. Unlisted Move Check

- Ground anchors: **51** | Unlisted moves that are physically possible pad edge to pad edge: **215** (jump 159, ledge grab 9, pound jump 47)
- **PASS** None of them shortens the route of any profile, so the listed graph does not miss a shortcut of these kinds.
- Not covered by this check: slide jumps, wall kicks and wall rides off surfaces the graph does not list, and standing on top of a wall.

## 8. Wall And Replay Path Check

- Walls: **12** | Caps: **8** | Replay paths sampled: **94**
- **PASS** Every wall is at least 1 m thick and carries a cap that overhangs each face by 0.7 m or more and is thinner than 0.4 m; no wall hangs less than 2 m above a floor (low-door lintels apart); no replay path enters a block.

## 2. Accuracy Experiment (Synthetic Graphs: 6 / 8 / 10 / 12 nodes)

| Nodes | Seed | Edges | Paths | Plans | DFS (s) | Dijkstra (s) | A* (s) | Max Diff (s) | Unreachable Check | Status |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :---: | :---: |
| 6 | 601 | 9 | 2 | 6 | 2.422002 | 2.422002 | 2.422002 | 0.00E+000 | PASS | PASS |
| 6 | 602 | 10 | 4 | 9 | 2.178384 | 2.178384 | 2.178384 | 0.00E+000 | PASS | PASS |
| 6 | 603 | 9 | 2 | 6 | 4.578216 | 4.578216 | 4.578216 | 0.00E+000 | PASS | PASS |
| 6 | 604 | 11 | 6 | 13 | 2.100284 | 2.100284 | 2.100284 | 0.00E+000 | PASS | PASS |
| 6 | 605 | 10 | 3 | 8 | 4.409378 | 4.409378 | 4.409378 | 0.00E+000 | PASS | PASS |
| 8 | 801 | 14 | 2 | 12 | 6.462310 | 6.462310 | 6.462310 | 0.00E+000 | PASS | PASS |
| 8 | 802 | 17 | 9 | 34 | 3.575321 | 3.575321 | 3.575321 | 0.00E+000 | PASS | PASS |
| 8 | 803 | 17 | 10 | 36 | 3.700502 | 3.700502 | 3.700502 | 0.00E+000 | PASS | PASS |
| 8 | 804 | 15 | 4 | 18 | 3.987091 | 3.987091 | 3.987091 | 0.00E+000 | PASS | PASS |
| 8 | 805 | 17 | 10 | 33 | 3.233812 | 3.233812 | 3.233812 | 0.00E+000 | PASS | PASS |
| 10 | 1001 | 22 | 24 | 108 | 4.044538 | 4.044538 | 4.044538 | 0.00E+000 | PASS | PASS |
| 10 | 1002 | 24 | 45 | 188 | 4.451699 | 4.451699 | 4.451699 | 0.00E+000 | PASS | PASS |
| 10 | 1003 | 20 | 8 | 54 | 6.569326 | 6.569326 | 6.569326 | 0.00E+000 | PASS | PASS |
| 10 | 1004 | 21 | 9 | 64 | 6.080720 | 6.080720 | 6.080720 | 0.00E+000 | PASS | PASS |
| 10 | 1005 | 23 | 30 | 141 | 4.214345 | 4.214345 | 4.214345 | 0.00E+000 | PASS | PASS |
| 12 | 1201 | 26 | 20 | 216 | 6.379663 | 6.379663 | 6.379663 | 0.00E+000 | PASS | PASS |
| 12 | 1202 | 26 | 20 | 198 | 8.235575 | 8.235575 | 8.235575 | 0.00E+000 | PASS | PASS |
| 12 | 1203 | 28 | 80 | 540 | 6.217828 | 6.217828 | 6.217828 | 0.00E+000 | PASS | PASS |
| 12 | 1204 | 25 | 16 | 162 | 5.666606 | 5.666606 | 5.666606 | 0.00E+000 | PASS | PASS |
| 12 | 1205 | 24 | 8 | 108 | 8.432939 | 8.432939 | 8.432939 | 0.00E+000 | PASS | PASS |

## 3. Ability Progression Experiment (Single Demo Room, Fixed Start -> Goal)

- Room anchors: **54** | Total directed edges: **94**

| Profile | Available Edges | Reachable Nodes | Newly Opened Landmarks | Simple Paths | Action Plans | Min Time (s) | Delta vs Prev (s) | Dijkstra Exp | A* Exp | Optimal Action Sequence |
| --- | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| P0: Base (Walk, Jump, Ledge, Drop) | 52 | 40/54 | — | 32 | 32 | 42.397 | — | 40 | 38 | `Walk -> Jump -> Jump -> Jump -> Jump -> Walk -> Jump -> Walk -> Walk -> Jump -> Walk -> Jump -> Walk -> Walk -> LedgeGrab -> LedgeGrab -> LedgeGrab -> LedgeGrab -> Walk -> Walk -> Jump -> Jump -> Jump -> Walk -> Walk -> Jump -> Walk -> Jump -> Walk` |
| P1: + Slide | 74 | 43/54 | s4_l0_1_door, s5_l0_1_door, s5_l0_2_pad | 40 | 1294704 | 29.205 | -13.191s | 39 | 35 | `SlideHop -> Jump -> Jump -> Jump -> Jump -> Walk -> Jump -> Slide -> SlideHop -> Jump -> Walk -> Jump -> SlideHop -> SlideHop -> LedgeGrab -> LedgeGrab -> LedgeGrab -> LedgeGrab -> SlideHop -> SlideHop -> Jump -> Jump -> Jump -> SlideHop -> Slide -> Jump -> Jump` |
| P2: + WallKick / AirKick | 77 | 46/54 | s3_l0_2_shaft, s3_l0_3_run, hub4 | 80 | 1438560 | 27.740 | -1.465s | 42 | 38 | `SlideHop -> Jump -> Jump -> Jump -> Jump -> Walk -> Jump -> Slide -> SlideHop -> Jump -> Walk -> Jump -> SlideHop -> SlideHop -> LedgeGrab -> LedgeGrab -> LedgeGrab -> LedgeGrab -> SlideHop -> Slide -> WallKickAscent -> Walk -> Slide -> Jump -> Jump` |
| P3: + GroundPound / HighJump | 79 | 49/54 | s2_l0_1_pound, s2_l0_2_run, hub3 | 160 | 1598400 | 23.142 | -4.597s | 45 | 40 | `SlideHop -> Jump -> Jump -> Jump -> Jump -> Walk -> Jump -> Slide -> SlideHop -> Jump -> Walk -> Jump -> SlideHop -> Walk -> WallKickAscent -> Walk -> PoundJump -> Walk -> Slide -> WallKickAscent -> Walk -> Slide -> Jump -> Jump` |
| P4: + SlideJump | 82 | 51/54 | s1_l0_1_leap_air, hub2 | 200 | 2530800 | 20.724 | -2.418s | 47 | 41 | `Slide -> Jump -> Jump -> Jump -> Jump -> Walk -> Jump -> SlideJumpRun -> PoundJump -> Slide -> SlideJump -> Walk -> Walk -> WallKickAscent -> Walk -> PoundJump -> Walk -> Slide -> WallKickAscent -> Walk -> Slide -> Jump -> Jump` |
| P5: + WallRide | 84 | 54/54 | s1_l0_2_ride_air, s1_l0_3_kick_air, hub1 | 300 | 2671400 | 17.670 | -3.054s | 50 | 44 | `SlideJump -> WallRide -> WallKickAscent -> WallRide -> Walk -> PoundJump -> Slide -> SlideJump -> Walk -> Walk -> WallKickAscent -> Walk -> PoundJump -> Walk -> Slide -> WallKickAscent -> Walk -> Slide -> Jump -> Jump` |
| P6: + AirBackflip | 85 | 54/54 | — | 300 | 2938540 | 17.062 | -0.608s | 50 | 43 | `SlideJump -> WallRide -> WallKickAscent -> WallRide -> Walk -> PoundJump -> Slide -> SlideJump -> Walk -> Walk -> WallKickAscent -> Walk -> PoundJump -> Walk -> Slide -> WallKickBackflip -> Walk -> Slide -> Jump -> Jump` |

### Named Landmark & Strict Improvement Assertions

| Profile | Ability moves of the optimal plan, stage 1 to stage 5 | Jumps and ledge grabs |
| --- | --- | ---: |
| P0 | jumps only  |  jumps only  |  jumps only  |  jumps only  |  jumps only | 16 |
| P1 | jumps only  |  jumps only  |  jumps only  |  jumps only  |  LowSlide | 16 |
| P2 | jumps only  |  jumps only  |  jumps only  |  LowSlide -> WallKickAscent  |  LowSlide | 13 |
| P3 | jumps only  |  jumps only  |  WallKickAscent -> PoundJump  |  LowSlide -> WallKickAscent  |  LowSlide | 9 |
| P4 | jumps only  |  PoundJump -> SlideJump  |  WallKickAscent -> PoundJump  |  LowSlide -> WallKickAscent  |  LowSlide | 7 |
| P5 | SlideJump -> WallRide -> WallKickAscent -> WallRide  |  PoundJump -> SlideJump  |  WallKickAscent -> PoundJump  |  LowSlide -> WallKickAscent  |  LowSlide | 2 |
| P6 | SlideJump -> WallRide -> WallKickAscent -> WallRide  |  PoundJump -> SlideJump  |  WallKickAscent -> PoundJump  |  LowSlide -> WallKickBackflip  |  LowSlide | 2 |

- **PASS** Stage gates bottom to top are WallRide, SlideJump, PoundJump, WallKick, Slide: each profile takes exactly the gates it owns and leaves the course line at the others
- **PASS** P5 chains a slide jump straight into a wall ride, and a wall kick straight into a wall ride
- **PASS** P4 combines a pound jump with a slide jump
- **PASS** P3 chains a wall kick straight into a pound jump
- **PASS** P2 slides under a low door straight into a wall-kick shaft
- **PASS** P6 takes the stage 4 shaft with one kick and an air backflip in place of two kicks (0.61s faster than P5)
- **PASS** Every unlock from P2 on adds one stage that needs two different abilities chained (P1 0, P2 1, P3 2, P4 3, P5 4)
- **PASS** Slide alone opens exactly one passage: the low door below the summit
- **PASS** P0 reaches the summit on foot: planks and ramps, 12 jumps and 4 ledge grabs, in 42.4 s (aim: about 40 s; the user accepted a little over, 2026-12-07)
- **PASS** The goal is the highest anchor of the course (26.2 m above the start)
- **PASS** The anchors of the course span 71 m in length and 27 m in width (54 anchors, 94 edges)
- **PASS** The crown of the spire is in view from the start pad: 5 of 9 sight lines across it are clear
- **PASS** The slide-jump gaps are rejected for a plain jump
- **PASS** Stage 2 gap 10.8 m under a slab 2.5 m up: with an air kick the longest slide hop that fits reaches 10.2 m, the slide jump 11.37 m (9.17 m without the kick)
- **PASS** The pound-jump ledges are above ledge-grab reach
- **PASS** The wall-kick shafts are above the pound-jump peak
- **PASS** Every unlock P0 -> P1 -> P2 -> P3 -> P4 -> P5 cuts the minimum time by more than 1 s
- **PASS** All abilities: 17.7s, against 42.4s with none, 29.2s with Slide only and 23.1s with three abilities

### Time against the baseline

| Profile | Min Time (s) | Saved vs P0 (s) | Share of P0 time |
| --- | ---: | ---: | ---: |
| P0: Base (Walk, Jump, Ledge, Drop) | 42.40 | 0.00 | 100% |
| P1: + Slide | 29.21 | 13.19 | 69% |
| P2: + WallKick / AirKick | 27.74 | 14.66 | 65% |
| P3: + GroundPound / HighJump | 23.14 | 19.25 | 55% |
| P4: + SlideJump | 20.72 | 21.67 | 49% |
| P5: + WallRide | 17.67 | 24.73 | 42% |
| P6: + AirBackflip | 17.06 | 25.33 | 40% |

## 4. Control Group Experiment

- **PASS** Uniform cost scaling (`×2.5` on all edges, P0): Optimal route unchanged (`True`), total time `42.3968s -> 105.9921s` (exact `×2.5`).
- **PASS** Selective action speedup (`Walk` `×0.25` duration on P0): Optimal plan changed (`True`), `42.3968s -> 19.6396s` (walking round the plank corners replaces the jumps that cut them).

## 5. Scalability Experiment (50 / 100 / 250 / 500 nodes, 10 seeds × 3 pairs × 5 repeats)

| Nodes | Avg Edges | Queries | Dijkstra Median (ms) | Dijkstra p95 (ms) | A* Median (ms) | A* p95 (ms) | Dijkstra Mean Exp | A* Mean Exp | Node Reduction | Agreement |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :---: |
| 50 | 345 | 150 | 0.0217 | 0.0517 | 0.0624 | 0.1070 | 26.5 | 17.0 | 35.9% | PASS |
| 100 | 694 | 150 | 0.0298 | 0.1109 | 0.0925 | 0.1620 | 42.3 | 24.1 | 43.0% | PASS |
| 250 | 1730 | 150 | 0.0774 | 0.1890 | 0.1321 | 0.2297 | 95.4 | 51.9 | 45.5% | PASS |
| 500 | 3466 | 150 | 0.1659 | 0.3295 | 0.1741 | 0.3281 | 264.7 | 149.6 | 43.5% | PASS |

## 9. Other Shortest-Path Algorithms (console tool only)

The module's routes come from Dijkstra. This section runs the algorithms it does not use on the same graphs. "Work" is nodes settled for Dijkstra, A* and the bidirectional search, and edges relaxed for the others.

### Demo room (54 anchors), start to summit

| Profile | Enabled edges | Dijkstra (s) | A* | DAG DP | Bellman-Ford | Floyd-Warshall | Bidirectional | Work: Dijkstra / A* / DAG / B-F / Bidir | BFS fewest moves: time (s), moves | Optimal: moves |
| --- | ---: | ---: | :---: | :---: | :---: | :---: | :---: | --- | --- | ---: |
| P0 | 52 | 42.397 | same | same | same | same | same | 40 / 38 / 44 / 104 / 43 | 42.397, 29 | 29 |
| P1 | 74 | 29.205 | same | same | same | same | same | 39 / 35 / 67 / 148 / 43 | 29.205, 27 | 27 |
| P2 | 77 | 27.740 | same | same | same | same | same | 42 / 38 / 71 / 231 / 44 | 27.740, 25 | 25 |
| P3 | 79 | 23.142 | same | same | same | same | same | 45 / 40 / 76 / 316 / 47 | 23.142, 24 | 24 |
| P4 | 82 | 20.724 | same | same | same | same | same | 47 / 41 / 80 / 410 / 43 | 20.724, 23 | 23 |
| P5 | 84 | 17.670 | same | same | same | same | same | 50 / 44 / 84 / 504 / 50 | 17.670, 20 | 20 |
| P6 | 85 | 17.062 | same | same | same | same | same | 50 / 43 / 85 / 510 / 48 | 17.062, 20 | 20 |

- **PASS** For every profile A*, DAG DP, Bellman-Ford, Floyd-Warshall and bidirectional Dijkstra give Dijkstra's minimum time. The room's edges form no cycle, so DAG DP applies. BFS minimises the number of moves, not the time, and is listed for contrast.

### Synthetic graphs (10 seeds x 3 pairs x 5 repeats per size; Floyd-Warshall once per graph)

| Nodes | Avg edges | Acyclic graphs | Dijkstra med (ms) | A* med (ms) | Bidirectional med (ms) | Bellman-Ford med (ms) | DAG DP med (ms) | Floyd-Warshall med (ms, all pairs) | Settled: Dijkstra / A* / Bidir | BFS fewest moves slower than optimal | Agreement |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- | :---: |
| 50 | 345 | 0 / 10 | 0.0092 | 0.0336 | 0.0301 | 0.0220 | n/a (cyclic) | 0.096 | 26.5 / 17.0 / 17.0 | 11 of 30 pairs, 7% longer on average | PASS |
| 100 | 694 | 0 / 10 | 0.0120 | 0.0489 | 0.0584 | 0.0339 | n/a (cyclic) | 0.532 | 42.3 / 24.1 / 30.0 | 12 of 30 pairs, 7% longer on average | PASS |
| 250 | 1730 | 0 / 10 | 0.0327 | 0.0771 | 0.1101 | 0.0708 | n/a (cyclic) | 6.338 | 95.4 / 51.9 / 66.7 | 16 of 30 pairs, 8% longer on average | PASS |
| 500 | 3466 | 0 / 10 | 0.0584 | 0.0735 | 0.1406 | 0.1305 | n/a (cyclic) | 46.155 | 264.7 / 149.6 / 178.0 | 24 of 30 pairs, 8% longer on average | PASS |

- Times are medians of single queries on one machine and move from run to run; the settled-node counts and the agreement do not. The four algorithms of this section build their own list of enabled edges on every query, which Dijkstra and A* do not, so their times carry that extra cost.
- BFS here returns the fastest of the routes with the fewest moves. In the demo room that is the optimal route for every profile; on the synthetic graphs it often is not.

