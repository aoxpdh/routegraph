using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using OhMyGame.Prototype.RouteGraph;

namespace RouteGraphBench
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            string repoRoot = FindRepoRoot();
            string xmlPath = Path.Combine(repoRoot, "data", "PlayerMovement.PseudoregaliaBaseline.xml");
            MovementParameters parameters = File.Exists(xmlPath)
                ? MovementParameters.LoadFromXml(xmlPath)
                : MovementParameters.CreateBaselineDefaults();

            string reportPath = Path.Combine(repoRoot, "docs", "benchmark-results.md");
            var report = new StringBuilder();
            report.AppendLine("# RouteGraph Benchmark & Verification Results");
            report.AppendLine();
            report.AppendLine($"- Movement XML: `data/PlayerMovement.PseudoregaliaBaseline.xml` (Loaded: {File.Exists(xmlPath)})");
            report.AppendLine($"- Core Language Version: C# 9.0 (the same files the Unity demo compiles, `src/RouteGraph.Core/`)");
            report.AppendLine($"- WallRide: last ability to be acquired (P5), `WallRun` curves integrated directly from XML");
            report.AppendLine($"- Grapple: Excluded | WallKick + AirKick: Combined (`AbilityMask.WallKick`)");
            report.AppendLine();

            int failures = 0;

            // Modes (none of them starts Unity):
            //   all (default)  every check and experiment, and rewrites docs/benchmark-results.md
            //   tests          checks 1-4 and 6-8 only (a few seconds; for repeated runs while editing the room)
            //   route [P0..P5] optimal plan per profile with the time of every action
            //   plan [P0..P6]  the same plan, one tab-separated edge per line, for the real-character driver
            //   scalability    experiment 5 only
            //   compare        experiment 9 only: DAG DP, Bellman-Ford, Floyd-Warshall, bidirectional Dijkstra and BFS
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "all";
            if (mode == "route")
            {
                return PrintRoutes(parameters, args.Length > 1 ? args[1].ToUpperInvariant() : null);
            }

            if (mode == "plan")
            {
                return PrintPlan(parameters, args.Length > 1 ? args[1].ToUpperInvariant() : "P0");
            }

            if (mode == "scalability")
            {
                return RunScalabilityExperiment(report) == 0 ? 0 : 1;
            }

            if (mode == "compare")
            {
                int compareFails = ComparisonExperiment.Run(parameters, report);
                Console.WriteLine(compareFails == 0 ? "ALL CHECKS PASSED." : $"FAILED WITH {compareFails} ERROR(S).");
                return compareFails == 0 ? 0 : 1;
            }

            if (mode != "all" && mode != "tests")
            {
                Console.WriteLine("usage: RouteGraphBench [all | tests | route [P0..P6] | plan [P0..P6] | scalability | compare]");
                return 2;
            }

            Console.WriteLine("=== 1. Unit & Edge-Case Verification ===");
            failures += RunUnitTests(parameters, report);

            Console.WriteLine("\n=== 6. Playable Map Support Check ===");
            failures += RunMapSupportCheck(parameters, report);

            Console.WriteLine("\n=== 7. Unlisted Move Check ===");
            failures += RunLoopholeCheck(parameters, report);

            Console.WriteLine("\n=== 8. Wall And Replay Path Check ===");
            failures += RunWallCheck(parameters, report);

            Console.WriteLine("\n=== 2. Accuracy Experiment (6/8/10/12 nodes) ===");
            failures += RunAccuracyExperiment(report);

            Console.WriteLine("\n=== 3. Ability Progression Experiment (Demo Room P0-P5) ===");
            failures += RunAbilityProgressionExperiment(parameters, report);

            Console.WriteLine("\n=== 4. Control Group Experiment ===");
            failures += RunControlGroupExperiment(parameters, report);

            if (mode == "all")
            {
                Console.WriteLine("\n=== 5. Scalability Experiment (50/100/250/500 nodes) ===");
                failures += RunScalabilityExperiment(report);

                Console.WriteLine("\n=== 9. Other Shortest-Path Algorithms ===");
                failures += ComparisonExperiment.Run(parameters, report);

                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
                Console.WriteLine($"\nReport written to: {reportPath}");
            }

            Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED." : $"FAILED WITH {failures} ERROR(S).");
            return failures == 0 ? 0 : 1;
        }

        /// <summary>
        /// The optimal plan of one profile for the real-character driver, one edge per line, tab separated:
        /// action, from, to, horizontal distance, rise, seconds, frames to hold Jump (0 = until the landing, -1 = not a jump), low passage (1/0).
        /// </summary>
        private static int PrintPlan(MovementParameters p, string profileId)
        {
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            AbilityProfile prof = AbilityProfile.CreateStandardProfiles().FirstOrDefault(x => x.Id == profileId);
            if (prof == null) { Console.Error.WriteLine("unknown profile " + profileId); return 2; }
            ShortestPathResult res = RouteSolvers.RunDijkstra(room.Graph, prof.Abilities, room.StartIndex, room.GoalIndex);
            if (!res.IsReachable) return 1;
            foreach (RouteEdge e in res.Plan)
            {
                AnchorNode a = room.Graph.Nodes[e.FromIndex], b = room.Graph.Nodes[e.ToIndex];
                double horiz = Vec3.HorizontalDistance(a.Position, b.Position), dy = b.Position.Y - a.Position.Y;
                double hold = -1;
                if (e.Action == ActionKind.Jump)
                {
                    double[] hop = MovementPhysics.ChooseHop(horiz, dy, p);
                    hold = hop != null ? hop[0] : 0;
                }

                bool low = e.Metadata.ClearanceHeight < p.StandingClearanceHeight;
                Console.WriteLine(string.Join("\t", e.Action, a.Id, b.Id, horiz.ToString("F3"), dy.ToString("F3"), e.DurationSeconds.ToString("F3"), hold.ToString("F0"), low ? "1" : "0"));
            }

            return 0;
        }

        /// <summary>Optimal plan for each profile, one action per line. No report file is written.</summary>
        private static int PrintRoutes(MovementParameters p, string onlyProfile)
        {
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            bool any = false;
            foreach (AbilityProfile prof in AbilityProfile.CreateStandardProfiles())
            {
                if (onlyProfile != null && prof.Id != onlyProfile)
                {
                    continue;
                }

                any = true;
                ShortestPathResult res = RouteSolvers.RunDijkstra(room.Graph, prof.Abilities, room.StartIndex, room.GoalIndex);
                Console.WriteLine(prof.DisplayName);
                if (!res.IsReachable)
                {
                    Console.WriteLine("  unreachable: 0 paths, 0 plans, no time");
                    continue;
                }

                double clock = 0.0;
                foreach (RouteEdge e in res.Plan)
                {
                    clock += e.DurationSeconds;
                    Console.WriteLine($"  {e.Action,-15} {room.Graph.Nodes[e.FromIndex].Id,-18} -> {room.Graph.Nodes[e.ToIndex].Id,-18} {e.DurationSeconds,6:F3}s  (t={clock:F3}s)");
                }

                Console.WriteLine($"  total {res.TotalTime.Value:F3}s, expanded nodes {res.ExpandedNodes}");
            }

            if (!any)
            {
                Console.WriteLine("unknown profile '" + onlyProfile + "' (use P0..P5)");
                return 2;
            }

            return 0;
        }

        /// <summary>
        /// The room is also a map a character runs through, so the graph must agree with its geometry:
        /// ground under every anchor and along every Walk or Slide edge, no slope the controller cannot walk,
        /// and a real gap under every WallRide and SlideJump edge.
        /// </summary>
        private static int RunMapSupportCheck(MovementParameters p, StringBuilder report)
        {
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            var problems = new List<string>();
            int anchors = 0, groundEdges = 0, gapEdges = 0;

            foreach (AnchorNode n in room.Graph.Nodes)
            {
                anchors++;
                if (DemoRoomDefinition.IsAirborne(n))
                {
                    continue;
                }

                if (!DemoRoomDefinition.HasFloorAt(room.GeometryBlocks, n.Position, 0.15))
                {
                    problems.Add($"anchor '{n.Id}' has no floor under it");
                }
            }

            foreach (RouteEdge e in room.Graph.Edges)
            {
                Vec3 a = room.Graph.Nodes[e.FromIndex].Position, b = room.Graph.Nodes[e.ToIndex].Position;
                if (e.Action == ActionKind.Walk || e.Action == ActionKind.Slide)
                {
                    groundEdges++;
                    for (int i = 0; i <= 80; i++)
                    {
                        if (!DemoRoomDefinition.HasFloorAt(room.GeometryBlocks, Vec3.Lerp(a, b, i / 80.0), 0.25))
                        {
                            problems.Add($"{e.EdgeId}: no floor at {i / 80.0:F2} of the way");
                            break;
                        }
                    }

                    double horiz = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                    double slope = Math.Atan2(Math.Abs(b.Y - a.Y), horiz) * 180.0 / Math.PI;
                    if (slope > 45.0)
                    {
                        problems.Add($"{e.EdgeId}: slope {slope:F1} deg is too steep to walk (controller limit 50)");
                    }
                }
                else if (e.Action == ActionKind.WallRide || e.Action == ActionKind.SlideJump)
                {
                    gapEdges++;
                    for (int i = 30; i <= 50; i++)
                    {
                        if (DemoRoomDefinition.HasFloorAt(room.GeometryBlocks, Vec3.Lerp(a, b, i / 80.0), 1.0))
                        {
                            problems.Add($"{e.EdgeId}: there is floor under the middle of the gap, so it can be walked");
                            break;
                        }
                    }
                }
            }

            report.AppendLine("## 6. Playable Map Support Check");
            report.AppendLine();
            report.AppendLine($"- Anchors checked: **{anchors}** | Walk/Slide edges checked: **{groundEdges}** | WallRide/SlideJump gaps checked: **{gapEdges}** | Blocks: **{room.GeometryBlocks.Count}**");
            foreach (string problem in problems)
            {
                Console.WriteLine("[FAIL] " + problem);
                report.AppendLine("- **FAIL** " + problem);
            }

            if (problems.Count == 0)
            {
                Console.WriteLine($"[PASS] Floor under {anchors} anchors and {groundEdges} Walk/Slide edges; {gapEdges} WallRide/SlideJump gaps are real ({room.GeometryBlocks.Count} blocks)");
                report.AppendLine("- **PASS** Every anchor and every Walk/Slide edge has ground under it, no walkway is steeper than 45 degrees, and every WallRide/SlideJump edge crosses a real gap.");
            }

            report.AppendLine();
            return problems.Count;
        }

        /// <summary>
        /// The graph lists the moves the course was designed around. This check looks for moves it does not list.
        /// For every pair of ground anchors it tries a plain jump, a ledge grab and a pound jump between the nearest
        /// points a character can stand on (pad edge to pad edge, not anchor to anchor), with walls in the way taken
        /// into account. The moves found are added to a copy of the graph; the check fails if any profile reaches
        /// the goal faster on the copy than on the listed graph.
        /// Not covered: slide jumps, wall kicks and wall rides off unlisted surfaces, and standing on top of a wall.
        /// </summary>
        private static int RunLoopholeCheck(MovementParameters p, StringBuilder report)
        {
            const double Margin = 0.3;   // how close to a pad edge the feet can stand
            const double Grid = 0.5;     // spacing of the standing points tried on a pad
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            RouteMultigraph g = room.Graph;
            IReadOnlyList<RoomBlock> blocks = room.GeometryBlocks;

            double Top(RoomBlock bl) => bl.Center.Y + bl.Size.Y * 0.5;
            double Bottom(RoomBlock bl) => bl.Center.Y - bl.Size.Y * 0.5;
            bool Flat(RoomBlock bl) => Math.Abs(bl.PitchDegrees) < 1e-9 && Math.Abs(bl.YawDegrees) < 1e-9;

            // Segment against a block that is widened sideways by `inflate` (the character's radius).
            bool Hits(Vec3 from, Vec3 to, RoomBlock bl, double inflate)
            {
                double[] o = { from.X, from.Y, from.Z }, d = { to.X - from.X, to.Y - from.Y, to.Z - from.Z };
                double[] lo = { bl.Center.X - bl.Size.X / 2 - inflate, Bottom(bl), bl.Center.Z - bl.Size.Z / 2 - inflate };
                double[] hi = { bl.Center.X + bl.Size.X / 2 + inflate, Top(bl), bl.Center.Z + bl.Size.Z / 2 + inflate };
                double tMin = 0.0, tMax = 1.0;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (Math.Abs(d[axis]) < 1e-12)
                    {
                        if (o[axis] < lo[axis] || o[axis] > hi[axis]) return false;
                        continue;
                    }

                    double t1 = (lo[axis] - o[axis]) / d[axis], t2 = (hi[axis] - o[axis]) / d[axis];
                    tMin = Math.Max(tMin, Math.Min(t1, t2));
                    tMax = Math.Min(tMax, Math.Max(t1, t2));
                    if (tMin > tMax) return false;
                }

                return true;
            }

            // Standing points of every ground anchor: a grid over the pad(s) it stands on, kept where the straight
            // walk from the anchor crosses no wall (tested at shin and at chest height, so a low door blocks it).
            List<AnchorNode> ground = g.Nodes.Where(n => !DemoRoomDefinition.IsAirborne(n)).ToList();
            var pads = new Dictionary<int, List<RoomBlock>>();
            var stand = new Dictionary<int, List<Vec3>>();
            foreach (AnchorNode n in ground)
            {
                List<RoomBlock> own = blocks.Where(bl => Flat(bl) && Math.Abs(Top(bl) - n.Position.Y) <= 0.15
                    && Math.Abs(n.Position.X - bl.Center.X) <= bl.Size.X * 0.5 + 1e-6
                    && Math.Abs(n.Position.Z - bl.Center.Z) <= bl.Size.Z * 0.5 + 1e-6).ToList();
                pads[n.Index] = own;
                var points = new List<Vec3> { n.Position };
                foreach (RoomBlock bl in own)
                {
                    double x0 = bl.Center.X - bl.Size.X * 0.5 + Margin, x1 = bl.Center.X + bl.Size.X * 0.5 - Margin;
                    double z0 = bl.Center.Z - bl.Size.Z * 0.5 + Margin, z1 = bl.Center.Z + bl.Size.Z * 0.5 - Margin;
                    int nx = Math.Max(1, (int)Math.Ceiling((x1 - x0) / Grid)), nz = Math.Max(1, (int)Math.Ceiling((z1 - z0) / Grid));
                    for (int i = 0; i <= nx; i++)
                    {
                        for (int j = 0; j <= nz; j++)
                        {
                            var q = new Vec3(x0 + (x1 - x0) * i / nx, n.Position.Y, z0 + (z1 - z0) * j / nz);
                            bool walled = false;
                            foreach (double h in new[] { 0.3, 1.0 })
                            {
                                var s0 = new Vec3(n.Position.X, n.Position.Y + h, n.Position.Z);
                                var s1 = new Vec3(q.X, q.Y + h, q.Z);
                                foreach (RoomBlock w in blocks)
                                {
                                    if (!own.Contains(w) && Top(w) > n.Position.Y + 0.2 && Hits(s0, s1, w, 0.25)) { walled = true; break; }
                                }

                                if (walled) break;
                            }

                            if (!walled) points.Add(q);
                        }
                    }
                }

                stand[n.Index] = points;
            }

            // A block stops a move when the straight line over the ground crosses it and it leaves no way over
            // (its top is above the highest point of the move) and no way under (less than a body height of room).
            bool MoveBlocked(Vec3 from, Vec3 to, double peak, int fromIndex, int toIndex)
            {
                foreach (RoomBlock w in blocks)
                {
                    if (pads[fromIndex].Contains(w) || pads[toIndex].Contains(w)) continue;
                    if (Top(w) <= Math.Min(from.Y, to.Y) + 0.05) continue;
                    if (Bottom(w) >= Math.Max(from.Y, to.Y) + 1.8) continue;
                    if (Top(w) <= from.Y + peak) continue;
                    if (Hits(new Vec3(from.X, w.Center.Y, from.Z), new Vec3(to.X, w.Center.Y, to.Z), w, 0.25)) return true;
                }

                return false;
            }

            ActionKind[] kinds = { ActionKind.Jump, ActionKind.LedgeGrab, ActionKind.PoundJump };
            double poundPeak = p.GroundPoundBounceVerticalSpeed * p.GroundPoundBounceVerticalSpeed / (2.0 * p.PseudoregaliaGravity);
            double[] peaks = { p.JumpHeight, p.JumpHeight + p.LedgeExtraReachHeight, poundPeak };
            var listed = new HashSet<(int, int, ActionKind)>(g.Edges.Select(e => (e.FromIndex, e.ToIndex, e.Action)));

            var extras = new List<(int From, int To, ActionKind Kind, double Cost)>();
            foreach (AnchorNode a in ground)
            {
                foreach (AnchorNode b in ground)
                {
                    if (a.Index == b.Index || Vec3.Distance(a.Position, b.Position) > 16.0) continue;

                    // For every standing point of a, the nearest standing point of b; the eight closest pairs are tried.
                    var pairs = new List<(Vec3 A, Vec3 B, double Dist)>();
                    foreach (Vec3 sa in stand[a.Index])
                    {
                        Vec3 best = stand[b.Index][0];
                        double bestDist = double.MaxValue;
                        foreach (Vec3 sb in stand[b.Index])
                        {
                            double dist = Vec3.HorizontalDistance(sa, sb);
                            if (dist < bestDist) { bestDist = dist; best = sb; }
                        }

                        pairs.Add((sa, best, bestDist));
                    }

                    pairs.Sort((x, y) => x.Dist.CompareTo(y.Dist));
                    for (int k = 0; k < kinds.Length; k++)
                    {
                        if (listed.Contains((a.Index, b.Index, kinds[k]))) continue;
                        // A listed jump or walk already covers what a plain jump or a ledge grab would do here.
                        if (kinds[k] != ActionKind.PoundJump
                            && (listed.Contains((a.Index, b.Index, ActionKind.Jump)) || listed.Contains((a.Index, b.Index, ActionKind.LedgeGrab))
                                || listed.Contains((a.Index, b.Index, ActionKind.Walk)))) continue;

                        double bestCost = double.MaxValue;
                        foreach ((Vec3 A, Vec3 B, double Dist) pair in pairs.Take(8))
                        {
                            EdgePhysicsCheck check = MovementPhysics.ComputeAndValidate(pair.A, pair.B, kinds[k], p, new EdgeMetadata());
                            if (!check.IsReachable || MoveBlocked(pair.A, pair.B, peaks[k], a.Index, b.Index)) continue;
                            double cost = Vec3.HorizontalDistance(a.Position, pair.A) / p.WalkSpeed + check.DurationSeconds
                                + Vec3.HorizontalDistance(pair.B, b.Position) / p.WalkSpeed;
                            bestCost = Math.Min(bestCost, cost);
                        }

                        if (bestCost < double.MaxValue) extras.Add((a.Index, b.Index, kinds[k], bestCost));
                    }
                }
            }

            RouteMultigraph augmented = DemoRoomDefinition.Build(p).Graph;
            for (int i = 0; i < extras.Count; i++)
            {
                (int From, int To, ActionKind Kind, double Cost) x = extras[i];
                augmented.AddEdge($"X{i + 1:D3}_{x.Kind}_{g.Nodes[x.From].Id}_to_{g.Nodes[x.To].Id}", x.From, x.To, x.Kind,
                    MovementPhysics.GetRequiredAbilities(x.Kind), x.Cost, new EdgeMetadata { Note = "unlisted" });
            }

            report.AppendLine("## 7. Unlisted Move Check");
            report.AppendLine();
            report.AppendLine($"- Ground anchors: **{ground.Count}** | Unlisted moves that are physically possible pad edge to pad edge: **{extras.Count}** "
                + $"(jump {extras.Count(x => x.Kind == ActionKind.Jump)}, ledge grab {extras.Count(x => x.Kind == ActionKind.LedgeGrab)}, pound jump {extras.Count(x => x.Kind == ActionKind.PoundJump)})");

            int fails = 0;
            foreach (AbilityProfile prof in AbilityProfile.CreateStandardProfiles())
            {
                ShortestPathResult plain = RouteSolvers.RunDijkstra(g, prof.Abilities, room.StartIndex, room.GoalIndex);
                ShortestPathResult withExtras = RouteSolvers.RunDijkstra(augmented, prof.Abilities, room.StartIndex, room.GoalIndex);
                double gain = plain.TotalTime.Value - withExtras.TotalTime.Value;
                if (gain > 0.05)
                {
                    fails++;
                    string used = string.Join(", ", withExtras.Plan.Where(e => e.EdgeId.StartsWith("X", StringComparison.Ordinal))
                        .Select(e => $"{e.Action} {augmented.Nodes[e.FromIndex].Id} -> {augmented.Nodes[e.ToIndex].Id} ({e.DurationSeconds:F2}s)"));
                    Console.WriteLine($"[FAIL] {prof.Id}: unlisted moves save {gain:F2}s ({plain.TotalTime.Value:F2}s -> {withExtras.TotalTime.Value:F2}s): {used}");
                    report.AppendLine($"- **FAIL** {prof.Id}: unlisted moves save {gain:F2}s: {used}");
                }
            }

            if (fails == 0)
            {
                Console.WriteLine($"[PASS] {extras.Count} unlisted jumps, ledge grabs and pound jumps are possible between pads; none of them shortens the route of any profile");
                report.AppendLine("- **PASS** None of them shortens the route of any profile, so the listed graph does not miss a shortcut of these kinds.");
            }

            report.AppendLine("- Not covered by this check: slide jumps, wall kicks and wall rides off surfaces the graph does not list, and standing on top of a wall.");
            report.AppendLine();
            return fails;
        }

        /// <summary>
        /// Walls and the paths drawn through the room.
        /// (a) Every wall carries a cap that overhangs each of its faces and is too thin for a ledge grab.
        /// (b) No wall hangs less than 2 m above a floor, except the lintel of a low door: nothing can be walked or
        ///     slid under by accident.
        /// (c) The path the replay draws for an edge does not enter a block.
        /// </summary>
        private static int RunWallCheck(MovementParameters p, StringBuilder report)
        {
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            IReadOnlyList<RoomBlock> blocks = room.GeometryBlocks;
            var problems = new List<string>();

            double X0(RoomBlock b) => b.Center.X - b.Size.X / 2;
            double X1(RoomBlock b) => b.Center.X + b.Size.X / 2;
            double Y0(RoomBlock b) => b.Center.Y - b.Size.Y / 2;
            double Y1(RoomBlock b) => b.Center.Y + b.Size.Y / 2;
            double Z0(RoomBlock b) => b.Center.Z - b.Size.Z / 2;
            double Z1(RoomBlock b) => b.Center.Z + b.Size.Z / 2;
            bool Flat(RoomBlock b) => Math.Abs(b.PitchDegrees) < 1e-9 && Math.Abs(b.YawDegrees) < 1e-9;
            bool IsWall(RoomBlock b) => b.Kind == RoomBlockKind.WallRideSurface || b.Kind == RoomBlockKind.WallKickShaft || b.Kind == RoomBlockKind.LowTunnelRoof;
            bool IsFloor(RoomBlock b) => !IsWall(b) && b.Kind != RoomBlockKind.WallCap && b.Kind != RoomBlockKind.Landmark;

            List<RoomBlock> walls = blocks.Where(IsWall).ToList(), caps = blocks.Where(b => b.Kind == RoomBlockKind.WallCap).ToList();
            foreach (RoomBlock w in walls)
            {
                bool capped = caps.Any(c => Math.Abs(Y0(c) - Y1(w)) < 0.01 && c.Size.Y < 0.4
                    && X0(c) <= X0(w) - 0.7 && X1(c) >= X1(w) + 0.7 && Z0(c) <= Z0(w) - 0.7 && Z1(c) >= Z1(w) + 0.7);
                if (!capped) problems.Add($"wall '{w.Name}' has no cap over its top (0.7 m overhang on every side, thinner than 0.4 m)");
                if (Math.Min(w.Size.X, w.Size.Z) < 1.0 - 1e-9) problems.Add($"wall '{w.Name}' is thinner than 1 m");

                if (w.Name.EndsWith("_lintel", StringComparison.Ordinal)) continue;
                foreach (RoomBlock f in blocks.Where(b => IsFloor(b) && Flat(b)))
                {
                    bool overlap = X0(w) < X1(f) - 0.05 && X1(w) > X0(f) + 0.05 && Z0(w) < Z1(f) - 0.05 && Z1(w) > Z0(f) + 0.05;
                    double gap = Y0(w) - Y1(f);
                    if (overlap && gap > 0.05 && gap < 2.0) problems.Add($"wall '{w.Name}' hangs {gap:F2} m above floor '{f.Name}': it can be passed underneath");
                }
            }

            // Replay paths: a point just above the feet, against floors as they are and walls widened by the body radius.
            int sampled = 0;
            foreach (RouteEdge e in room.Graph.Edges)
            {
                AnchorNode from = room.Graph.Nodes[e.FromIndex], to = room.Graph.Nodes[e.ToIndex];
                string hit = null;
                for (int i = 2; i <= 48 && hit == null; i++)
                {
                    Vec3 q = DemoRoomDefinition.SampleEdgeTrajectory(from, to, e, p, i / 50.0);
                    foreach (RoomBlock b in blocks)
                    {
                        if (!Flat(b) || b.Kind == RoomBlockKind.Landmark) continue;
                        double r = IsWall(b) ? 0.2 : 0.0;
                        if (q.X > X0(b) - r && q.X < X1(b) + r && q.Z > Z0(b) - r && q.Z < Z1(b) + r && q.Y + 0.15 > Y0(b) + 0.02 && q.Y + 0.15 < Y1(b) - 0.02)
                        {
                            hit = $"{b.Name} at {i * 2}% of the way";
                            break;
                        }
                    }
                }

                sampled++;
                if (hit != null) problems.Add($"{e.EdgeId}: the replay path passes through {hit}");
            }

            report.AppendLine("## 8. Wall And Replay Path Check");
            report.AppendLine();
            report.AppendLine($"- Walls: **{walls.Count}** | Caps: **{caps.Count}** | Replay paths sampled: **{sampled}**");
            foreach (string problem in problems)
            {
                Console.WriteLine("[FAIL] " + problem);
                report.AppendLine("- **FAIL** " + problem);
            }

            if (problems.Count == 0)
            {
                Console.WriteLine($"[PASS] {walls.Count} walls are 1 m thick and capped, none can be passed underneath, and {sampled} replay paths stay out of the blocks");
                report.AppendLine("- **PASS** Every wall is at least 1 m thick and carries a cap that overhangs each face by 0.7 m or more and is thinner than 0.4 m; "
                    + "no wall hangs less than 2 m above a floor (low-door lintels apart); no replay path enters a block.");
            }

            report.AppendLine();
            return problems.Count;
        }

        private static string FindRepoRoot()
        {
            DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "data", "PlayerMovement.PseudoregaliaBaseline.xml")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            return Directory.GetCurrentDirectory();
        }

        private static int RunUnitTests(MovementParameters p, StringBuilder report)
        {
            int fails = 0;
            report.AppendLine("## 1. Core Unit & Edge-Case Checks");
            report.AppendLine();

            void Assert(bool cond, string name, string detail)
            {
                string status = cond ? "PASS" : "FAIL";
                Console.WriteLine($"[{status}] {name}: {detail}");
                report.AppendLine($"- **{status}** `{name}`: {detail}");
                if (!cond)
                {
                    fails++;
                }
            }

            // 1) Parallel edges: 1 simple path, 2 action plans
            var g1 = new RouteMultigraph();
            g1.AddNode("A", "A", new Vec3(0, 0, 0));
            g1.AddNode("B", "B", new Vec3(5, 0, 0));
            g1.AddEdge("e_walk", "A", "B", ActionKind.Walk, AbilityMask.None, 5.0 / 5.5);
            g1.AddEdge("e_slide", "A", "B", ActionKind.Slide, AbilityMask.Slide, 0.55);
            var dfs1 = RouteSolvers.RunDfs(g1, AbilityMask.Slide, 0, 1);
            Assert(dfs1.IsComplete && dfs1.PathCount == 1 && dfs1.PlanCount == 2 && Math.Abs(dfs1.MinTime.Value - 0.55) < 1e-9,
                "ParallelEdgeCounting", $"Paths={dfs1.PathCount}, Plans={dfs1.PlanCount}, MinTime={dfs1.MinTime:F4}s");

            // 2) Start == Goal
            var dfsSame = RouteSolvers.RunDfs(g1, AbilityMask.None, 0, 0);
            var dijSame = RouteSolvers.RunDijkstra(g1, AbilityMask.None, 0, 0);
            var astSame = RouteSolvers.RunAStar(g1, AbilityMask.None, 0, 0);
            Assert(dfsSame.PathCount == 1 && dfsSame.PlanCount == 1 && dfsSame.MinTime == 0.0
                && dijSame.IsReachable && dijSame.TotalTime == 0.0 && astSame.IsReachable && astSame.TotalTime == 0.0,
                "StartEqualsGoal", "1 path, 1 empty plan, 0.0s across DFS/Dijkstra/A*");

            // 3) Unreachable goal
            var gUnreach = new RouteMultigraph();
            gUnreach.AddNode("A", "A", new Vec3(0, 0, 0));
            gUnreach.AddNode("B", "B", new Vec3(10, 0, 0));
            var sumUnreach = RouteSolvers.EvaluateAll(gUnreach, AbilityMask.None, 0, 1);
            Assert(!sumUnreach.Dfs.IsReachable && sumUnreach.Dfs.PathCount == 0 && sumUnreach.Dfs.PlanCount == 0
                && !sumUnreach.Dijkstra.IsReachable && !sumUnreach.AStar.IsReachable,
                "UnreachableGoal", "0 paths, 0 plans, no time across DFS/Dijkstra/A*");

            // 4) Deliberately inconsistent A* heuristic triggers fallback to h=0 and still finds exact optimal time
            var gInc = new RouteMultigraph();
            gInc.AddNode("A", "A", new Vec3(0, 0, 0));
            gInc.AddNode("B", "B", new Vec3(10, 0, 0));
            gInc.AddNode("C", "C", new Vec3(20, 0, 0));
            // True edge speed from A->B is 20 m/s (0.5s for 10m), while overrideMaxSpeed=5 m/s overestimates h(A)=4s > 0.5 + h(B)=2.5s!
            gInc.AddEdge("fast_ab", "A", "B", ActionKind.SlideJump, AbilityMask.None, 0.5);
            gInc.AddEdge("walk_bc", "B", "C", ActionKind.Walk, AbilityMask.None, 2.0);
            var dijInc = RouteSolvers.RunDijkstra(gInc, AbilityMask.None, 0, 2);
            var astInc = RouteSolvers.RunAStar(gInc, AbilityMask.None, 0, 2, overrideMaxSpeed: 5.0);
            Assert(astInc.HeuristicFallbackTriggered && Math.Abs(astInc.TotalTime.Value - dijInc.TotalTime.Value) < 1e-9,
                "AStarConsistencyFallback", $"FallbackTriggered={astInc.HeuristicFallbackTriggered}, A*={astInc.TotalTime:F4}s, Dijkstra={dijInc.TotalTime:F4}s");

            // 5) DFS timeout on dense 16-node complete graph reports unknown (PathCount==null, PlanCount==null, MinTime==null)
            var gDense = new RouteMultigraph();
            for (int i = 0; i < 16; i++)
            {
                gDense.AddNode($"d{i}", $"D{i}", new Vec3(i * 2.0, 0, (i % 4) * 2.0));
            }

            int denseSeq = 0;
            for (int u = 0; u < 16; u++)
            {
                for (int v = 0; v < 16; v++)
                {
                    if (u != v)
                    {
                        gDense.AddEdge($"D{++denseSeq}", u, v, ActionKind.Walk, AbilityMask.None, 1.0 + ((u + v) % 3) * 0.1);
                    }
                }
            }

            var dfsTimeout = RouteSolvers.RunDfs(gDense, AbilityMask.None, 0, 15, timeoutSeconds: 0.05);
            Assert(dfsTimeout.TimedOut && !dfsTimeout.IsComplete && dfsTimeout.PathCount == null && dfsTimeout.PlanCount == null && dfsTimeout.MinTime == null,
                "DfsTimeoutReportsUnknown", $"TimedOut={dfsTimeout.TimedOut}, PathCount=null, PlanCount=null, Elapsed={dfsTimeout.ElapsedMs:F1}ms");

            // 6) Verify XML SlideJump & WallRide & AirBackflip physics numbers
            var sjCheck = MovementPhysics.ComputeAndValidate(new Vec3(0, 0, 0), new Vec3(9.0, 0, 0), ActionKind.SlideJump, p);
            var sjFail = MovementPhysics.ComputeAndValidate(new Vec3(0, 0, 0), new Vec3(9.5, 0, 0), ActionKind.SlideJump, p);
            var wrCheck = MovementPhysics.ComputeAndValidate(new Vec3(0, 0, 0), new Vec3(7.5, -0.1, 0), ActionKind.WallRide, p, new EdgeMetadata { WallLength = 8.5, WallNormal = new Vec3(0, 0, 1) });
            var bfCheck = MovementPhysics.ComputeAndValidate(new Vec3(0, 0, 0), new Vec3(2.0, 3.0, 0), ActionKind.AirBackflip, p);
            var bfFail = MovementPhysics.ComputeAndValidate(new Vec3(0, 0, 0), new Vec3(2.0, 3.6, 0), ActionKind.AirBackflip, p);
            Assert(sjCheck.IsReachable && !sjFail.IsReachable && Math.Abs(sjCheck.DurationSeconds - 0.8262) < 0.01,
                "XmlPhysicsSlideJump", $"9.0m OK ({sjCheck.DurationSeconds:F4}s), 9.5m rejected");
            Assert(wrCheck.IsReachable && wrCheck.DurationSeconds > 0.7 && wrCheck.DurationSeconds < 1.3,
                "XmlPhysicsWallRide", $"7.5m wall ride OK ({wrCheck.DurationSeconds:F4}s, integrated from WallRun curves)");
            Assert(bfCheck.IsReachable && !bfFail.IsReachable,
                "XmlPhysicsAirBackflip", $"dy=3.0m OK ({bfCheck.DurationSeconds:F4}s), dy=3.6m rejected");

            report.AppendLine();
            return fails;
        }

        private static int RunAccuracyExperiment(StringBuilder report)
        {
            int fails = 0;
            int[] sizes = { 6, 8, 10, 12 };
            int seedsPerSize = 5;

            report.AppendLine("## 2. Accuracy Experiment (Synthetic Graphs: 6 / 8 / 10 / 12 nodes)");
            report.AppendLine();
            report.AppendLine("| Nodes | Seed | Edges | Paths | Plans | DFS (s) | Dijkstra (s) | A* (s) | Max Diff (s) | Unreachable Check | Status |");
            report.AppendLine("| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :---: | :---: |");

            AbilityMask allAbilities = AbilityMask.Slide | AbilityMask.WallKick | AbilityMask.AirBackflip | AbilityMask.SlideJump;

            foreach (int n in sizes)
            {
                for (int s = 0; s < seedsPerSize; s++)
                {
                    int seed = n * 100 + s + 1;
                    SyntheticGraphInstance inst = SyntheticGraphGenerator.GenerateAccuracyGraph(n, seed, includeUnreachable: true);

                    RouteQuerySummary res = RouteSolvers.EvaluateAll(inst.Graph, allAbilities, inst.StartIndex, inst.GoalIndex, dfsTimeoutSeconds: 1.0);
                    RouteQuerySummary unreach = RouteSolvers.EvaluateAll(inst.Graph, allAbilities, inst.StartIndex, inst.UnreachableNodeIndex, dfsTimeoutSeconds: 1.0);

                    bool ok = res.Dfs.IsComplete
                        && res.Dfs.IsReachable
                        && res.Dijkstra.IsReachable
                        && res.AStar.IsReachable
                        && !res.AStar.HeuristicFallbackTriggered;

                    double maxDiff = double.PositiveInfinity;
                    if (ok)
                    {
                        double d1 = Math.Abs(res.Dfs.MinTime.Value - res.Dijkstra.TotalTime.Value);
                        double d2 = Math.Abs(res.Dfs.MinTime.Value - res.AStar.TotalTime.Value);
                        double d3 = Math.Abs(res.Dijkstra.TotalTime.Value - res.AStar.TotalTime.Value);
                        maxDiff = Math.Max(d1, Math.Max(d2, d3));
                        ok = maxDiff < 1e-8;
                    }

                    bool unreachOk = unreach.Dfs.IsComplete && !unreach.Dfs.IsReachable
                        && unreach.Dfs.PathCount == 0 && unreach.Dfs.PlanCount == 0
                        && !unreach.Dijkstra.IsReachable && !unreach.AStar.IsReachable;

                    bool rowPass = ok && unreachOk;
                    if (!rowPass)
                    {
                        fails++;
                    }

                    string status = rowPass ? "PASS" : "FAIL";
                    Console.WriteLine($"[{status}] N={n,2} seed={seed} edges={inst.Graph.EdgeCount,2} paths={res.Dfs.PathCount} plans={res.Dfs.PlanCount} min={res.Dijkstra.TotalTime:F6}s diff={maxDiff:E2}");
                    report.AppendLine($"| {n} | {seed} | {inst.Graph.EdgeCount} | {res.Dfs.PathCount} | {res.Dfs.PlanCount} | {res.Dfs.MinTime:F6} | {res.Dijkstra.TotalTime:F6} | {res.AStar.TotalTime:F6} | {maxDiff:E2} | {(unreachOk ? "PASS" : "FAIL")} | {status} |");
                }
            }

            report.AppendLine();
            return fails;
        }

        private static int RunAbilityProgressionExperiment(MovementParameters p, StringBuilder report)
        {
            int fails = 0;
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            IReadOnlyList<AbilityProfile> profiles = AbilityProfile.CreateStandardProfiles();

            report.AppendLine("## 3. Ability Progression Experiment (Single Demo Room, Fixed Start -> Goal)");
            report.AppendLine();
            report.AppendLine($"- Room anchors: **{room.Graph.NodeCount}** | Total directed edges: **{room.Graph.EdgeCount}**");
            report.AppendLine();
            report.AppendLine("| Profile | Available Edges | Reachable Nodes | Newly Opened Landmarks | Simple Paths | Action Plans | Min Time (s) | Delta vs Prev (s) | Dijkstra Exp | A* Exp | Optimal Action Sequence |");
            report.AppendLine("| --- | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |");

            HashSet<int> prevReachable = null;
            double? prevMinTime = null;
            var summaries = new Dictionary<string, RouteQuerySummary>();

            foreach (AbilityProfile prof in profiles)
            {
                RouteQuerySummary res = RouteSolvers.EvaluateAll(room.Graph, prof.Abilities, room.StartIndex, room.GoalIndex, dfsTimeoutSeconds: 1.0);
                summaries[prof.Id] = res;

                var newlyOpened = new List<string>();
                if (prevReachable != null)
                {
                    foreach (int idx in res.ReachableNodeIndices)
                    {
                        if (!prevReachable.Contains(idx))
                        {
                            newlyOpened.Add(room.Graph.Nodes[idx].Id);
                        }
                    }

                    // Monotonicity checks
                    bool subsetOk = prevReachable.IsSubsetOf(res.ReachableNodeIndices);
                    bool timeOk = res.Dijkstra.TotalTime.Value <= prevMinTime.Value + 1e-9;
                    if (!subsetOk || !timeOk)
                    {
                        Console.WriteLine($"[FAIL] Monotonicity violated at {prof.Id}: subsetOk={subsetOk}, timeOk={timeOk}");
                        fails++;
                    }
                }

                // Agreement across all 3 solvers
                if (!res.Dfs.IsComplete || Math.Abs(res.Dfs.MinTime.Value - res.Dijkstra.TotalTime.Value) > 1e-8
                    || Math.Abs(res.Dijkstra.TotalTime.Value - res.AStar.TotalTime.Value) > 1e-8)
                {
                    Console.WriteLine($"[FAIL] Solver disagreement at {prof.Id}");
                    fails++;
                }

                string deltaStr = prevMinTime.HasValue
                    ? $"{(res.Dijkstra.TotalTime.Value - prevMinTime.Value):+0.000;-0.000}s"
                    : "—";
                string actionsStr = string.Join(" -> ", res.Dijkstra.Plan.Select(e => e.Action.ToString()));
                string newStr = newlyOpened.Count > 0 ? string.Join(", ", newlyOpened) : "—";
                string pathStr = res.Dfs.IsComplete ? res.Dfs.PathCount.Value.ToString() : "unknown";
                string planStr = res.Dfs.IsComplete ? res.Dfs.PlanCount.Value.ToString() : "unknown";

                Console.WriteLine($"{prof.Id}: edges={res.AvailableEdges.Count,2}, reachable={res.ReachableNodeIndices.Count,2}, paths={pathStr}, plans={planStr}, time={res.Dijkstra.TotalTime:F3}s ({deltaStr}), Dij={res.Dijkstra.ExpandedNodes}, A*={res.AStar.ExpandedNodes}");
                Console.WriteLine($"    Plan: {actionsStr}");
                if (newlyOpened.Count > 0)
                {
                    Console.WriteLine($"    Newly opened: {newStr}");
                }

                report.AppendLine($"| {prof.DisplayName} | {res.AvailableEdges.Count} | {res.ReachableNodeIndices.Count}/{room.Graph.NodeCount} | {newStr} | {pathStr} | {planStr} | {res.Dijkstra.TotalTime:F3} | {deltaStr} | {res.Dijkstra.ExpandedNodes} | {res.AStar.ExpandedNodes} | `{actionsStr}` |");

                prevReachable = new HashSet<int>(res.ReachableNodeIndices);
                prevMinTime = res.Dijkstra.TotalTime.Value;
            }

            // Named landmark assertions (preventing vacuous monotonicity pass!)
            report.AppendLine();
            report.AppendLine("### Named Landmark & Strict Improvement Assertions");
            report.AppendLine();

            void AssertNamed(bool cond, string desc)
            {
                string st = cond ? "PASS" : "FAIL";
                Console.WriteLine($"[{st}] {desc}");
                report.AppendLine($"- **{st}** {desc}");
                if (!cond)
                {
                    fails++;
                }
            }

            // An ability move: anything but a plain jump, walk, ledge grab or drop. Sliding counts only under a low door.
            string KeyOf(RouteEdge e)
            {
                if (e.Action == ActionKind.Slide) return e.Metadata.ClearanceHeight < p.StandingClearanceHeight ? "LowSlide" : null;
                if (e.Action == ActionKind.WallRide || e.Action == ActionKind.SlideJump || e.Action == ActionKind.PoundJump
                    || e.Action == ActionKind.WallKickAscent || e.Action == ActionKind.WallKickBackflip) return e.Action.ToString();
                return null;
            }

            // A stage ends on the next hub: on its anchor, or on the anchor beside it where the planks arrive.
            var hubOf = new Dictionary<int, int>();
            for (int k = 1; k <= 4; k++)
            {
                hubOf[room.Graph.GetNodeIndex("hub" + k)] = k;
                hubOf[room.Graph.GetNodeIndex("hub" + k + "_mid")] = k;
            }

            // The ability moves of a plan, stage by stage (a stage ends at the next hub).
            List<List<string>> Stages(string profileId)
            {
                var stages = new List<List<string>> { new List<string>() };
                foreach (RouteEdge e in summaries[profileId].Dijkstra.Plan)
                {
                    string key = KeyOf(e);
                    if (key != null) stages[stages.Count - 1].Add(key);
                    if (hubOf.TryGetValue(e.ToIndex, out int reached) && !(hubOf.TryGetValue(e.FromIndex, out int left) && left == reached)) stages.Add(new List<string>());
                }

                return stages;
            }

            string Describe(string profileId) => string.Join("  |  ", Stages(profileId).Select(s => s.Count > 0 ? string.Join(" -> ", s) : "jumps only"));
            int Jumps(string profileId) => summaries[profileId].Dijkstra.Plan.Count(e => e.Action == ActionKind.Jump || e.Action == ActionKind.LedgeGrab);
            int ComboStages(string profileId) => Stages(profileId).Count(s => s.Distinct().Count() >= 2);
            double Time(string profileId) => summaries[profileId].Dijkstra.TotalTime.Value;
            bool Rejected(string from, string to, ActionKind action) => !MovementPhysics.ComputeAndValidate(
                room.Graph.GetNode(from).Position, room.Graph.GetNode(to).Position, action, p, new EdgeMetadata { WallKickCount = 3, WallGapWidth = 2.6 }).IsReachable;
            bool Consecutive(string profileId, string first, string second)
            {
                // Steps on the floor between two ability moves do not break a chain.
                List<string> keys = summaries[profileId].Dijkstra.Plan.Select(KeyOf).Where(k => k != null).ToList();
                for (int i = 0; i + 1 < keys.Count; i++) if (keys[i] == first && keys[i + 1] == second) return true;
                return false;
            }

            report.AppendLine("| Profile | Ability moves of the optimal plan, stage 1 to stage 5 | Jumps and ledge grabs |");
            report.AppendLine("| --- | --- | ---: |");
            foreach (AbilityProfile prof in profiles)
            {
                report.AppendLine($"| {prof.Id} | {Describe(prof.Id)} | {Jumps(prof.Id)} |");
            }

            report.AppendLine();

            // Gate ability of each stage, bottom to top: the reverse of the acquisition order.
            string[] gates = { "WallRide", "SlideJump", "PoundJump", "WallKickAscent", "LowSlide" };
            bool gatesFollowOwnership = true;
            for (int k = 0; k < profiles.Count; k++)
            {
                List<List<string>> stages = Stages(profiles[k].Id);
                for (int s = 0; s < 5; s++)
                {
                    bool owns = k >= 5 - s;  // stage s (0-based) opens at profile P(5-s)
                    // The kick-and-backflip of P6 is the wall-kick gate taken with one kick fewer.
                    bool takes = stages.Count == 5 && (stages[s].Contains(gates[s])
                        || (gates[s] == "WallKickAscent" && stages[s].Contains("WallKickBackflip")));
                    if (stages.Count != 5 || takes != owns) gatesFollowOwnership = false;
                }
            }

            AssertNamed(gatesFollowOwnership,
                "Stage gates bottom to top are WallRide, SlideJump, PoundJump, WallKick, Slide: each profile takes exactly the gates it owns and leaves the course line at the others");
            AssertNamed(Consecutive("P5", "SlideJump", "WallRide") && Consecutive("P5", "WallKickAscent", "WallRide"),
                "P5 chains a slide jump straight into a wall ride, and a wall kick straight into a wall ride");
            AssertNamed(Consecutive("P4", "PoundJump", "SlideJump") || Stages("P4").Any(s => s.Contains("PoundJump") && s.Contains("SlideJump")),
                "P4 combines a pound jump with a slide jump");
            AssertNamed(Consecutive("P3", "WallKickAscent", "PoundJump"), "P3 chains a wall kick straight into a pound jump");
            AssertNamed(Consecutive("P2", "LowSlide", "WallKickAscent"), "P2 slides under a low door straight into a wall-kick shaft");
            AssertNamed(Consecutive("P6", "LowSlide", "WallKickBackflip") && Time("P6") < Time("P5") - 0.2
                    && !summaries["P5"].Dijkstra.Plan.Any(e => e.Action == ActionKind.WallKickBackflip),
                $"P6 takes the stage 4 shaft with one kick and an air backflip in place of two kicks ({Time("P5") - Time("P6"):F2}s faster than P5)");
            AssertNamed(ComboStages("P1") == 0 && ComboStages("P2") == 1 && ComboStages("P3") == 2 && ComboStages("P4") == 3 && ComboStages("P5") == 4,
                $"Every unlock from P2 on adds one stage that needs two different abilities chained (P1 {ComboStages("P1")}, P2 {ComboStages("P2")}, P3 {ComboStages("P3")}, P4 {ComboStages("P4")}, P5 {ComboStages("P5")})");
            AssertNamed(summaries["P1"].Dijkstra.Plan.Count(e => KeyOf(e) == "LowSlide") == 1
                    && Stages("P1").Count == 5 && Stages("P1")[4].Contains("LowSlide") && Stages("P1").Take(4).All(s => s.Count == 0),
                "Slide alone opens exactly one passage: the low door below the summit");
            AssertNamed(summaries["P0"].Dijkstra.Plan.All(e => e.Action == ActionKind.Walk || e.Action == ActionKind.Jump || e.Action == ActionKind.LedgeGrab)
                    && Time("P0") <= 45.0 && Time("P0") >= 30.0,
                $"P0 reaches the summit on foot: planks and ramps, {summaries["P0"].Dijkstra.Plan.Count(e => e.Action == ActionKind.Jump)} jumps and "
                + $"{summaries["P0"].Dijkstra.Plan.Count(e => e.Action == ActionKind.LedgeGrab)} ledge grabs, in {Time("P0"):F1} s (aim: about 40 s; the user accepted a little over, 2026-12-07)");

            Vec3 startPos = room.Graph.Nodes[room.StartIndex].Position, goalPos = room.Graph.Nodes[room.GoalIndex].Position;
            AssertNamed(room.Graph.Nodes.All(n => n.Position.Y <= goalPos.Y + 1e-9) && goalPos.Y - startPos.Y > 20.0,
                $"The goal is the highest anchor of the course ({goalPos.Y - startPos.Y:F1} m above the start)");

            // Size of the course, measured over its anchors.
            double lengthX = room.Graph.Nodes.Max(n => n.Position.X) - room.Graph.Nodes.Min(n => n.Position.X);
            double widthZ = room.Graph.Nodes.Max(n => n.Position.Z) - room.Graph.Nodes.Min(n => n.Position.Z);
            AssertNamed(lengthX <= 72.0 && widthZ <= 30.0,
                $"The anchors of the course span {lengthX:F0} m in length and {widthZ:F0} m in width ({room.Graph.NodeCount} anchors, {room.Graph.EdgeCount} edges)");

            // Line of sight from the start pad (eye 1.6 m up) to the crown of the spire: no block in between.
            RoomBlock crown = room.GeometryBlocks.First(bl => bl.Name == "Landmark_Crown");
            var eye = new Vec3(startPos.X, startPos.Y + 1.6, startPos.Z);
            string blocker = null;
            foreach (RoomBlock bl in room.GeometryBlocks)
            {
                if (bl.Kind == RoomBlockKind.Landmark || bl.Name == "Pad_start") continue;
                double tMin = 0.0, tMax = 1.0;
                double[] o = { eye.X, eye.Y, eye.Z }, d = { crown.Center.X - eye.X, crown.Center.Y - eye.Y, crown.Center.Z - eye.Z };
                double[] lo = { bl.Center.X - bl.Size.X / 2, bl.Center.Y - bl.Size.Y / 2, bl.Center.Z - bl.Size.Z / 2 };
                double[] hi = { bl.Center.X + bl.Size.X / 2, bl.Center.Y + bl.Size.Y / 2, bl.Center.Z + bl.Size.Z / 2 };
                bool hit = true;
                for (int axis = 0; axis < 3 && hit; axis++)
                {
                    if (Math.Abs(d[axis]) < 1e-12) { hit = o[axis] >= lo[axis] && o[axis] <= hi[axis]; continue; }
                    double t1 = (lo[axis] - o[axis]) / d[axis], t2 = (hi[axis] - o[axis]) / d[axis];
                    tMin = Math.Max(tMin, Math.Min(t1, t2)); tMax = Math.Min(tMax, Math.Max(t1, t2));
                    hit = tMin <= tMax;
                }

                if (hit) { blocker = bl.Name; break; }
            }

            // Sight lines from the start pad to nine points across the crown: how many reach it.
            bool Sees(Vec3 target)
            {
                foreach (RoomBlock bl in room.GeometryBlocks)
                {
                    if (bl.Kind == RoomBlockKind.Landmark || bl.Name == "Pad_start") continue;
                    double[] o = { eye.X, eye.Y, eye.Z }, d = { target.X - eye.X, target.Y - eye.Y, target.Z - eye.Z };
                    double[] lo = { bl.Center.X - bl.Size.X / 2, bl.Center.Y - bl.Size.Y / 2, bl.Center.Z - bl.Size.Z / 2 };
                    double[] hi = { bl.Center.X + bl.Size.X / 2, bl.Center.Y + bl.Size.Y / 2, bl.Center.Z + bl.Size.Z / 2 };
                    double tMin = 0.0, tMax = 1.0;
                    bool hit = true;
                    for (int axis = 0; axis < 3 && hit; axis++)
                    {
                        if (Math.Abs(d[axis]) < 1e-12) { hit = o[axis] >= lo[axis] && o[axis] <= hi[axis]; continue; }
                        double t1 = (lo[axis] - o[axis]) / d[axis], t2 = (hi[axis] - o[axis]) / d[axis];
                        tMin = Math.Max(tMin, Math.Min(t1, t2)); tMax = Math.Min(tMax, Math.Max(t1, t2));
                        hit = tMin <= tMax;
                    }

                    if (hit) return false;
                }

                return true;
            }

            int clear = 0;
            for (int i = 0; i < 9; i++)
            {
                double z = crown.Center.Z - crown.Size.Z / 2 + crown.Size.Z * (i + 0.5) / 9.0;
                if (Sees(new Vec3(crown.Center.X - crown.Size.X / 2, crown.Center.Y, z))) clear++;
            }

            AssertNamed(blocker == null && clear >= 5,
                $"The crown of the spire is in view from the start pad: {clear} of 9 sight lines across it are clear");

            AssertNamed(Rejected("s2_l0_2_run", "hub2", ActionKind.Jump) && Rejected("start", "s1_l0_1_leap_air", ActionKind.Jump),
                "The slide-jump gaps are rejected for a plain jump");
            // Stage 2: the jump out of a slide keeps the slide's speed for anyone with Slide. Under the slab over the
            // gap only hops whose apex leaves room for the body fit; the longest of them must fall short of the gap,
            // and the slide jump (apex 1.02 m) must fit under the slab and reach across.
            {
                RoomBlock slab = room.GeometryBlocks.First(bl => bl.Name == "s2_l0_ceiling");
                RoomBlock ledge = room.GeometryBlocks.First(bl => bl.Name == "s2_l0_1_pound");
                RoomBlock landing = room.GeometryBlocks.First(bl => bl.Name == "Pad_hub2_shelf");
                double gap = (landing.Center.X - landing.Size.X / 2) - (ledge.Center.X + ledge.Size.X / 2);
                double headroom = (slab.Center.Y - slab.Size.Y / 2) - (ledge.Center.Y + ledge.Size.Y / 2);
                const double body = 1.3, slideJumpApex = 1.02;
                double longestHop = MovementPhysics.JumpHops.Where(h => h[1] + body <= headroom).Select(h => MovementPhysics.SlideHopSpeed * h[3]).DefaultIfEmpty(0).Max();
                double kickGain = MovementPhysics.SlideHopSpeed * MovementPhysics.AirKickStallSeconds;
                double kickedJump = MovementPhysics.SlideJumpRunDistance + p.SlideJumpHorizontalSpeed * MovementPhysics.AirKickStallSeconds;
                AbilityMask gapNeeds = room.Graph.Edges.First(e => e.Action == ActionKind.SlideJump && room.Graph.Nodes[e.ToIndex].Id == "hub2").RequiredAbilities;
                AssertNamed(longestHop + kickGain < gap - 0.4 && slideJumpApex + body < headroom - 0.1 && kickedJump > gap + 0.4
                        && MovementPhysics.SlideJumpRunDistance < gap - 1.0 && gapNeeds == (AbilityMask.SlideJump | AbilityMask.WallKick)
                        && slab.Center.X - slab.Size.X / 2 < ledge.Center.X + ledge.Size.X / 2 - 2.5,
                    $"Stage 2 gap {gap:F1} m under a slab {headroom:F1} m up: with an air kick the longest slide hop that fits reaches {longestHop + kickGain:F1} m, the slide jump {kickedJump:F2} m ({MovementPhysics.SlideJumpRunDistance:F2} m without the kick)");
            }

            AssertNamed(Rejected("s3_l0_3_run", "hub3", ActionKind.LedgeGrab) && Rejected("hub1", "s2_l0_1_pound", ActionKind.LedgeGrab),
                "The pound-jump ledges are above ledge-grab reach");
            AssertNamed(Rejected("s4_l0_1_door", "hub4", ActionKind.PoundJump) && Rejected("s3_l0_1_run", "s3_l0_2_shaft", ActionKind.PoundJump),
                "The wall-kick shafts are above the pound-jump peak");
            AssertNamed(
                Time("P0") > Time("P1") + 1.0 && Time("P1") > Time("P2") + 1.0 && Time("P2") > Time("P3") + 1.0
                && Time("P3") > Time("P4") + 1.0 && Time("P4") > Time("P5") + 1.0,
                "Every unlock P0 -> P1 -> P2 -> P3 -> P4 -> P5 cuts the minimum time by more than 1 s");
            AssertNamed(Time("P5") < 0.45 * Time("P0") && Time("P5") < 0.7 * Time("P1") && Time("P5") < 0.8 * Time("P3"),
                $"All abilities: {Time("P5"):F1}s, against {Time("P0"):F1}s with none, {Time("P1"):F1}s with Slide only and {Time("P3"):F1}s with three abilities");

            report.AppendLine();
            report.AppendLine("### Time against the baseline");
            report.AppendLine();
            report.AppendLine("| Profile | Min Time (s) | Saved vs P0 (s) | Share of P0 time |");
            report.AppendLine("| --- | ---: | ---: | ---: |");
            foreach (AbilityProfile prof in profiles)
            {
                report.AppendLine($"| {prof.DisplayName} | {Time(prof.Id):F2} | {Time("P0") - Time(prof.Id):F2} | {100.0 * Time(prof.Id) / Time("P0"):F0}% |");
                Console.WriteLine($"    {prof.Id}: {Time(prof.Id),6:F2}s  ({100.0 * Time(prof.Id) / Time("P0"),3:F0}% of P0)  jumps {Jumps(prof.Id),2}  {Describe(prof.Id)}");
            }

            report.AppendLine();
            return fails;
        }

        private static int RunControlGroupExperiment(MovementParameters p, StringBuilder report)
        {
            int fails = 0;
            DemoRoomBuildResult room = DemoRoomDefinition.Build(p);
            AbilityMask p0 = AbilityMask.None;

            report.AppendLine("## 4. Control Group Experiment");
            report.AppendLine();

            // A) Uniform cost scaling (x2.5): optimal edge sequence must stay identical, total time scales by 2.5x.
            ShortestPathResult baseP0 = RouteSolvers.RunDijkstra(room.Graph, p0, room.StartIndex, room.GoalIndex);
            RouteMultigraph scaledGraph = room.Graph.CloneWithTransformedCosts(e => e.DurationSeconds * 2.5);
            ShortestPathResult scaledP0 = RouteSolvers.RunDijkstra(scaledGraph, p0, room.StartIndex, room.GoalIndex);

            bool samePlan = baseP0.Plan.Count == scaledP0.Plan.Count
                && baseP0.Plan.Zip(scaledP0.Plan, (a, b) => a.EdgeId == b.EdgeId).All(x => x);
            bool scaledTimeOk = Math.Abs(scaledP0.TotalTime.Value - baseP0.TotalTime.Value * 2.5) < 1e-8;
            bool uniformPass = samePlan && scaledTimeOk;
            if (!uniformPass)
            {
                fails++;
            }

            Console.WriteLine($"[{(uniformPass ? "PASS" : "FAIL")}] Uniform Scaling (x2.5): samePlan={samePlan}, base={baseP0.TotalTime:F4}s, scaled={scaledP0.TotalTime:F4}s");
            report.AppendLine($"- **{(uniformPass ? "PASS" : "FAIL")}** Uniform cost scaling (`×2.5` on all edges, P0): Optimal route unchanged (`{samePlan}`), total time `{baseP0.TotalTime:F4}s -> {scaledP0.TotalTime:F4}s` (exact `×2.5`).");

            // B) Selective speedup: walking 4x faster on P0. Walking round a plank corner then beats the jump that
            //    cuts it, so the corner cuts drop out of the route.
            AbilityMask p1 = AbilityMask.None;
            ShortestPathResult baseP1 = RouteSolvers.RunDijkstra(room.Graph, p1, room.StartIndex, room.GoalIndex);
            RouteMultigraph fastWalkGraph = room.Graph.CloneWithTransformedCosts(e => e.Action == ActionKind.Walk ? e.DurationSeconds * 0.25 : e.DurationSeconds);
            ShortestPathResult fastWalkP1 = RouteSolvers.RunDijkstra(fastWalkGraph, p1, room.StartIndex, room.GoalIndex);

            bool routeChanged = baseP1.Plan.Count != fastWalkP1.Plan.Count
                || !baseP1.Plan.Zip(fastWalkP1.Plan, (a, b) => a.EdgeId == b.EdgeId).All(x => x);
            bool fasterOk = fastWalkP1.TotalTime.Value < baseP1.TotalTime.Value;
            bool selectivePass = routeChanged && fasterOk;
            if (!selectivePass)
            {
                fails++;
            }

            Console.WriteLine($"[{(selectivePass ? "PASS" : "FAIL")}] Selective Speedup (Walk 4x faster, P0): routeChanged={routeChanged}, base={baseP1.TotalTime:F4}s -> selective={fastWalkP1.TotalTime:F4}s");
            report.AppendLine($"- **{(selectivePass ? "PASS" : "FAIL")}** Selective action speedup (`Walk` `×0.25` duration on P0): Optimal plan changed (`{routeChanged}`), `{baseP1.TotalTime:F4}s -> {fastWalkP1.TotalTime:F4}s` (walking round the plank corners replaces the jumps that cut them).");
            report.AppendLine();
            return fails;
        }

        private static int RunScalabilityExperiment(StringBuilder report)
        {
            int fails = 0;
            int[] sizes = { 50, 100, 250, 500 };
            const int seedCount = 10;
            const int pairCount = 3;
            const int repeats = 5;

            report.AppendLine("## 5. Scalability Experiment (50 / 100 / 250 / 500 nodes, 10 seeds × 3 pairs × 5 repeats)");
            report.AppendLine();
            report.AppendLine("| Nodes | Avg Edges | Queries | Dijkstra Median (ms) | Dijkstra p95 (ms) | A* Median (ms) | A* p95 (ms) | Dijkstra Mean Exp | A* Mean Exp | Node Reduction | Agreement |");
            report.AppendLine("| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :---: |");

            // Warmup JIT
            var warmG = SyntheticGraphGenerator.GenerateScalabilityGraph(50, 999);
            RouteSolvers.RunDijkstra(warmG, AbilityMask.None, 0, 49);
            RouteSolvers.RunAStar(warmG, AbilityMask.None, 0, 49);

            foreach (int n in sizes)
            {
                var dijTimes = new List<double>();
                var astTimes = new List<double>();
                var dijExp = new List<int>();
                var astExp = new List<int>();
                long totalEdges = 0;
                bool allAgree = true;

                for (int s = 0; s < seedCount; s++)
                {
                    int seed = n * 1000 + s + 7;
                    RouteMultigraph g = SyntheticGraphGenerator.GenerateScalabilityGraph(n, seed, neighborsPerNode: 6);
                    totalEdges += g.EdgeCount;

                    var pairRng = new Random(seed + 13);
                    for (int pair = 0; pair < pairCount; pair++)
                    {
                        int start = pairRng.Next(0, n);
                        int goal = (start + 1 + pairRng.Next(0, n - 1)) % n;

                        for (int rep = 0; rep < repeats; rep++)
                        {
                            ShortestPathResult dRes = RouteSolvers.RunDijkstra(g, AbilityMask.None, start, goal);
                            ShortestPathResult aRes = RouteSolvers.RunAStar(g, AbilityMask.None, start, goal);

                            if (dRes.IsReachable != aRes.IsReachable
                                || (dRes.IsReachable && Math.Abs(dRes.TotalTime.Value - aRes.TotalTime.Value) > 1e-8))
                            {
                                allAgree = false;
                                fails++;
                            }

                            dijTimes.Add(dRes.ElapsedMs);
                            astTimes.Add(aRes.ElapsedMs);
                            dijExp.Add(dRes.ExpandedNodes);
                            astExp.Add(aRes.ExpandedNodes);
                        }
                    }
                }

                double dijMed = Percentile(dijTimes, 0.50);
                double dijP95 = Percentile(dijTimes, 0.95);
                double astMed = Percentile(astTimes, 0.50);
                double astP95 = Percentile(astTimes, 0.95);
                double dijMeanExp = dijExp.Average();
                double astMeanExp = astExp.Average();
                double reductionPct = dijMeanExp > 0 ? (1.0 - astMeanExp / dijMeanExp) * 100.0 : 0.0;
                double avgEdges = totalEdges / (double)seedCount;

                Console.WriteLine($"N={n,3} | edges={avgEdges:F0} | Dij med={dijMed:F4}ms p95={dijP95:F4}ms exp={dijMeanExp:F1} | A* med={astMed:F4}ms p95={astP95:F4}ms exp={astMeanExp:F1} (-{reductionPct:F1}%) | agree={allAgree}");
                report.AppendLine($"| {n} | {avgEdges:F0} | {dijTimes.Count} | {dijMed:F4} | {dijP95:F4} | {astMed:F4} | {astP95:F4} | {dijMeanExp:F1} | {astMeanExp:F1} | {reductionPct:F1}% | {(allAgree ? "PASS" : "FAIL")} |");
            }

            report.AppendLine();
            return fails;
        }

        private static double Percentile(List<double> values, double p)
        {
            var sorted = new List<double>(values);
            sorted.Sort();
            if (sorted.Count == 0)
            {
                return 0.0;
            }

            double idx = p * (sorted.Count - 1);
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo == hi)
            {
                return sorted[lo];
            }

            double frac = idx - lo;
            return sorted[lo] * (1.0 - frac) + sorted[hi] * frac;
        }
    }
}
