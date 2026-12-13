using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace OhMyGame.Prototype.RouteGraph
{
    /// <summary>
    /// Custom C# 9 binary min-heap (avoids .NET 6 PriorityQueue so Unity C# 9 and dotnet 10 compile identically).
    /// </summary>
    public sealed class BinaryMinHeap<T>
    {
        private readonly List<T> _items = new List<T>();
        private readonly IComparer<T> _comparer;

        public BinaryMinHeap(IComparer<T> comparer)
        {
            _comparer = comparer ?? throw new ArgumentNullException(nameof(comparer));
        }

        public int Count => _items.Count;

        public void Push(T item)
        {
            _items.Add(item);
            SiftUp(_items.Count - 1);
        }

        public T Pop()
        {
            if (_items.Count == 0)
            {
                throw new InvalidOperationException("Heap is empty.");
            }

            T root = _items[0];
            int last = _items.Count - 1;
            _items[0] = _items[last];
            _items.RemoveAt(last);
            if (_items.Count > 0)
            {
                SiftDown(0);
            }

            return root;
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) >> 1;
                if (_comparer.Compare(_items[index], _items[parent]) < 0)
                {
                    Swap(index, parent);
                    index = parent;
                }
                else
                {
                    break;
                }
            }
        }

        private void SiftDown(int index)
        {
            int count = _items.Count;
            while (true)
            {
                int left = (index << 1) + 1;
                int right = left + 1;
                int smallest = index;

                if (left < count && _comparer.Compare(_items[left], _items[smallest]) < 0)
                {
                    smallest = left;
                }

                if (right < count && _comparer.Compare(_items[right], _items[smallest]) < 0)
                {
                    smallest = right;
                }

                if (smallest != index)
                {
                    Swap(index, smallest);
                    index = smallest;
                }
                else
                {
                    break;
                }
            }
        }

        private void Swap(int a, int b)
        {
            T tmp = _items[a];
            _items[a] = _items[b];
            _items[b] = tmp;
        }
    }

    public sealed class DfsResult
    {
        public bool IsComplete { get; }
        public bool TimedOut { get; }
        public bool IsReachable { get; }
        public BigInteger? PathCount { get; }
        public BigInteger? PlanCount { get; }
        public double? MinTime { get; }
        public IReadOnlyList<RouteEdge> FastestPlan { get; }
        public long VisitedStates { get; }
        public double ElapsedMs { get; }

        public DfsResult(
            bool isComplete,
            bool timedOut,
            bool isReachable,
            BigInteger? pathCount,
            BigInteger? planCount,
            double? minTime,
            IReadOnlyList<RouteEdge> fastestPlan,
            long visitedStates,
            double elapsedMs)
        {
            IsComplete = isComplete;
            TimedOut = timedOut;
            IsReachable = isReachable;
            PathCount = pathCount;
            PlanCount = planCount;
            MinTime = minTime;
            FastestPlan = fastestPlan;
            VisitedStates = visitedStates;
            ElapsedMs = elapsedMs;
        }
    }

    public sealed class ShortestPathResult
    {
        public bool IsReachable { get; }
        public double? TotalTime { get; }
        public IReadOnlyList<RouteEdge> Plan { get; }
        public int ExpandedNodes { get; }
        public bool HeuristicFallbackTriggered { get; }
        public double MaxSpeedUsed { get; }
        public double ElapsedMs { get; }

        public ShortestPathResult(
            bool isReachable,
            double? totalTime,
            IReadOnlyList<RouteEdge> plan,
            int expandedNodes,
            bool heuristicFallbackTriggered,
            double maxSpeedUsed,
            double elapsedMs)
        {
            IsReachable = isReachable;
            TotalTime = totalTime;
            Plan = plan ?? Array.Empty<RouteEdge>();
            ExpandedNodes = expandedNodes;
            HeuristicFallbackTriggered = heuristicFallbackTriggered;
            MaxSpeedUsed = maxSpeedUsed;
            ElapsedMs = elapsedMs;
        }
    }

    public sealed class RouteQuerySummary
    {
        public AbilityMask Abilities { get; }
        public int StartIndex { get; }
        public int GoalIndex { get; }
        public IReadOnlyList<RouteEdge> AvailableEdges { get; }
        public HashSet<int> ReachableNodeIndices { get; }
        public DfsResult Dfs { get; }
        public ShortestPathResult Dijkstra { get; }
        public ShortestPathResult AStar { get; }

        public RouteQuerySummary(
            AbilityMask abilities,
            int startIndex,
            int goalIndex,
            IReadOnlyList<RouteEdge> availableEdges,
            HashSet<int> reachableNodeIndices,
            DfsResult dfs,
            ShortestPathResult dijkstra,
            ShortestPathResult aStar)
        {
            Abilities = abilities;
            StartIndex = startIndex;
            GoalIndex = goalIndex;
            AvailableEdges = availableEdges;
            ReachableNodeIndices = reachableNodeIndices;
            Dfs = dfs;
            Dijkstra = dijkstra;
            AStar = aStar;
        }
    }

    public static class RouteSolvers
    {
        private const double TieEpsilon = 1e-12;
        private const double ConsistencyEpsilon = 1e-9;

        private readonly struct GroupedNeighbor
        {
            public readonly int ToIndex;
            public readonly int ParallelCount;
            public readonly RouteEdge FastestEdge;

            public GroupedNeighbor(int toIndex, int parallelCount, RouteEdge fastestEdge)
            {
                ToIndex = toIndex;
                ParallelCount = parallelCount;
                FastestEdge = fastestEdge;
            }
        }

        private readonly struct HeapItem
        {
            public readonly int NodeIndex;
            public readonly double Priority;
            public readonly double Cost;
            public readonly int Hops;

            public HeapItem(int nodeIndex, double priority, double cost, int hops)
            {
                NodeIndex = nodeIndex;
                Priority = priority;
                Cost = cost;
                Hops = hops;
            }
        }

        private sealed class HeapItemComparer : IComparer<HeapItem>
        {
            public static readonly HeapItemComparer Instance = new HeapItemComparer();

            public int Compare(HeapItem a, HeapItem b)
            {
                double diff = a.Priority - b.Priority;
                if (Math.Abs(diff) > TieEpsilon)
                {
                    return diff < 0.0 ? -1 : 1;
                }

                double costDiff = a.Cost - b.Cost;
                if (Math.Abs(costDiff) > TieEpsilon)
                {
                    return costDiff < 0.0 ? -1 : 1;
                }

                if (a.Hops != b.Hops)
                {
                    return a.Hops.CompareTo(b.Hops);
                }

                return a.NodeIndex.CompareTo(b.NodeIndex);
            }
        }

        public static RouteQuerySummary EvaluateAll(
            RouteMultigraph graph,
            AbilityMask abilities,
            int startIndex,
            int goalIndex,
            double dfsTimeoutSeconds = 1.0)
        {
            List<RouteEdge> availableEdges = graph.GetAvailableEdges(abilities);
            HashSet<int> reachable = ComputeReachableNodes(graph, abilities, startIndex);
            DfsResult dfs = RunDfs(graph, abilities, startIndex, goalIndex, dfsTimeoutSeconds);
            ShortestPathResult dijkstra = RunDijkstra(graph, abilities, startIndex, goalIndex);
            ShortestPathResult aStar = RunAStar(graph, abilities, startIndex, goalIndex);
            return new RouteQuerySummary(abilities, startIndex, goalIndex, availableEdges, reachable, dfs, dijkstra, aStar);
        }

        public static HashSet<int> ComputeReachableNodes(RouteMultigraph graph, AbilityMask abilities, int startIndex)
        {
            var visited = new HashSet<int> { startIndex };
            var queue = new Queue<int>();
            queue.Enqueue(startIndex);

            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                IReadOnlyList<RouteEdge> edges = graph.GetOutgoingEdges(u);
                for (int i = 0; i < edges.Count; i++)
                {
                    RouteEdge e = edges[i];
                    if (!e.IsEnabledFor(abilities))
                    {
                        continue;
                    }

                    if (visited.Add(e.ToIndex))
                    {
                        queue.Enqueue(e.ToIndex);
                    }
                }
            }

            return visited;
        }

        /// <summary>
        /// Exhaustive simple-path DFS baseline.
        /// Groups parallel enabled edges between each (u, v) pair so each simple node sequence
        /// contributes +1 to PathCount and product(parallelCount) to PlanCount without double-counting.
        /// On timeout, returns PathCount=null, PlanCount=null, MinTime=null ("unknown").
        /// </summary>
        public static DfsResult RunDfs(
            RouteMultigraph graph,
            AbilityMask abilities,
            int startIndex,
            int goalIndex,
            double timeoutSeconds = 1.0)
        {
            var sw = Stopwatch.StartNew();

            if (startIndex == goalIndex)
            {
                sw.Stop();
                return new DfsResult(
                    isComplete: true,
                    timedOut: false,
                    isReachable: true,
                    pathCount: BigInteger.One,
                    planCount: BigInteger.One,
                    minTime: 0.0,
                    fastestPlan: Array.Empty<RouteEdge>(),
                    visitedStates: 1,
                    elapsedMs: sw.Elapsed.TotalMilliseconds);
            }

            GroupedNeighbor[][] groupedAdj = BuildGroupedAdjacency(graph, abilities);

            var visited = new bool[graph.NodeCount];
            visited[startIndex] = true;

            BigInteger pathCount = BigInteger.Zero;
            BigInteger planCount = BigInteger.Zero;
            double bestTime = double.PositiveInfinity;
            List<RouteEdge> bestPlan = null;
            var currentPlan = new List<RouteEdge>();

            long visitedStates = 0;
            bool timedOut = false;
            long timeoutTicks = timeoutSeconds > 0.0
                ? (long)(timeoutSeconds * Stopwatch.Frequency)
                : 0;

            void Recurse(int u, double currentTime, BigInteger planMultiplier)
            {
                if (timedOut)
                {
                    return;
                }

                visitedStates++;
                if (timeoutTicks > 0 && (visitedStates & 255) == 0 && sw.ElapsedTicks >= timeoutTicks)
                {
                    timedOut = true;
                    return;
                }

                if (u == goalIndex)
                {
                    pathCount += BigInteger.One;
                    planCount += planMultiplier;
                    if (IsBetterPlan(currentTime, currentPlan, bestTime, bestPlan))
                    {
                        bestTime = currentTime;
                        bestPlan = new List<RouteEdge>(currentPlan);
                    }

                    return;
                }

                GroupedNeighbor[] neighbors = groupedAdj[u];
                for (int i = 0; i < neighbors.Length; i++)
                {
                    GroupedNeighbor gn = neighbors[i];
                    if (visited[gn.ToIndex])
                    {
                        continue;
                    }

                    visited[gn.ToIndex] = true;
                    currentPlan.Add(gn.FastestEdge);
                    Recurse(gn.ToIndex, currentTime + gn.FastestEdge.DurationSeconds, planMultiplier * gn.ParallelCount);
                    currentPlan.RemoveAt(currentPlan.Count - 1);
                    visited[gn.ToIndex] = false;

                    if (timedOut)
                    {
                        return;
                    }
                }
            }

            Recurse(startIndex, 0.0, BigInteger.One);
            sw.Stop();

            if (timedOut)
            {
                return new DfsResult(
                    isComplete: false,
                    timedOut: true,
                    isReachable: false,
                    pathCount: null,
                    planCount: null,
                    minTime: null,
                    fastestPlan: null,
                    visitedStates: visitedStates,
                    elapsedMs: sw.Elapsed.TotalMilliseconds);
            }

            bool reachable = pathCount > BigInteger.Zero;
            return new DfsResult(
                isComplete: true,
                timedOut: false,
                isReachable: reachable,
                pathCount: pathCount,
                planCount: planCount,
                minTime: reachable ? bestTime : (double?)null,
                fastestPlan: reachable ? (IReadOnlyList<RouteEdge>)bestPlan : Array.Empty<RouteEdge>(),
                visitedStates: visitedStates,
                elapsedMs: sw.Elapsed.TotalMilliseconds);
        }

        /// <summary>
        /// Exact shortest-time search using custom binary min-heap Dijkstra.
        /// ExpandedNodes counts settled (popped optimal) nodes, excluding stale heap entries.
        /// </summary>
        public static ShortestPathResult RunDijkstra(
            RouteMultigraph graph,
            AbilityMask abilities,
            int startIndex,
            int goalIndex)
        {
            return RunBestFirstSearch(graph, abilities, startIndex, goalIndex, useHeuristic: false, overrideMaxSpeed: null);
        }

        /// <summary>
        /// Exact shortest-time A* search with h(u) = EuclideanDistance(u, goal) / v_max.
        /// Explicitly checks consistency h(u) <= cost(u, v) + h(v) across all enabled edges;
        /// if violated, falls back to h(u) = 0 and sets HeuristicFallbackTriggered = true.
        /// </summary>
        public static ShortestPathResult RunAStar(
            RouteMultigraph graph,
            AbilityMask abilities,
            int startIndex,
            int goalIndex,
            double? overrideMaxSpeed = null)
        {
            return RunBestFirstSearch(graph, abilities, startIndex, goalIndex, useHeuristic: true, overrideMaxSpeed: overrideMaxSpeed);
        }

        private static ShortestPathResult RunBestFirstSearch(
            RouteMultigraph graph,
            AbilityMask abilities,
            int startIndex,
            int goalIndex,
            bool useHeuristic,
            double? overrideMaxSpeed)
        {
            var sw = Stopwatch.StartNew();
            int n = graph.NodeCount;

            if (startIndex == goalIndex)
            {
                sw.Stop();
                return new ShortestPathResult(
                    isReachable: true,
                    totalTime: 0.0,
                    plan: Array.Empty<RouteEdge>(),
                    expandedNodes: 1,
                    heuristicFallbackTriggered: false,
                    maxSpeedUsed: 0.0,
                    elapsedMs: sw.Elapsed.TotalMilliseconds);
            }

            double maxSpeed = 0.0;
            bool fallbackTriggered = false;
            double[] heuristic = null;

            if (useHeuristic)
            {
                if (overrideMaxSpeed.HasValue)
                {
                    maxSpeed = overrideMaxSpeed.Value;
                }
                else
                {
                    IReadOnlyList<RouteEdge> allEdges = graph.Edges;
                    for (int i = 0; i < allEdges.Count; i++)
                    {
                        RouteEdge e = allEdges[i];
                        if (!e.IsEnabledFor(abilities))
                        {
                            continue;
                        }

                        double dist = Vec3.Distance(graph.Nodes[e.FromIndex].Position, graph.Nodes[e.ToIndex].Position);
                        double speed = dist / e.DurationSeconds;
                        if (speed > maxSpeed)
                        {
                            maxSpeed = speed;
                        }
                    }
                }

                heuristic = new double[n];
                if (maxSpeed > 1e-12)
                {
                    Vec3 goalPos = graph.Nodes[goalIndex].Position;
                    for (int i = 0; i < n; i++)
                    {
                        heuristic[i] = Vec3.Distance(graph.Nodes[i].Position, goalPos) / maxSpeed;
                    }

                    // Strict consistency verification across all enabled edges:
                    // h(u) <= cost(u, v) + h(v) + eps
                    IReadOnlyList<RouteEdge> edges = graph.Edges;
                    for (int i = 0; i < edges.Count; i++)
                    {
                        RouteEdge e = edges[i];
                        if (!e.IsEnabledFor(abilities))
                        {
                            continue;
                        }

                        double lhs = heuristic[e.FromIndex];
                        double rhs = e.DurationSeconds + heuristic[e.ToIndex];
                        if (lhs > rhs + ConsistencyEpsilon)
                        {
                            fallbackTriggered = true;
                            break;
                        }
                    }

                    if (fallbackTriggered)
                    {
                        Array.Clear(heuristic, 0, n);
                    }
                }
            }

            var distArr = new double[n];
            var hopsArr = new int[n];
            var settled = new bool[n];
            var parentEdge = new RouteEdge[n];

            for (int i = 0; i < n; i++)
            {
                distArr[i] = double.PositiveInfinity;
                hopsArr[i] = int.MaxValue;
            }

            distArr[startIndex] = 0.0;
            hopsArr[startIndex] = 0;

            var heap = new BinaryMinHeap<HeapItem>(HeapItemComparer.Instance);
            double startH = heuristic != null ? heuristic[startIndex] : 0.0;
            heap.Push(new HeapItem(startIndex, startH, 0.0, 0));

            int expandedNodes = 0;

            while (heap.Count > 0)
            {
                HeapItem cur = heap.Pop();
                int u = cur.NodeIndex;
                if (settled[u])
                {
                    continue;
                }

                settled[u] = true;
                expandedNodes++;

                if (u == goalIndex)
                {
                    break;
                }

                IReadOnlyList<RouteEdge> outEdges = graph.GetOutgoingEdges(u);
                for (int i = 0; i < outEdges.Count; i++)
                {
                    RouteEdge e = outEdges[i];
                    if (!e.IsEnabledFor(abilities))
                    {
                        continue;
                    }

                    int v = e.ToIndex;
                    if (settled[v])
                    {
                        continue;
                    }

                    double candDist = distArr[u] + e.DurationSeconds;
                    int candHops = hopsArr[u] + 1;
                    bool better = candDist < distArr[v] - TieEpsilon
                        || (Math.Abs(candDist - distArr[v]) <= TieEpsilon && IsBetterPredecessor(candHops, e, hopsArr[v], parentEdge[v]));

                    if (better)
                    {
                        distArr[v] = candDist;
                        hopsArr[v] = candHops;
                        parentEdge[v] = e;
                        double h = heuristic != null ? heuristic[v] : 0.0;
                        heap.Push(new HeapItem(v, candDist + h, candDist, candHops));
                    }
                }
            }

            sw.Stop();

            if (!settled[goalIndex])
            {
                return new ShortestPathResult(
                    isReachable: false,
                    totalTime: null,
                    plan: Array.Empty<RouteEdge>(),
                    expandedNodes: expandedNodes,
                    heuristicFallbackTriggered: fallbackTriggered,
                    maxSpeedUsed: maxSpeed,
                    elapsedMs: sw.Elapsed.TotalMilliseconds);
            }

            var plan = new List<RouteEdge>();
            int cursor = goalIndex;
            while (cursor != startIndex)
            {
                RouteEdge pe = parentEdge[cursor];
                plan.Add(pe);
                cursor = pe.FromIndex;
            }

            plan.Reverse();

            return new ShortestPathResult(
                isReachable: true,
                totalTime: distArr[goalIndex],
                plan: plan,
                expandedNodes: expandedNodes,
                heuristicFallbackTriggered: fallbackTriggered,
                maxSpeedUsed: maxSpeed,
                elapsedMs: sw.Elapsed.TotalMilliseconds);
        }

        private static bool IsBetterPredecessor(int candHops, RouteEdge candEdge, int curHops, RouteEdge curEdge)
        {
            if (curEdge == null)
            {
                return true;
            }

            if (candHops != curHops)
            {
                return candHops < curHops;
            }

            return string.CompareOrdinal(candEdge.EdgeId, curEdge.EdgeId) < 0;
        }

        private static bool IsBetterPlan(double candTime, List<RouteEdge> candPlan, double bestTime, List<RouteEdge> bestPlan)
        {
            if (bestPlan == null)
            {
                return true;
            }

            if (candTime < bestTime - TieEpsilon)
            {
                return true;
            }

            if (candTime > bestTime + TieEpsilon)
            {
                return false;
            }

            if (candPlan.Count != bestPlan.Count)
            {
                return candPlan.Count < bestPlan.Count;
            }

            for (int i = 0; i < candPlan.Count; i++)
            {
                int cmp = string.CompareOrdinal(candPlan[i].EdgeId, bestPlan[i].EdgeId);
                if (cmp != 0)
                {
                    return cmp < 0;
                }
            }

            return false;
        }

        private static GroupedNeighbor[][] BuildGroupedAdjacency(RouteMultigraph graph, AbilityMask abilities)
        {
            int n = graph.NodeCount;
            var result = new GroupedNeighbor[n][];

            for (int u = 0; u < n; u++)
            {
                IReadOnlyList<RouteEdge> outEdges = graph.GetOutgoingEdges(u);
                var byTarget = new Dictionary<int, (int count, RouteEdge fastest)>();

                for (int i = 0; i < outEdges.Count; i++)
                {
                    RouteEdge e = outEdges[i];
                    if (!e.IsEnabledFor(abilities))
                    {
                        continue;
                    }

                    if (!byTarget.TryGetValue(e.ToIndex, out var entry))
                    {
                        byTarget[e.ToIndex] = (1, e);
                    }
                    else
                    {
                        RouteEdge fastest = entry.fastest;
                        if (e.DurationSeconds < fastest.DurationSeconds - TieEpsilon
                            || (Math.Abs(e.DurationSeconds - fastest.DurationSeconds) <= TieEpsilon
                                && string.CompareOrdinal(e.EdgeId, fastest.EdgeId) < 0))
                        {
                            fastest = e;
                        }

                        byTarget[e.ToIndex] = (entry.count + 1, fastest);
                    }
                }

                var list = new List<GroupedNeighbor>(byTarget.Count);
                foreach (KeyValuePair<int, (int count, RouteEdge fastest)> kv in byTarget)
                {
                    list.Add(new GroupedNeighbor(kv.Key, kv.Value.count, kv.Value.fastest));
                }

                list.Sort((a, b) => a.ToIndex.CompareTo(b.ToIndex));
                result[u] = list.ToArray();
            }

            return result;
        }
    }
}
