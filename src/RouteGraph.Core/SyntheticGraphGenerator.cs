using System;
using System.Collections.Generic;

namespace OhMyGame.Prototype.RouteGraph
{
    public sealed class SyntheticGraphInstance
    {
        public RouteMultigraph Graph { get; }
        public int StartIndex { get; }
        public int GoalIndex { get; }
        public int UnreachableNodeIndex { get; }

        public SyntheticGraphInstance(RouteMultigraph graph, int startIndex, int goalIndex, int unreachableNodeIndex)
        {
            Graph = graph;
            StartIndex = startIndex;
            GoalIndex = goalIndex;
            UnreachableNodeIndex = unreachableNodeIndex;
        }
    }

    /// <summary>
    /// Deterministic seeded synthetic multigraph generator for Accuracy (6/8/10/12 nodes)
    /// and Scalability (50/100/250/500 nodes) experiments.
    /// Includes parallel edges, cycles, one-way directed drops, and optional unreachable nodes.
    /// </summary>
    public static class SyntheticGraphGenerator
    {
        /// <summary>
        /// Generates a bounded-density graph for accuracy checks so DFS on 12 nodes completes quickly
        /// while exercising parallel edges, cycles, one-way directed drops, and an unreachable node.
        /// </summary>
        public static SyntheticGraphInstance GenerateAccuracyGraph(int nodeCount, int seed, bool includeUnreachable = true)
        {
            if (nodeCount < 6)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeCount), "Accuracy graphs need at least 6 nodes.");
            }

            var rng = new Random(seed);
            var g = new RouteMultigraph();

            int activeCount = includeUnreachable ? nodeCount - 1 : nodeCount;
            double spacing = 5.0;

            for (int i = 0; i < nodeCount; i++)
            {
                double x = (i % 4) * spacing + rng.NextDouble() * 1.5;
                double z = (i / 4) * spacing + rng.NextDouble() * 1.5;
                double y = (i == nodeCount - 1 && includeUnreachable)
                    ? 12.0
                    : (i % 3) * 1.8 + rng.NextDouble() * 0.4;
                g.AddNode($"n{i}", $"Node {i}", new Vec3(x, y, z));
            }

            int edgeSeq = 0;
            void AddSyntheticEdge(int u, int v, ActionKind action, double speedScale, AbilityMask req)
            {
                double dist = Vec3.Distance(g.Nodes[u].Position, g.Nodes[v].Position);
                double speed = Math.Max(1.0, speedScale);
                double duration = Math.Max(0.15, dist / speed);
                g.AddEdge($"S{++edgeSeq:D4}_{action}_{u}_{v}", u, v, action, req, duration);
            }

            // Guaranteed forward spine 0 -> 1 -> ... -> activeCount-1 with parallel edges on selected links.
            for (int i = 0; i < activeCount - 1; i++)
            {
                AddSyntheticEdge(i, i + 1, ActionKind.Walk, 5.5, AbilityMask.None);
                if (i % 2 == 0)
                {
                    // Parallel faster edge (Slide or WallRide)
                    ActionKind parallel = (i % 4 == 0) ? ActionKind.WallRide : ActionKind.Slide;
                    AbilityMask req = parallel == ActionKind.Slide ? AbilityMask.Slide : AbilityMask.None;
                    AddSyntheticEdge(i, i + 1, parallel, parallel == ActionKind.WallRide ? 8.2 : 9.0, req);
                }
            }

            // Controlled forward shortcuts (keeps 12-node DFS well below 1s).
            for (int i = 0; i < activeCount - 2; i++)
            {
                if (rng.NextDouble() < 0.55)
                {
                    int target = Math.Min(activeCount - 1, i + 2);
                    AddSyntheticEdge(i, target, ActionKind.SlideJump, 10.5, AbilityMask.None);
                }
            }

            // Cycles and one-way directed drops (higher Y -> lower Y only).
            for (int i = 2; i < activeCount; i++)
            {
                int prev = i - 2;
                if (g.Nodes[i].Position.Y > g.Nodes[prev].Position.Y + 0.3)
                {
                    // Directed drop (strictly one-way)
                    AddSyntheticEdge(i, prev, ActionKind.Drop, 7.5, AbilityMask.None);
                }
                else if (i % 3 == 0)
                {
                    // Back-edge creating a cycle
                    AddSyntheticEdge(i, i - 1, ActionKind.Walk, 5.0, AbilityMask.None);
                }
            }

            int unreachableIdx = includeUnreachable ? nodeCount - 1 : -1;
            return new SyntheticGraphInstance(g, 0, activeCount - 1, unreachableIdx);
        }

        /// <summary>
        /// Generates a 3D spatial k-nearest-neighbor multigraph for Scalability experiments (50/100/250/500 nodes).
        /// </summary>
        public static RouteMultigraph GenerateScalabilityGraph(int nodeCount, int seed, int neighborsPerNode = 5)
        {
            var rng = new Random(seed);
            var g = new RouteMultigraph();

            double span = Math.Sqrt(nodeCount) * 6.0;
            for (int i = 0; i < nodeCount; i++)
            {
                double x = rng.NextDouble() * span;
                double z = rng.NextDouble() * span;
                double y = rng.NextDouble() * 14.0;
                g.AddNode($"v{i}", $"V{i}", new Vec3(x, y, z));
            }

            int edgeSeq = 0;
            var dists = new List<(int idx, double dist)>(nodeCount);

            for (int u = 0; u < nodeCount; u++)
            {
                dists.Clear();
                Vec3 pu = g.Nodes[u].Position;
                for (int v = 0; v < nodeCount; v++)
                {
                    if (u == v)
                    {
                        continue;
                    }

                    dists.Add((v, Vec3.Distance(pu, g.Nodes[v].Position)));
                }

                dists.Sort((a, b) => a.dist.CompareTo(b.dist));
                int k = Math.Min(neighborsPerNode, dists.Count);

                for (int j = 0; j < k; j++)
                {
                    int v = dists[j].idx;
                    double d = dists[j].dist;
                    double dy = g.Nodes[v].Position.Y - pu.Y;

                    if (dy < -1.5)
                    {
                        // One-way directed drop
                        double speed = 7.5 + rng.NextDouble() * 2.0;
                        g.AddEdge($"G{++edgeSeq:D5}_Drop_{u}_{v}", u, v, ActionKind.Drop, AbilityMask.None, Math.Max(0.1, d / speed));
                    }
                    else if (dy > 2.2)
                    {
                        // Vertical ascent edge (WallKick or AirBackflip)
                        ActionKind act = dy > 3.5 ? ActionKind.WallKickAscent : ActionKind.AirBackflip;
                        double speed = 3.2 + rng.NextDouble() * 1.2;
                        g.AddEdge($"G{++edgeSeq:D5}_{act}_{u}_{v}", u, v, act, AbilityMask.None, Math.Max(0.2, d / speed));
                    }
                    else
                    {
                        // Base Walk edge + occasional parallel WallRide or SlideJump
                        g.AddEdge($"G{++edgeSeq:D5}_Walk_{u}_{v}", u, v, ActionKind.Walk, AbilityMask.None, Math.Max(0.1, d / 5.5));
                        double roll = rng.NextDouble();
                        if (roll < 0.25)
                        {
                            g.AddEdge($"G{++edgeSeq:D5}_WallRide_{u}_{v}", u, v, ActionKind.WallRide, AbilityMask.None, Math.Max(0.1, d / 8.5));
                        }
                        else if (roll < 0.45)
                        {
                            g.AddEdge($"G{++edgeSeq:D5}_SlideJump_{u}_{v}", u, v, ActionKind.SlideJump, AbilityMask.None, Math.Max(0.1, d / 10.8));
                        }
                    }
                }
            }

            return g;
        }
    }
}
