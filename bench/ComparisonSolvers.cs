using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using OhMyGame.Prototype.RouteGraph;

namespace RouteGraphBench
{
    /// <summary>
    /// Experiment 9: the shortest-path algorithms the module does not use, run on the same graphs as Dijkstra and A*.
    /// They live in the console tool only; the Unity demo and the route scripts keep using RouteSolvers.
    ///   DAG DP           relax the edges in topological order; needs an acyclic graph
    ///   Bellman-Ford     passes over all edges until nothing changes
    ///   Floyd-Warshall   all pairs at once
    ///   Bidirectional    Dijkstra from the start and, on reversed edges, from the goal
    ///   BFS              fewest moves (the fastest route among those), not least time: a different objective
    /// </summary>
    internal static class ComparisonExperiment
    {
        private sealed class Outcome
        {
            public double? Time;       // null: goal not reached
            public long Work;          // edges relaxed (settled nodes for the bidirectional search)
            public int Moves;          // edges of the route found (BFS only)
            public double Ms;
            public bool Applicable = true;
        }

        private static List<RouteEdge>[] Enabled(RouteMultigraph g, AbilityMask abilities)
        {
            var outgoing = new List<RouteEdge>[g.NodeCount];
            for (int i = 0; i < g.NodeCount; i++) outgoing[i] = new List<RouteEdge>();
            foreach (RouteEdge e in g.Edges)
            {
                if (e.IsEnabledFor(abilities)) outgoing[e.FromIndex].Add(e);
            }

            return outgoing;
        }

        /// <summary>Kahn's order over the enabled edges, or null when they contain a cycle.</summary>
        private static int[] TopologicalOrder(List<RouteEdge>[] outgoing)
        {
            int n = outgoing.Length;
            var indegree = new int[n];
            foreach (List<RouteEdge> list in outgoing)
            {
                foreach (RouteEdge e in list) indegree[e.ToIndex]++;
            }

            var order = new int[n];
            int head = 0, tail = 0;
            for (int i = 0; i < n; i++)
            {
                if (indegree[i] == 0) order[tail++] = i;
            }

            while (head < tail)
            {
                int u = order[head++];
                foreach (RouteEdge e in outgoing[u])
                {
                    if (--indegree[e.ToIndex] == 0) order[tail++] = e.ToIndex;
                }
            }

            return tail == n ? order : null;
        }

        private static Outcome DagDp(RouteMultigraph g, AbilityMask abilities, int start, int goal)
        {
            var sw = Stopwatch.StartNew();
            List<RouteEdge>[] outgoing = Enabled(g, abilities);
            int[] order = TopologicalOrder(outgoing);
            if (order == null) return new Outcome { Applicable = false, Ms = sw.Elapsed.TotalMilliseconds };

            var dist = new double[g.NodeCount];
            Array.Fill(dist, double.PositiveInfinity);
            dist[start] = 0.0;
            long work = 0;
            foreach (int u in order)
            {
                if (double.IsPositiveInfinity(dist[u])) continue;
                foreach (RouteEdge e in outgoing[u])
                {
                    work++;
                    double d = dist[u] + e.DurationSeconds;
                    if (d < dist[e.ToIndex]) dist[e.ToIndex] = d;
                }
            }

            sw.Stop();
            return new Outcome { Time = double.IsPositiveInfinity(dist[goal]) ? (double?)null : dist[goal], Work = work, Ms = sw.Elapsed.TotalMilliseconds };
        }

        private static Outcome BellmanFord(RouteMultigraph g, AbilityMask abilities, int start, int goal)
        {
            var sw = Stopwatch.StartNew();
            var edges = new List<RouteEdge>();
            foreach (RouteEdge e in g.Edges)
            {
                if (e.IsEnabledFor(abilities)) edges.Add(e);
            }

            var dist = new double[g.NodeCount];
            Array.Fill(dist, double.PositiveInfinity);
            dist[start] = 0.0;
            long work = 0;
            for (int pass = 0; pass < g.NodeCount - 1; pass++)
            {
                bool changed = false;
                foreach (RouteEdge e in edges)
                {
                    work++;
                    double d = dist[e.FromIndex] + e.DurationSeconds;
                    if (d < dist[e.ToIndex])
                    {
                        dist[e.ToIndex] = d;
                        changed = true;
                    }
                }

                if (!changed) break;
            }

            sw.Stop();
            return new Outcome { Time = double.IsPositiveInfinity(dist[goal]) ? (double?)null : dist[goal], Work = work, Ms = sw.Elapsed.TotalMilliseconds };
        }

        /// <summary>All pairs. Returns the matrix; the time is for the whole graph, not for one query.</summary>
        private static double[,] FloydWarshall(RouteMultigraph g, AbilityMask abilities, out double ms)
        {
            var sw = Stopwatch.StartNew();
            int n = g.NodeCount;
            var d = new double[n, n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) d[i, j] = i == j ? 0.0 : double.PositiveInfinity;
            }

            foreach (RouteEdge e in g.Edges)
            {
                if (e.IsEnabledFor(abilities) && e.DurationSeconds < d[e.FromIndex, e.ToIndex]) d[e.FromIndex, e.ToIndex] = e.DurationSeconds;
            }

            for (int k = 0; k < n; k++)
            {
                for (int i = 0; i < n; i++)
                {
                    double ik = d[i, k];
                    if (double.IsPositiveInfinity(ik)) continue;
                    for (int j = 0; j < n; j++)
                    {
                        double via = ik + d[k, j];
                        if (via < d[i, j]) d[i, j] = via;
                    }
                }
            }

            sw.Stop();
            ms = sw.Elapsed.TotalMilliseconds;
            return d;
        }

        private static Outcome Bidirectional(RouteMultigraph g, AbilityMask abilities, int start, int goal)
        {
            var sw = Stopwatch.StartNew();
            int n = g.NodeCount;
            if (start == goal) return new Outcome { Time = 0.0, Work = 1, Ms = sw.Elapsed.TotalMilliseconds };

            List<RouteEdge>[] forward = Enabled(g, abilities);
            var backward = new List<RouteEdge>[n];
            for (int i = 0; i < n; i++) backward[i] = new List<RouteEdge>();
            foreach (List<RouteEdge> list in forward)
            {
                foreach (RouteEdge e in list) backward[e.ToIndex].Add(e);
            }

            var distF = new double[n];
            var distB = new double[n];
            Array.Fill(distF, double.PositiveInfinity);
            Array.Fill(distB, double.PositiveInfinity);
            var doneF = new bool[n];
            var doneB = new bool[n];
            var heapF = new PriorityQueue<int, double>();
            var heapB = new PriorityQueue<int, double>();
            distF[start] = 0.0;
            distB[goal] = 0.0;
            heapF.Enqueue(start, 0.0);
            heapB.Enqueue(goal, 0.0);
            double best = double.PositiveInfinity;
            long settled = 0;

            while (heapF.Count > 0 && heapB.Count > 0)
            {
                heapF.TryPeek(out _, out double topF);
                heapB.TryPeek(out _, out double topB);
                if (topF + topB >= best) break;

                bool goForward = topF <= topB;
                PriorityQueue<int, double> heap = goForward ? heapF : heapB;
                double[] dist = goForward ? distF : distB, other = goForward ? distB : distF;
                bool[] done = goForward ? doneF : doneB;
                heap.TryDequeue(out int u, out double du);
                if (done[u] || du > dist[u]) continue;
                done[u] = true;
                settled++;
                foreach (RouteEdge e in (goForward ? forward : backward)[u])
                {
                    int v = goForward ? e.ToIndex : e.FromIndex;
                    double d = du + e.DurationSeconds;
                    if (d < dist[v])
                    {
                        dist[v] = d;
                        heap.Enqueue(v, d);
                    }

                    if (dist[v] + other[v] < best) best = dist[v] + other[v];
                }
            }

            sw.Stop();
            return new Outcome { Time = double.IsPositiveInfinity(best) ? (double?)null : best, Work = settled, Ms = sw.Elapsed.TotalMilliseconds };
        }

        /// <summary>Fewest moves. Between two anchors it takes the fastest enabled edge, so only the choice of anchors differs.</summary>
        private static Outcome Bfs(RouteMultigraph g, AbilityMask abilities, int start, int goal)
        {
            var sw = Stopwatch.StartNew();
            List<RouteEdge>[] outgoing = Enabled(g, abilities);
            int n = g.NodeCount;
            var hops = new int[n];
            var time = new double[n];
            Array.Fill(hops, -1);
            hops[start] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(start);
            long work = 0;
            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                foreach (RouteEdge e in outgoing[u])
                {
                    work++;
                    int v = e.ToIndex;
                    if (hops[v] < 0)
                    {
                        hops[v] = hops[u] + 1;
                        time[v] = time[u] + e.DurationSeconds;
                        queue.Enqueue(v);
                    }
                    else if (hops[v] == hops[u] + 1 && time[u] + e.DurationSeconds < time[v])
                    {
                        // Same number of moves: keep the faster of them (covers parallel edges too).
                        time[v] = time[u] + e.DurationSeconds;
                    }
                }
            }

            sw.Stop();
            return new Outcome { Time = hops[goal] < 0 ? (double?)null : time[goal], Moves = Math.Max(0, hops[goal]), Work = work, Ms = sw.Elapsed.TotalMilliseconds };
        }

        private static bool Same(double? a, double? b) => a.HasValue == b.HasValue && (!a.HasValue || Math.Abs(a.Value - b.Value) < 1e-8);

        private static double Median(List<double> values)
        {
            if (values.Count == 0) return 0.0;
            List<double> sorted = values.OrderBy(v => v).ToList();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[mid] : 0.5 * (sorted[mid - 1] + sorted[mid]);
        }

        public static int Run(MovementParameters p, StringBuilder report)
        {
            int fails = 0;
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            RouteMultigraph g = room.Graph;
            int start = room.StartIndex, goal = room.GoalIndex;
            IReadOnlyList<AbilityProfile> profiles = AbilityProfile.CreateStandardProfiles();

            report.AppendLine("## 9. Other Shortest-Path Algorithms (console tool only)");
            report.AppendLine();
            report.AppendLine("The module's routes come from Dijkstra. This section runs the algorithms it does not use on the same graphs. "
                + "\"Work\" is nodes settled for Dijkstra, A* and the bidirectional search, and edges relaxed for the others.");
            report.AppendLine();
            report.AppendLine("### Demo room (54 anchors), start to summit");
            report.AppendLine();
            report.AppendLine("| Profile | Enabled edges | Dijkstra (s) | A* | DAG DP | Bellman-Ford | Floyd-Warshall | Bidirectional | Work: Dijkstra / A* / DAG / B-F / Bidir | BFS fewest moves: time (s), moves | Optimal: moves |");
            report.AppendLine("| --- | ---: | ---: | :---: | :---: | :---: | :---: | :---: | --- | --- | ---: |");

            bool roomAgrees = true, roomAcyclic = true;
            foreach (AbilityProfile prof in profiles)
            {
                AbilityMask a = prof.Abilities;
                ShortestPathResult dij = RouteSolvers.RunDijkstra(g, a, start, goal);
                ShortestPathResult ast = RouteSolvers.RunAStar(g, a, start, goal);
                Outcome dag = DagDp(g, a, start, goal), bf = BellmanFord(g, a, start, goal), bi = Bidirectional(g, a, start, goal), bfs = Bfs(g, a, start, goal);
                double[,] fw = FloydWarshall(g, a, out _);
                double? fwTime = double.IsPositiveInfinity(fw[start, goal]) ? (double?)null : fw[start, goal];
                double? reference = dij.TotalTime;

                roomAcyclic &= dag.Applicable;
                bool ok = Same(ast.TotalTime, reference) && dag.Applicable && Same(dag.Time, reference) && Same(bf.Time, reference)
                    && Same(fwTime, reference) && Same(bi.Time, reference);
                roomAgrees &= ok;
                string Mark(bool same) => same ? "same" : "**DIFFERENT**";
                int enabled = g.Edges.Count(e => e.IsEnabledFor(a));
                report.AppendLine($"| {prof.Id} | {enabled} | {reference:F3} | {Mark(Same(ast.TotalTime, reference))} | {(dag.Applicable ? Mark(Same(dag.Time, reference)) : "cyclic")} | {Mark(Same(bf.Time, reference))} | {Mark(Same(fwTime, reference))} | {Mark(Same(bi.Time, reference))} "
                    + $"| {dij.ExpandedNodes} / {ast.ExpandedNodes} / {dag.Work} / {bf.Work} / {bi.Work} | {bfs.Time:F3}, {bfs.Moves} | {dij.Plan.Count} |");
                Console.WriteLine($"{prof.Id}: Dijkstra {reference:F3}s | A* {ast.TotalTime:F3} | DAG {(dag.Applicable ? $"{dag.Time:F3}" : "cyclic")} | B-F {bf.Time:F3} | F-W {fwTime:F3} | Bidir {bi.Time:F3} | BFS {bfs.Time:F3}s in {bfs.Moves} moves (optimal uses {dij.Plan.Count}) | work {dij.ExpandedNodes}/{ast.ExpandedNodes}/{dag.Work}/{bf.Work}/{bi.Work}");
            }

            report.AppendLine();
            if (roomAgrees && roomAcyclic)
            {
                Console.WriteLine("[PASS] Demo room: A*, DAG DP, Bellman-Ford, Floyd-Warshall and bidirectional Dijkstra give Dijkstra's time for every profile; the room is acyclic");
                report.AppendLine("- **PASS** For every profile A*, DAG DP, Bellman-Ford, Floyd-Warshall and bidirectional Dijkstra give Dijkstra's minimum time. The room's edges form no cycle, so DAG DP applies. BFS minimises the number of moves, not the time, and is listed for contrast.");
            }
            else
            {
                fails++;
                Console.WriteLine("[FAIL] Demo room: an algorithm disagrees with Dijkstra, or the room has a cycle");
                report.AppendLine("- **FAIL** An algorithm disagrees with Dijkstra, or the room has a cycle.");
            }

            report.AppendLine();
            report.AppendLine("### Synthetic graphs (10 seeds x 3 pairs x 5 repeats per size; Floyd-Warshall once per graph)");
            report.AppendLine();
            report.AppendLine("| Nodes | Avg edges | Acyclic graphs | Dijkstra med (ms) | A* med (ms) | Bidirectional med (ms) | Bellman-Ford med (ms) | DAG DP med (ms) | Floyd-Warshall med (ms, all pairs) | Settled: Dijkstra / A* / Bidir | BFS fewest moves slower than optimal | Agreement |");
            report.AppendLine("| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- | :---: |");

            RouteMultigraph warm = SyntheticGraphGenerator.GenerateScalabilityGraph(50, 999);
            Bidirectional(warm, AbilityMask.None, 0, 49);
            BellmanFord(warm, AbilityMask.None, 0, 49);
            DagDp(warm, AbilityMask.None, 0, 49);
            FloydWarshall(warm, AbilityMask.None, out _);

            foreach (int n in new[] { 50, 100, 250, 500 })
            {
                var tDij = new List<double>();
                var tAst = new List<double>();
                var tBi = new List<double>();
                var tBf = new List<double>();
                var tDag = new List<double>();
                var tFw = new List<double>();
                double sDij = 0, sAst = 0, sBi = 0;
                long edges = 0;
                int acyclic = 0, queries = 0, bfsSlower = 0, bfsPairs = 0;
                double bfsExcess = 0;
                bool agree = true;
                const int seeds = 10;
                for (int s = 0; s < seeds; s++)
                {
                    int seed = n * 1000 + s + 7;
                    RouteMultigraph sg = SyntheticGraphGenerator.GenerateScalabilityGraph(n, seed, neighborsPerNode: 6);
                    edges += sg.EdgeCount;
                    double[,] fw = FloydWarshall(sg, AbilityMask.None, out double fwMs);
                    tFw.Add(fwMs);
                    bool isDag = TopologicalOrder(Enabled(sg, AbilityMask.None)) != null;
                    if (isDag) acyclic++;

                    var rng = new Random(seed + 13);
                    for (int pair = 0; pair < 3; pair++)
                    {
                        int from = rng.Next(0, n);
                        int to = (from + 1 + rng.Next(0, n - 1)) % n;
                        Outcome bfs = Bfs(sg, AbilityMask.None, from, to);
                        ShortestPathResult best = RouteSolvers.RunDijkstra(sg, AbilityMask.None, from, to);
                        if (best.IsReachable && bfs.Time.HasValue)
                        {
                            bfsPairs++;
                            if (bfs.Time.Value > best.TotalTime.Value + 1e-8)
                            {
                                bfsSlower++;
                                bfsExcess += bfs.Time.Value / best.TotalTime.Value - 1.0;
                            }
                        }

                        for (int rep = 0; rep < 5; rep++)
                        {
                            ShortestPathResult dij = RouteSolvers.RunDijkstra(sg, AbilityMask.None, from, to);
                            ShortestPathResult ast = RouteSolvers.RunAStar(sg, AbilityMask.None, from, to);
                            Outcome bi = Bidirectional(sg, AbilityMask.None, from, to), bf = BellmanFord(sg, AbilityMask.None, from, to);
                            double? fwTime = double.IsPositiveInfinity(fw[from, to]) ? (double?)null : fw[from, to];
                            bool ok = Same(ast.TotalTime, dij.TotalTime) && Same(bi.Time, dij.TotalTime) && Same(bf.Time, dij.TotalTime) && Same(fwTime, dij.TotalTime);
                            if (isDag)
                            {
                                Outcome dag = DagDp(sg, AbilityMask.None, from, to);
                                ok &= Same(dag.Time, dij.TotalTime);
                                tDag.Add(dag.Ms);
                            }

                            if (!ok)
                            {
                                agree = false;
                                fails++;
                            }

                            tDij.Add(dij.ElapsedMs);
                            tAst.Add(ast.ElapsedMs);
                            tBi.Add(bi.Ms);
                            tBf.Add(bf.Ms);
                            sDij += dij.ExpandedNodes;
                            sAst += ast.ExpandedNodes;
                            sBi += bi.Work;
                            queries++;
                        }
                    }
                }

                string dagCell = tDag.Count > 0 ? Median(tDag).ToString("F4") : "n/a (cyclic)";
                report.AppendLine($"| {n} | {edges / (double)seeds:F0} | {acyclic} / {seeds} | {Median(tDij):F4} | {Median(tAst):F4} | {Median(tBi):F4} | {Median(tBf):F4} | {dagCell} | {Median(tFw):F3} "
                    + $"| {sDij / queries:F1} / {sAst / queries:F1} / {sBi / queries:F1} | {bfsSlower} of {bfsPairs} pairs{(bfsSlower > 0 ? $", {100.0 * bfsExcess / bfsSlower:F0}% longer on average" : "")} | {(agree ? "PASS" : "FAIL")} |");
                Console.WriteLine($"N={n,3} | acyclic {acyclic}/{seeds} | med ms: Dijkstra {Median(tDij):F4}, A* {Median(tAst):F4}, Bidir {Median(tBi):F4}, B-F {Median(tBf):F4}, DAG {dagCell}, F-W {Median(tFw):F3} (all pairs) "
                    + $"| settled {sDij / queries:F1}/{sAst / queries:F1}/{sBi / queries:F1} | BFS slower in {bfsSlower}/{bfsPairs} pairs | {(agree ? "agree" : "DISAGREE")}");
            }

            report.AppendLine();
            report.AppendLine("- Times are medians of single queries on one machine and move from run to run; the settled-node counts and the agreement do not. "
                + "The four algorithms of this section build their own list of enabled edges on every query, which Dijkstra and A* do not, so their times carry that extra cost.");
            report.AppendLine("- BFS here returns the fastest of the routes with the fewest moves. In the demo room that is the optimal route for every profile; on the synthetic graphs it often is not.");
            report.AppendLine();
            return fails;
        }
    }
}
