# RouteGraph: Ability-Aware Navigation in a 3D Action Platformer

*DCCS309 Algorithms, Fall 2026 · Group C4 (solo) · Daehyun Jo (2017270194)*

![The demo course in Unity: a five-stage tower climb](docs/figures/hero.jpg)

**Presentation video (17 min):** [Google Drive](https://drive.google.com/file/d/1nst6_oGUclkj6lnY8COUx5FwS8VlntzM/view?usp=sharing)

In an action platformer, what a character can reach depends on its movement abilities: a slide, a wall kick, a slide jump. This project turns a platformer level into a graph and uses three algorithms (exhaustive depth-first search, Dijkstra and A\*) to measure exactly how each new ability changes **where** the character can go and **how fast** it gets there.

**Key results**

- Seven ability profiles cut the optimal climb from **42.4 s to 17.1 s** (−60%) and grow the reachable anchors from **40 to 54**.
- Adding one ability (the slide) turned **32 routes into 40**, but **32 action plans into 1,294,704**. Parallel edges multiply plans, and a simple graph would hide this.
- A\* settled **36–46% fewer nodes** than Dijkstra, but at this scale it was **not faster**: every query already finishes in well under a millisecond.
- From P3 on, the real character in Unity finished **0.8–3.1 s faster** than the graph predicted. The model is an estimate, not a lower bound.

---

## 1. The problem

The proposal fixed one rule: **same room, same goal, different abilities.** The level, the start pad and the summit stay fixed; only the character's ability set changes. For each ability profile we ask three questions:

1. **Which movement actions can this character use at all?**
2. **How many different ways reach the goal?** Counted both as *routes* (sequences of places) and as *plans* (sequences of actions).
3. **Which plan reaches the goal in the least time?**

There was also a design goal for the demo level: every new ability should open places that were unreachable before, create a shortcut, and make that shortcut visible on screen, not only in a table.

## 2. The model: a directed multigraph

| Graph element | Meaning in the game |
| --- | --- |
| Node (54) | An **anchor**: a place where the character lands or takes off |
| Edge (94) | A **movement action** (walk, jump, ledge grab, slide, wall kick, pound jump, slide jump, wall ride, air backflip) |
| Edge data | the action, the ability it requires, and a positive duration in seconds |
| Ability profile | a bit mask; filtering the edges by the mask gives that character's graph |

**Edge costs are computed, not guessed.** `MovementPhysics.cs` reads the game's own movement file (`data/PlayerMovement.PseudoregaliaBaseline.xml`): walking is 5.5 m/s, a jump peaks at 2.064 m under g = 19.62 m/s², a slide jump covers 9.17 m (11.37 m with an air kick), and the wall-ride curves are integrated over 0–4 s. Gaps are checked both ways: the 10.8 m stage-2 gap must *fail* for a plain jump and succeed for a slide jump.

**Why "multi".** Between the same two anchors there can be several edges, for example *walk* and *slide*. They are different decisions with different times, so both are kept. That is why routes and plans differ:

- a **route** is a sequence of anchors,
- a **plan** is a sequence of actions,
- two anchors joined by a walk edge and a slide edge give **one route but two plans**.

Only **simple** paths (no anchor visited twice) are counted; otherwise the counts are unbounded.

The seven profiles are cumulative, in the order the demo hands out abilities:

| Profile | Adds | Opens (stage gate) |
| --- | --- | --- |
| P0 | walk, jump, ledge grab, drop | the way round every stage |
| P1 | Slide | the low door below the summit (stage 5) |
| P2 | Wall kick / air kick | a 2-kick shaft after a slide (stage 4) |
| P3 | Pound jump | ledges above ledge-grab reach (stage 3) |
| P4 | Slide jump | the 10.8 m gap (stage 2) |
| P5 | Wall ride | the wall-ride chain at the bottom (stage 1) |
| P6 | Air backflip | a one-kick shortcut in stage 4 |

## 3. The solutions

| Algorithm | Role | What it returns | Cost |
| --- | --- | --- | --- |
| Exhaustive DFS | naive baseline | exact route and plan counts, plus the fastest plan | exponential in the number of simple paths; runs under a time limit and reports counts as **unknown** if it stops early |
| Dijkstra (binary heap) | better algorithm | the exact minimum-time plan | O((V + E) log V) [1] |
| A\* | comparison | the same optimum, exploring fewer nodes | O((V + E) log V) worst case [2] |

The A\* heuristic is the straight-line distance to the goal divided by the speed of the fastest move the profile can use. A heuristic is only safe if it is **consistent**, h(u) ≤ cost(u, v) + h(v) for every edge. Before each query `RouteSolvers.RunAStar` checks this on every enabled edge; if one edge breaks it, A\* falls back to h = 0, which is exactly Dijkstra. A\* can therefore never return a wrong answer.

All plans in the video and all optimal times below come from **Dijkstra**. A\* is a comparison and always returns the same optimum.

## 4. Results: what each ability buys

![Graph optimum and recorded run per profile](docs/figures/time-by-profile.png)

| Profile | Usable edges | Reachable anchors | Routes | Plans | Graph optimum (s) | Recorded run (s) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| P0 | 52 | 40/54 | 32 | 32 | 42.40 | 42.43 |
| P1 +Slide | 74 | 43/54 | 40 | 1,294,704 | 29.21 | 30.20 |
| P2 +WallKick | 77 | 46/54 | 80 | 1,438,560 | 27.74 | 28.22 |
| P3 +PoundJump | 79 | 49/54 | 160 | 1,598,400 | 23.14 | 22.37 |
| P4 +SlideJump | 82 | 51/54 | 200 | 2,530,800 | 20.72 | 19.00 |
| P5 +WallRide | 84 | 54/54 | 300 | 2,671,400 | 17.67 | 14.60 |
| P6 +Backflip | 85 | 54/54 | 300 | 2,938,540 | 17.06 | 14.47 |

The recorded run is goal mark minus start mark in the result file the Unity demo wrote for each profile. The files and the scripts that produced them are in [`runs/`](runs/README.md).

Two properties hold for every step, and the benchmark asserts them automatically: **the reachable set never shrinks and the minimum time never increases.** That follows from the model, because an ability only *adds* edges.

The largest single gain is the slide (−13.2 s): slide hops at 12 m/s replace walking on every flat stretch. The air backflip is the smallest (−0.61 s in the graph, −0.13 s in the game) and opens no new anchor, so we do not claim a large effect for it.

## 5. Why a multigraph matters

![Routes versus plans on a log scale](docs/figures/routes-vs-plans.png)

From P0 to P1 the number of routes grows from 32 to 40, while the number of plans grows from 32 to 1,294,704. The slide adds a parallel edge next to many walk edges, and every parallel edge on a route multiplies the plans along it. A simple graph keeps one edge per anchor pair and cannot express "walk here, slide there".

This is also the main trade-off between the algorithms. **Exact counting is exponential** and is only an analysis feature for small rooms. **Dijkstra and A\* never enumerate plans**: they keep the best arrival time per anchor, so they stay fast.

## 6. Is it correct?

- **Cross-check on random graphs.** 20 synthetic graphs (6, 8, 10, 12 nodes; parallel edges and unreachable goals included): DFS, Dijkstra and A\* return the same minimum time on all of them; the largest difference is 0.
- **Control experiments from the proposal.** Multiplying every edge cost by 2.5 keeps the optimal route and scales the time exactly (42.40 s → 105.99 s). Making only walking 4× faster *changes* the plan (42.40 s → 19.64 s), because walking round the plank corners beats jumping across them.
- **Edge cases.** Start equal to goal, an unreachable goal, the A\* fallback and the DFS time limit all pass.
- **Other algorithms, after the presentation.** On the demo room, DAG dynamic programming, Bellman-Ford, Floyd-Warshall and bidirectional Dijkstra all reproduce Dijkstra's minimum time for every profile ([docs/benchmark-results.md](docs/benchmark-results.md), section 9). BFS minimises the number of moves, not time, and is listed only for contrast.

## 7. Trade-off: A\* versus Dijkstra

![Nodes settled and time per query](docs/figures/scalability.png)

Random graphs with 50–500 nodes, 10 seeds × 3 start–goal pairs × 5 timed repeats per size:

| Nodes | Dijkstra settled | A\* settled | Reduction | Dijkstra median (ms) | A\* median (ms) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 50 | 26.5 | 17.0 | 35.9% | 0.022 | 0.062 |
| 100 | 42.3 | 24.1 | 43.0% | 0.030 | 0.093 |
| 250 | 95.4 | 51.9 | 45.5% | 0.077 | 0.132 |
| 500 | 264.7 | 149.6 | 43.5% | 0.166 | 0.174 |

A\* explores fewer nodes, but its median time is higher at every size. When a query takes a tenth of a millisecond, computing the heuristic costs more than the nodes it saves. The demo room shows the same pattern: Dijkstra settles 39–50 of the 54 anchors and A\* 35–44. The honest conclusion is that **A\* explores less but gives no time gain at this scale**, which is what the proposal said we would not assume. The gap narrows at 500 nodes, so a larger or denser level could change the answer.

Because the course only moves forward, its graph has **no cycles**, so a dynamic program in topological order finds the shortest time in O(V + E) [3]. Section 9 of the results confirms it gives the same optimum; it is the most natural choice for this specific map, while Dijkstra stays correct for levels with loops.

## 8. Model versus reality

Every recorded time comes from one scripted replay of the real character in Unity, not from a human player. The replay scripts are generated from the graph's optimal plans by `runs/make_plan_route.py`, and the result files are in `runs/results/` ([details](runs/README.md)).

- **P0–P2:** the real run is within one second of the graph.
- **P3–P6:** the real run is 0.8–3.1 s **faster**. The edge times for wall kicks, pound jumps and wall rides are conservative; along a wall the character keeps more speed than the edge cost assumes. The graph optimum is therefore a model, not a lower bound for real play.
- **An unlisted move.** The stage-2 gap can be crossed *without* the slide jump, using a low jump, an air kick and quick wall kicks on a corner. That move is not in the graph. We kept it in the report because it shows what any predefined graph can miss.

## 9. Limits and next steps

**Limits.** Static platforms; fixed abilities during one query; no momentum, cooldowns or combat; edge times are estimates from the movement data; one scripted replay per profile.

**Planned in the proposal but not measured.**
- Exhaustive DFS was run on the demo room and the 6–12-node graphs only, so there is no DFS completion rate under a 1 s limit for the 50–500-node graphs.
- Frontier (priority-queue) size was not recorded.
- Rebuilding the graph after a change of profile, start or goal was not timed separately from the search.

**Questions from the presentation Q&A.**
- *Counting on a DAG* (group B2). The course has no cycles, so routes and plans could also be counted in O(V + E) by summing path counts in topological order. The DFS counter is kept because it also works on levels with loops, where only simple paths are counted.
- *Speed carried between moves* (group B1). If the speed at the end of one move changed the time of the next, a node of anchors alone would break Dijkstra's optimality. The state would have to become (anchor, arrival-speed band), which keeps every edge cost fixed and non-negative at the price of more states.
- *Pruning parallel edges* (group A4). For the minimum time alone, keeping only the fastest edge between two anchors gives the same optimum. All parallel edges are kept here because the plan counts and the chosen action need them. The effect of pruning on search time was not measured.

**Next.** Learn edge times from recorded runs instead of the conservative estimates; add the moves the replays discovered; and use the graph as a level-design tool that checks a level for ability locks and dead ends before anyone plays it.

---

## Repository layout

```
src/RouteGraph.Core/   pure C# 9 core, no Unity dependency (the same files the Unity demo compiles)
  RouteGraphTypes.cs       multigraph, abilities, edges
  MovementPhysics.cs       edge durations and reachability from the movement XML
  RouteSolvers.cs          exhaustive DFS, Dijkstra, A* with the consistency check
  DemoRoomDefinition.cs    the 54-anchor demo course
  SyntheticGraphGenerator.cs random graphs for the accuracy and scalability tests
bench/                 console benchmark: all checks and experiments, other shortest-path algorithms
data/                  the game's movement parameters
docs/                  benchmark-results.md and the figures in this README
runs/                  replay scripts, their generator and the result files of the real character (runs/README.md)
tools/make_figures.py  draws the figures from the published numbers
```

The Unity scene, the visualiser and the character are part of a larger game project and are not included.

## How to run

Requires the .NET 10 SDK.

```bash
dotnet run --project bench/RouteGraphBench.csproj -c Release -- tests       # checks only, a few seconds
dotnet run --project bench/RouteGraphBench.csproj -c Release -- route P5    # optimal plan for one profile
dotnet run --project bench/RouteGraphBench.csproj -c Release                # everything; rewrites docs/benchmark-results.md
dotnet run --project bench/RouteGraphBench.csproj -c Release -- compare     # DAG DP, Bellman-Ford, Floyd-Warshall, bidirectional, BFS
```

The timings in `docs/benchmark-results.md` and in this README were measured on a Windows 11 Pro desktop with an AMD Ryzen 5 7500F (6 cores) and 32 GB of RAM. Timing columns change from machine to machine; counts, optima, settled nodes and agreement do not. A rerun on a different machine reproduced all of them exactly, and A\* was again slower than Dijkstra at every size.

## References

1. E. W. Dijkstra, "A note on two problems in connexion with graphs," *Numerische Mathematik*, 1, 269–271, 1959.
2. P. E. Hart, N. J. Nilsson and B. Raphael, "A formal basis for the heuristic determination of minimum cost paths," *IEEE Trans. Systems Science and Cybernetics*, 4(2), 100–107, 1968.
3. T. H. Cormen, C. E. Leiserson, R. L. Rivest and C. Stein, *Introduction to Algorithms*, 4th ed., MIT Press, 2022 (single-source shortest paths in DAGs, Bellman-Ford; all-pairs Floyd-Warshall).

## Credits and AI use

The character shown in the video and the hero image is Unity-chan, © Unity Technologies Japan/UCL. AI coding assistants helped write parts of the solver, benchmark, figures and this README. Every number here comes from running the code in this repository or from the recorded replays in `runs/`.
