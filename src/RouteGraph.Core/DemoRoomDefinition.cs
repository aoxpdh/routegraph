using System;
using System.Collections.Generic;

namespace OhMyGame.Prototype.RouteGraph
{
    public enum RoomBlockKind
    {
        Floor,
        Ramp,
        WallRideSurface,
        LowTunnelRoof,
        WallKickShaft,
        Terrace,
        HighLedge,
        Skybridge,
        GoalPad,
        /// <summary>The spire on the summit: what the player is climbing towards.</summary>
        Landmark,
        /// <summary>Thin slab on top of a wall, wider than the wall: keeps the character off the top.</summary>
        WallCap
    }

    public sealed class RoomBlock
    {
        public string Name { get; }
        public RoomBlockKind Kind { get; }
        public Vec3 Center { get; }
        public Vec3 Size { get; }
        public double PitchDegrees { get; }
        public double YawDegrees { get; }

        public RoomBlock(string name, RoomBlockKind kind, Vec3 center, Vec3 size, double pitchDegrees = 0.0, double yawDegrees = 0.0)
        {
            Name = name;
            Kind = kind;
            Center = center;
            Size = size;
            PitchDegrees = pitchDegrees;
            YawDegrees = yawDegrees;
        }
    }

    public sealed class DemoRoomBuildResult
    {
        public RouteMultigraph Graph { get; }
        public MovementParameters Parameters { get; }
        public IReadOnlyList<RoomBlock> GeometryBlocks { get; }
        public int StartIndex { get; }
        public int GoalIndex { get; }

        public DemoRoomBuildResult(
            RouteMultigraph graph,
            MovementParameters parameters,
            IReadOnlyList<RoomBlock> geometryBlocks,
            int startIndex,
            int goalIndex)
        {
            Graph = graph;
            Parameters = parameters;
            GeometryBlocks = geometryBlocks;
            StartIndex = startIndex;
            GoalIndex = goalIndex;
        }
    }

    /// <summary>
    /// Single source of truth for the RouteGraph demo room geometry, anchor nodes, and edges.
    /// Shared identically by the dotnet console experiments and the Unity 3D scene builder.
    /// All edges are physically validated against MovementParameters on construction.
    /// </summary>
    public static class DemoRoomDefinition
    {
        public const string StartNodeId = "start";
        public const string GoalNodeId = "goal";

        /// <summary>
        /// The course is a climb in five stages to a summit 26 m above the start and 56 m away; the spire on the
        /// summit is in view from the start pad. There is no ground: every anchor stands on a floating pad and the
        /// plain way between pads is a jump.
        /// Each stage has two ways up. The way on the course line needs the stage's gate ability, and in four of the
        /// five stages a second ability chained to it: slide jump into wall ride and wall kick into wall ride
        /// (stage 1), pound jump into slide jump (2), wall kick into pound jump (3), a slide under a low door into a
        /// wall-kick shaft (4). The other way needs no ability: a plank out to the side, a climb at its far end
        /// (jump stairs in stage 1, a ramp in stages 2 and 5, a tower of ledge grabs in stages 3 and 4), and a
        /// plank back in at the level of the next hub. Only the climbs are jumps; the flat parts are walked, or
        /// slid once Slide is owned. Where a flat corner can be cut with a jump, the jump is listed as an edge.
        /// Each leg of a chain is out of reach of the cheaper moves: a shaft climbs more than a pound jump peaks
        /// (4.14 m) and a pound-jump ledge is above ledge-grab reach (3.51 m).
        /// Walls are 1 m thick and every wall carries a cap: a slab 0.3 m thin that overhangs each face by 0.8 m.
        /// The cap is what keeps the character off the wall. A ledge grab needs free room above the head and a
        /// face at least 0.4 m tall, and the cap gives neither; and every move that gains height on a wall
        /// (wall ride, wall-run jump, wall kick) starts under the overhang, so it ends below the cap.
        /// The gate abilities appear in the reverse of the order they are acquired (wall ride at the bottom, slide at
        /// the top), so a character lacking the late abilities leaves the course line from the first stage on.
        /// Only the last stage opens with Slide alone.
        /// Stages alternate between the south (-Z) and the north (+Z) side. Edges run forward only, so the graph is
        /// acyclic and path counting always finishes.
        /// </summary>
        public static DemoRoomBuildResult Build(MovementParameters parameters = null)
        {
            MovementParameters p = parameters ?? MovementParameters.CreateBaselineDefaults();
            var g = new RouteMultigraph();
            var blocks = new List<RoomBlock>();
            int edgeSeq = 0;

            void N(string id, string label, double x, double y, double z) => g.AddNode(id, label, new Vec3(x, y, z));

            void E(string fromId, string toId, ActionKind action, EdgeMetadata meta = null)
            {
                AnchorNode from = g.GetNode(fromId);
                AnchorNode to = g.GetNode(toId);
                EdgeMetadata m = meta ?? new EdgeMetadata();
                EdgePhysicsCheck check = MovementPhysics.ComputeAndValidate(from.Position, to.Position, action, p, m);
                if (!check.IsReachable)
                {
                    throw new InvalidOperationException(
                        $"DemoRoom edge '{fromId}' -> '{toId}' ({action}) failed physics validation: {check.Diagnostic}");
                }

                AbilityMask req = MovementPhysics.GetRequiredAbilities(action);
                if (m.AirKick) req |= AbilityMask.WallKick;
                m.ExcludedAbilities = MovementPhysics.GetExcludedAbilities(action);
                string edgeId = $"E{++edgeSeq:D3}_{action}_{fromId}_to_{toId}";
                g.AddEdge(edgeId, from.Index, to.Index, action, req, check.DurationSeconds, m);
            }

            // Flat floor between two anchors: on foot always, and with the ability moves the stretch is long enough for.
            // A slide runs 6.5 m and cannot be cut short, so a shorter stretch has no Slide edge.
            void Flat(string fromId, string toId)
            {
                E(fromId, toId, ActionKind.Walk);
                Vec3 a = g.GetNode(fromId).Position, b = g.GetNode(toId).Position;
                double span = Vec3.HorizontalDistance(a, b);
                if (span >= 7.0) E(fromId, toId, ActionKind.Slide);
                foreach (ActionKind fast in new[] { ActionKind.SlideHop, ActionKind.SlideJumpRun })
                {
                    if (MovementPhysics.ComputeAndValidate(a, b, fast, p, new EdgeMetadata()).IsReachable) E(fromId, toId, fast);
                }
            }

            void Box(string name, RoomBlockKind kind, double x0, double x1, double y0, double y1, double z0, double z1)
            {
                blocks.Add(new RoomBlock(name, kind,
                    new Vec3((x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5),
                    new Vec3(Math.Abs(x1 - x0), Math.Abs(y1 - y0), Math.Abs(z1 - z0))));
            }

            const double PadThick = 0.6;
            const double PadSize = 3.0;     // ordinary pad, square
            const double StoneSize = 2.5;   // pad of the jump stairs and ledge towers
            const double PlankHalf = 1.2;   // half the width of a plank
            const double PlankThick = 0.5;
            const double CutLength = 3.0;   // a corner is cut with a jump from this far before it to this far after it
            const double WallThick = 1.0;
            const double CapReach = 0.8;    // how far a cap overhangs every face of its wall
            const double CapThick = 0.3;    // thinner than the 0.4 m face a ledge grab needs
            const double ClearAbove = 4.5;  // a wall top is this far above the floor beside it: more than a pound jump

            void Cap(string name, double x0, double x1, double top, double z0, double z1)
                => Box(name + "_cap", RoomBlockKind.WallCap, x0 - CapReach, x1 + CapReach, top, top + CapThick,
                    Math.Min(z0, z1) - CapReach, Math.Max(z0, z1) + CapReach);

            // A wall with its cap.
            void Wall(string name, RoomBlockKind kind, double x0, double x1, double y0, double y1, double z0, double z1)
            {
                Box(name, kind, x0, x1, y0, y1, z0, z1);
                Cap(name, x0, x1, y1, z0, z1);
            }

            // A pad whose surface starts 0.6 m behind the anchor and runs `length` forward (+X).
            void Pad(string name, RoomBlockKind kind, double x, double y, double z, double length = PadSize, double width = PadSize)
                => Box(name, kind, x - 0.6, x - 0.6 + length, y - PadThick, y, z - width * 0.5, z + width * 0.5);

            void Centred(string name, RoomBlockKind kind, double x, double y, double z, double size)
                => Box(name, kind, x - size * 0.5, x + size * 0.5, y - PadThick, y, z - size * 0.5, z + size * 0.5);

            // ---------------------------------------------------------------------------------------------------
            // A way is written as a cursor moving forward (+X) from its entry anchor.
            // Moves that take `onto` end on an anchor that already exists (a hub or a side-chain stone).
            // ---------------------------------------------------------------------------------------------------
            string way = null, cur = null;
            int step = 0;
            double cx = 0, cy = 0, cz = 0;

            void Begin(string wayId, string entryId)
            {
                way = wayId; step = 0; cur = entryId;
                Vec3 q = g.GetNode(entryId).Position;
                cx = q.X; cy = q.Y; cz = q.Z;
            }

            string Next(string tag) => $"{way}_{++step}_{tag}";

            void Arrive(string id) { Vec3 q = g.GetNode(id).Position; cur = id; cx = q.X; cy = q.Y; cz = q.Z; }

            // Plain jump to a new pad (dz: sideways, for zigzag stairs).
            void Hop(double dx, double dy, double dz = 0, double size = PadSize)
            {
                string id = Next("pad");
                N(id, way + " pad", cx + dx, cy + dy, cz + dz);
                Centred(id, RoomBlockKind.Floor, cx + dx, cy + dy, cz + dz, size);
                E(cur, id, ActionKind.Jump);
                Arrive(id);
            }

            // Ledge grab up to a new pad: higher than a plain jump reaches (2.06 m), within the grab (3.51 m).
            void Climb(double dx, double dy, double dz = 0)
            {
                string id = Next("ledge");
                N(id, way + " ledge", cx + dx, cy + dy, cz + dz);
                Centred(id, RoomBlockKind.Floor, cx + dx, cy + dy, cz + dz, StoneSize);
                E(cur, id, ActionKind.LedgeGrab);
                Arrive(id);
            }

            void JumpOnto(string targetId) { E(cur, targetId, ActionKind.Jump); Arrive(targetId); }

            // Walk further along the pad the cursor already stands on. `slide`: the stretch is the run-up of a slide
            // jump, which may start anywhere in a slide, so it can be slid although it is shorter than a whole slide.
            void RunOn(double dx, bool slide = false)
            {
                string id = Next("run");
                N(id, way + " run-up", cx + dx, cy, cz);
                E(cur, id, ActionKind.Walk);
                if (slide) E(cur, id, ActionKind.Slide);
                Arrive(id);
            }

            // Low door: a wall across the way, 12 m wide, with 0.85 m of headroom under it. The wall stands 2.4 m ahead
            // of the cursor, which is the room a slide needs to start, and the way goes on `after` metres behind it.
            // A slide cannot be cut short (6.5 m on open floor, and its clock stops under the door), so the floor
            // runs on behind the anchor. The wall is too wide to jump round from the planks beside the hub.
            void Door(double after, double topY)
            {
                string id = Next("door");
                double w0 = cx + 2.4, w1 = w0 + 1.6;
                Box(id + "_floor", RoomBlockKind.Floor, cx - 0.5, w1 + after + 1.3, cy - PadThick, cy, cz - 1.5, cz + 1.5);
                Box(id + "_lintel", RoomBlockKind.LowTunnelRoof, w0, w1, cy + LowClearance, topY, cz - 1.5, cz + 1.5);
                Box(id + "_wallN", RoomBlockKind.LowTunnelRoof, w0, w1, cy - PadThick, topY, cz + 1.5, cz + 6.0);
                Box(id + "_wallS", RoomBlockKind.LowTunnelRoof, w0, w1, cy - PadThick, topY, cz - 6.0, cz - 1.5);
                Cap(id + "_wall", w0, w1, topY, cz - 6.0, cz + 6.0);
                N(id, way + " behind the low door", w1 + after, cy, cz);
                E(cur, id, ActionKind.Slide, new EdgeMetadata { ClearanceHeight = LowClearance, Note = "Low door (Slide required)" });
                Arrive(id);
            }

            // Wall-kick shaft across the way: a back wall 1.3 m behind the cursor and a cliff 1.3 m ahead of it, the
            // two 2.6 m apart. The climb bounces between them (a kick sends the character straight back from the
            // wall, 2.06 m up) and ends over the top of the cliff, which is the floor that follows: `onto` (a hub)
            // or a new terrace `dy` up.
            // `backWall`: build the back wall here, with a doorway to walk in through (false when the wall of a low
            // door already stands there).
            void Shaft(double dy, int kicks, string onto = null, bool backWall = true)
            {
                string id = onto ?? Next("shaft");
                double face = cx + 1.3;
                double topY = onto != null ? g.GetNode(onto).Position.Y : cy + dy;
                if (onto != null && Math.Abs(g.GetNode(onto).Position.X - (face + 0.6)) > 1e-6)
                {
                    throw new InvalidOperationException($"Shaft onto '{onto}': the hub must stand 0.6 m behind the cliff face (x = {face + 0.6:F2}).");
                }

                string name = onto != null ? Next("shaft") : id;
                Box(name + "_floor", RoomBlockKind.Floor, cx - 1.3, face, cy - PadThick, cy, cz - 2.5, cz + 2.5);
                if (backWall)
                {
                    double b0 = cx - 1.3 - WallThick, b1 = cx - 1.3, wallTop = topY + ClearAbove;
                    Box(name + "_back_lintel", RoomBlockKind.WallKickShaft, b0, b1, cy + 2.0, wallTop, cz - 0.7, cz + 0.7);
                    Box(name + "_backN", RoomBlockKind.WallKickShaft, b0, b1, cy - PadThick, wallTop, cz + 0.7, cz + 2.5);
                    Box(name + "_backS", RoomBlockKind.WallKickShaft, b0, b1, cy - PadThick, wallTop, cz - 2.5, cz - 0.7);
                    Cap(name + "_back", b0, b1, wallTop, cz - 2.5, cz + 2.5);
                }

                // The cliff: its top is the floor above, so it carries no cap.
                Box(name + "_cliff", RoomBlockKind.Terrace, face, face + 1.0, cy - PadThick, topY - PadThick, cz - 2.5, cz + 2.5);
                if (onto == null)
                {
                    N(id, way + " shaft top", face + 0.6, topY, cz);
                    Pad(id, RoomBlockKind.Terrace, face + 0.6, topY, cz, PadSize, 5.0);
                }

                E(cur, id, ActionKind.WallKickAscent, new EdgeMetadata
                {
                    WallKickCount = kicks, WallGapWidth = 2.6, WallNormal = new Vec3(1, 0, 0), Note = kicks + "-kick shaft"
                });
                Arrive(id);
            }

            // Pound, then the high jump, onto a pad up to 4.09 m higher.
            void Pound(double dx, double dy, double padLength = PadSize, string onto = null)
            {
                string id = onto ?? Next("pound");
                if (onto == null)
                {
                    N(id, way + " pound ledge", cx + dx, cy + dy, cz);
                    Pad(id, RoomBlockKind.HighLedge, cx + dx, cy + dy, cz, padLength);
                }

                E(cur, id, ActionKind.PoundJump, new EdgeMetadata { Note = "Pound, then high jump" });
                Arrive(id);
            }

            // Slide jump across a gap no plain jump can cross. `kick`: stretched by an air kick before the landing.
            void Leap(double dx, double dy, bool air = false, string onto = null, bool kick = false)
            {
                string id = onto ?? Next(air ? "leap_air" : "leap");
                if (onto == null)
                {
                    N(id, way + (air ? " slide jump (airborne)" : " slide jump landing"), cx + dx, cy + dy, cz);
                    if (!air) Pad(id, RoomBlockKind.Skybridge, cx + dx, cy + dy, cz);
                }

                E(cur, id, ActionKind.SlideJump, new EdgeMetadata { AirKick = kick, Note = kick ? "Slide jump, air kick" : "Slide jump" });
                Arrive(id);
            }

            // Wall ride along a wall on the north side of the lane; with `exitJump` it ends in the wall-run jump (up to +1.25 m).
            // The wall starts `wallBack` behind the cursor and rises ClearAbove past the higher end of the ride, or to `minTop`.
            // `air`: the ride ends in the air, for a move that follows at once. `wallBottom`: lower edge of the wall.
            void Ride(double dx, double dy, double wallLength, bool exitJump, string onto = null, double minTop = double.NegativeInfinity,
                bool air = false, double wallBack = 0.3, double wallBottom = double.NaN)
            {
                string id = onto ?? Next(air ? "ride_air" : "ride");
                if (onto != null) { Vec3 q = g.GetNode(onto).Position; dx = q.X - cx; dy = q.Y - cy; }
                double lo = Math.Min(cy, cy + dy), hi = Math.Max(cy, cy + dy);
                Wall((onto != null ? Next("ride") : id) + "_wall", RoomBlockKind.WallRideSurface, cx - wallBack, cx + wallLength + 0.3,
                    double.IsNaN(wallBottom) ? lo - 1.0 : wallBottom, Math.Max(hi + ClearAbove, minTop), cz + 0.9, cz + 0.9 + WallThick);
                if (onto == null)
                {
                    N(id, way + (air ? " wall-run jump (airborne)" : " wall ride landing"), cx + dx, cy + dy, cz);
                    if (!air) Pad(id, RoomBlockKind.Skybridge, cx + dx, cy + dy, cz);
                }

                E(cur, id, ActionKind.WallRide, new EdgeMetadata
                {
                    WallLength = wallLength, WallNormal = new Vec3(0, 0, -1), WallRideExitJump = exitJump,
                    Note = exitJump ? "Wall ride, then the wall-run jump" : "Wall ride"
                });
                Arrive(id);
            }

            // One kick off a wall on the south side of the lane, at an angle, so the bounce carries on forward and
            // across to the north side (measured: 4.2 m/s forward, 4.2 m/s across, 8 m/s up). It ends in the air.
            void Kick(double dx, double dy, double wallFrom, double wallTo, double wallBottom, double wallTop)
            {
                string id = Next("kick_air");
                Wall(id + "_wall", RoomBlockKind.WallKickShaft, wallFrom, wallTo, wallBottom, wallTop, cz - 1.3 - WallThick, cz - 1.3);
                N(id, way + " kick (airborne)", cx + dx, cy + dy, cz);
                E(cur, id, ActionKind.WallKickAscent, new EdgeMetadata
                {
                    WallKickCount = 1, WallGapWidth = 2.2, WallNormal = new Vec3(0, 0, 1), Note = "Kick off the south wall"
                });
                Arrive(id);
            }

            // ---------------------------------------------------------------------------------------------------
            // Stages: origin X, base height Y, length L, climb H, side (-1 south, +1 north), reach of the way round
            // ---------------------------------------------------------------------------------------------------
            double[] stageX = { 0, 19.4, 37.0, 47.5, 56.2 };
            double[] stageY = { 0, 4.6, 8.6, 19.3, 23.8 };
            double[] stageL = { 19.4, 17.6, 10.5, 8.7, 14.9 };
            double[] stageH = { 4.6, 4.0, 10.7, 4.5, 2.4 };
            int[] stageSide = { -1, 1, -1, 1, -1 };
            double[] stageOut = { 13.5, 13.5, 13.5, 13.5, 13.5 };
            double[] plankAt = { 0.0, 1.5, 1.5, 1.5, 1.5 };  // where the planks meet the hub pad, from the hub anchor
            string[] hubs = { StartNodeId, "hub1", "hub2", "hub3", "hub4", GoalNodeId };
            string[] hubLabels = { "Start Pad", "Hub 1", "Hub 2", "Hub 3", "Hub 4", "Summit" };

            for (int k = 0; k <= 5; k++)
            {
                double hx = k < 5 ? stageX[k] : stageX[4] + stageL[4];
                double hy = k < 5 ? stageY[k] : stageY[4] + stageH[4];
                N(hubs[k], hubLabels[k], hx, hy, 0);
                // Hub pads run forward from the anchor, so they never hang over the move that lands on them from below.
                // The start pad lies behind its anchor instead: room for the run-up, and a real gap under the first slide jump.
                if (k == 0) Box("Pad_" + hubs[k], RoomBlockKind.Floor, hx - 3.8, hx + 2.2, hy - PadThick, hy, -2.5, 2.5);
                else if (k == 2)
                {
                    // The pad the slide jump of stage 2 lands on. Its first 0.8 m is a thin shelf, and from the lip a
                    // plate slopes 45 degrees down and back to the pad under it (a chin). A character that falls short
                    // meets no upright face at all: nothing to grab, and nothing the controller takes for a wall
                    // (it wants a face within 20 degrees of upright), so no wall kick back up either.
                    {
                        const double chinLength = 1.2, chinThick = 0.1, c = 0.70710678;
                        double lip = hx - 0.3;
                        Box("Pad_" + hubs[k] + "_shelf", RoomBlockKind.Floor, lip, hx + 0.5, hy - 2 * chinThick * c, hy, -2.5, 2.5);
                        // Upper corner of the plate's top face on the lip; the plate runs along (c, -c) from there.
                        blocks.Add(new RoomBlock("Pad_" + hubs[k] + "_chin", RoomBlockKind.WallCap,
                            new Vec3(lip + (chinLength - chinThick) * 0.5 * c, hy - (chinLength + chinThick) * 0.5 * c, 0),
                            new Vec3(5.0, chinThick, chinLength), 45.0, 90.0));
                    }
                    Box("Pad_" + hubs[k], RoomBlockKind.Floor, hx + 0.5, hx + 4.4, hy - PadThick, hy, -2.5, 2.5);
                }
                else if (k < 5) Pad("Pad_" + hubs[k], RoomBlockKind.Floor, hx, hy, 0, 5.0, 5.0);
            }

            // Summit: a wide pad and the spire that is visible from the start.
            double sx = stageX[4] + stageL[4], sy = stageY[4] + stageH[4];
            Box("Pad_Summit", RoomBlockKind.GoalPad, sx - 0.6, sx + 8.5, sy - PadThick, sy, -2.5, 2.5);
            // 30 m tall with a crown 9 m wide: from the start pad the walls and caps of stage 1 fill the view up to
            // 36 degrees above the horizon, and the crown stands above that.
            Box("Landmark_Spire", RoomBlockKind.Landmark, sx + 3.0, sx + 6.0, sy, sy + 30.0, -1.5, 1.5);
            Box("Landmark_Crown", RoomBlockKind.Landmark, sx + 1.0, sx + 8.0, sy + 27.0, sy + 30.0, -4.5, 4.5);

            // Every hub after the start has a second anchor 1.5 m further on: the planks of the ways round meet the
            // hub pad there. The move that arrives at a hub ends on walls that stand on the pad (the wall of a wall
            // ride, the chimney of a shaft); beside the second anchor the pad is clear. Nothing arrives at the
            // start pad, so its planks meet it at the start anchor itself.
            string[] mids = new string[5];
            mids[0] = hubs[0];
            for (int k = 1; k < 5; k++)
            {
                mids[k] = hubs[k] + "_mid";
                N(mids[k], hubLabels[k] + " (planks)", stageX[k] + plankAt[k], stageY[k], 0);
                Flat(hubs[k], mids[k]);
            }

            // ---------------------------------------------------------------------------------------------------
            // The way round of a stage: a plank from the hub out to the side, a climb at its far end, a lane at the
            // level of the next hub, and a plank back in. The lane lies stageOut away from the course line, so
            // nothing of the gate way can be reached from it.
            // ---------------------------------------------------------------------------------------------------
            double OutX(int stage) => stageX[stage] + plankAt[stage];
            double InX(int stage) => stageX[stage] + stageL[stage] + (stage < 4 ? plankAt[stage + 1] : 0.0);

            // Walks (or slides) on to a new anchor on the floor that is already there.
            void Go(string tag, double x, double y, double z)
            {
                string id = Next(tag);
                N(id, way + " " + tag, x, y, z);
                Flat(cur, id);
                Arrive(id);
            }

            void GoOnto(string targetId) { Flat(cur, targetId); Arrive(targetId); }

            // Walks up a ramp to a new anchor; the ramp itself is built from the Walk edge (AddWalkways).
            void RampTo(string tag, double x, double y, double z)
            {
                string id = Next(tag);
                N(id, way + " " + tag, x, y, z);
                E(cur, id, ActionKind.Walk);
                Arrive(id);
            }

            // Plank from the hub out to the far point of the stage. `cutAhead` > 0: leave an anchor that far before
            // the far end, for the jump that cuts the corner onto a ramp. Returns that anchor (or null).
            string PlankOut(int stage, double cutAhead = 0.0)
            {
                int s = stageSide[stage];
                double x = OutX(stage), y = stageY[stage], w = stageOut[stage];
                Begin($"s{stage + 1}_l1", mids[stage]);
                Box($"Plank_s{stage + 1}_out", RoomBlockKind.Floor, x - PlankHalf, x + PlankHalf, y - PlankThick, y,
                    s > 0 ? 2.5 : -(w + PlankHalf), s > 0 ? w + PlankHalf : -2.5);
                string before = null;
                if (cutAhead > 0.0) { Go("out_cut", x, y, s * (w - cutAhead)); before = cur; }
                Go("out", x, y, s * w);
                return before;
            }

            // From the cursor, standing at the level of the next hub: along the lane to the corner (if the cursor is
            // not there yet), then the plank in to the hub. `cutFrom`: an anchor `cutLength` before the corner that
            // the corner can be cut from; with a lane it is made here.
            void PlankIn(int stage, string cutFrom = null, double cutLength = CutLength)
            {
                int s = stageSide[stage];
                double xe = InX(stage), ye = stageY[stage] + stageH[stage], w = stageOut[stage];
                bool lane = xe - cx > 0.5;
                if (lane)
                {
                    Box($"Plank_s{stage + 1}_lane", RoomBlockKind.Floor, cx - PlankHalf, xe + PlankHalf, ye - PlankThick, ye,
                        s * w - PlankHalf, s * w + PlankHalf);
                    if (xe - cx > cutLength + 0.5) { Go("lane_cut", xe - cutLength, ye, s * w); cutFrom = cur; }
                    Go("corner", xe, ye, s * w);
                }

                // With a lane the corner square belongs to the lane plank; without one the plank in carries the corner anchor.
                double far = lane ? w - PlankHalf : w + PlankHalf;
                Box($"Plank_s{stage + 1}_in", RoomBlockKind.Floor, xe - PlankHalf, xe + PlankHalf, ye - PlankThick, ye,
                    s > 0 ? 2.5 : -far, s > 0 ? far : -2.5);
                if (cutFrom != null)
                {
                    Go("in_cut", xe, ye, s * (w - cutLength));
                    E(cutFrom, cur, ActionKind.Jump, new EdgeMetadata { Note = "Corner cut" });
                }

                GoOnto(stage < 4 ? mids[stage + 1] : GoalNodeId);
            }

            // Ramp along the lane, from the edge of the plank out up to the edge of the plank in. Both corners can be
            // cut with a jump between a point 2 m before the corner and a point 2 m after it.
            void RampWay(int stage)
            {
                const double cutAt = 2.0;
                int s = stageSide[stage];
                double x0 = OutX(stage) + PlankHalf, x1 = InX(stage) - PlankHalf, y = stageY[stage], h = stageH[stage], w = stageOut[stage];
                string before = PlankOut(stage, cutAhead: cutAt);
                Go("ramp_foot", x0, y, s * w);
                double f = cutAt / Math.Sqrt((x1 - x0) * (x1 - x0) + h * h);
                RampTo("ramp_low", x0 + (x1 - x0) * f, y + h * f, s * w);
                E(before, cur, ActionKind.Jump, new EdgeMetadata { Note = "Corner cut" });
                RampTo("ramp_high", x0 + (x1 - x0) * (1 - f), y + h * (1 - f), s * w);
                string high = cur;
                RampTo("ramp_head", x1, y + h, s * w);
                Go("corner", InX(stage), y + h, s * w);
                PlankIn(stage, cutFrom: high, cutLength: cutAt);
            }

            // The last step of a climb: onto the far end of the plank in (jump or ledge grab).
            void Top(int stage, ActionKind action)
            {
                string top = Next("top");
                N(top, way + " top", InX(stage), stageY[stage] + stageH[stage], stageSide[stage] * stageOut[stage]);
                E(cur, top, action);
                Arrive(top);
            }

            // ---------------------------------------------------------------------------------------------------
            // Stage 1 (gate: WallRide). Climb 4.6 m.
            // ---------------------------------------------------------------------------------------------------
            // P5, one chain without touching the floor (run with the real character): slide jump off the start pad,
            // wall ride along the north wall, wall-run jump across to the south wall, one kick back across, a second
            // wall ride along the higher north wall, down onto the hub.
            Begin("s1_l0", hubs[0]);
            Leap(6.5, 0.9, air: true);
            Ride(5.4, 1.5, 4.0, exitJump: true, minTop: 8.0, air: true);
            // There is no floor under the chain: a slide hop off the start pad would reach a pad here. The second
            // wall starts 3.6 m up, above anything a kick off the south wall reaches without the first wall ride.
            Kick(1.7, 1.8, wallFrom: 11.0, wallTo: 14.0, wallBottom: 0.5, wallTop: 8.0);
            Ride(0, 0, stageX[1] + 0.4 - cx - 0.3, exitJump: false, onto: hubs[1], wallBack: 1.6, wallBottom: 3.6);

            // Round: plank out, four jumps of 1.3 m up, the lane and the plank in.
            // Two steps at once are 2.3 m up and 3.7 m apart edge to edge: out of reach of a ledge grab.
            PlankOut(0);
            for (int i = 0; i < 3; i++) Hop(2.8, stageH[0] / 4, 0, StoneSize);
            {
                string top = Next("top");
                double rise = stageH[0] / 4;
                N(top, way + " top", cx + 2.8, cy + rise, cz);
                Box("Plank_s1_top", RoomBlockKind.Floor, cx + 2.8 - PlankHalf, cx + 2.8 + PlankHalf, cy + rise - PlankThick, cy + rise, cz - PlankHalf, cz + PlankHalf);
                E(cur, top, ActionKind.Jump);
                Arrive(top);
            }

            PlankIn(0);

            // ---------------------------------------------------------------------------------------------------
            // Stage 2 (gate: SlideJump). Climb 4.0 m.
            // ---------------------------------------------------------------------------------------------------
            // P4: pound jump onto a ledge above the hub, slide jump off its far end across 10.75 m onto the next hub,
            // which is level with the ledge, with an air kick just before the landing. A slab hangs 2.5 m over the gap.
            // The jump out of a slide keeps 12 m/s for any character with Slide and would clear 11.6 m with a full
            // jump; under the slab only the hops up to 1.2 m fit. Measured with the air kick: those hops reach 10.2 m,
            // the slide jump (apex 1.02 m) 11.37 m; without the kick 7.8 m and 9.17 m.
            Begin("s2_l0", mids[1]);
            Pound(3.0 - plankAt[1], 4.0, padLength: 4.15);
            RunOn(3.55, slide: true);
            Leap(0, 0, onto: hubs[2], kick: true);
            Box("s2_l0_ceiling", RoomBlockKind.WallCap, stageX[1] + 3.8, stageX[2] + 0.9, stageY[2] + SlideJumpCeiling, stageY[2] + SlideJumpCeiling + CapThick, -2.5, 2.5);

            // Round: plank out, a ramp up the lane, plank in.
            RampWay(1);

            // ---------------------------------------------------------------------------------------------------
            // Stage 3 (gate: GroundPound). Climb 10.7 m: more than a shaft or a pound jump alone.
            // ---------------------------------------------------------------------------------------------------
            // P3: in through the doorway of the back wall, three kicks up the shaft (6.8 m: more than a pound jump
            // reaches even with the timed boost, 6.32 m), out onto the terrace, pound jump onto the hub (3.9 m).
            Begin("s3_l0", mids[2]);
            RunOn(3.3);
            Shaft(6.8, 3);
            RunOn(1.4);
            Pound(0, 0, onto: hubs[3]);

            // Round: plank out, four ledge grabs of 2.68 m (too high for a plain jump; two at once too high for
            // one grab), the last one onto the plank in.
            PlankOut(2);
            for (int i = 0; i < 3; i++) Climb((InX(2) - OutX(2)) / 4, stageH[2] / 4);
            Top(2, ActionKind.LedgeGrab);
            PlankIn(2);

            // ---------------------------------------------------------------------------------------------------
            // Stage 4 (gate: WallKick). Climb 4.5 m.
            // ---------------------------------------------------------------------------------------------------
            // P2: slide under the low door into the shaft behind it; two kicks between the door wall and the cliff
            // of the hub, and over its top. The cliff is 4.5 m: one kick off the door wall reaches 4.0 m, so the
            // second kick is needed.
            // P6: kick the cliff and backflip back over it (4.9 m at best), without the second kick.
            Begin("s4_l0", mids[3]);
            Door(after: 1.3, topY: stageY[4] + ClearAbove);
            string shaftFloor = cur;
            Shaft(0, 2, onto: hubs[4], backWall: false);
            E(shaftFloor, hubs[4], ActionKind.WallKickBackflip, new EdgeMetadata { WallNormal = new Vec3(1, 0, 0), Note = "Kick the cliff, backflip over it" });

            // Round: plank out, three jumps of 1.8 m up (two at once are 3.6 m: above ledge-grab reach), the last
            // one onto the plank in.
            PlankOut(3);
            Hop((InX(3) - OutX(3)) / 3, stageH[3] / 3, 0, StoneSize);
            Hop((InX(3) - OutX(3)) / 3, stageH[3] / 3, 0, StoneSize);
            Top(3, ActionKind.Jump);
            PlankIn(3);

            // ---------------------------------------------------------------------------------------------------
            // Stage 5 (gate: Slide). Climb 2.4 m to the summit. The only place that opens with Slide alone.
            // ---------------------------------------------------------------------------------------------------
            Begin("s5_l0", mids[4]);
            Door(after: 3.0, topY: stageY[4] + stageH[4] + ClearAbove);
            Hop(3.2, 1.2);
            JumpOnto(GoalNodeId);

            // Round: plank out, a ramp up the lane, plank in.
            RampWay(4);

            AddWalkways(g, blocks);
            return new DemoRoomBuildResult(g, p, blocks, g.GetNodeIndex(StartNodeId), g.GetNodeIndex(GoalNodeId));
        }

        /// <summary>Height of the slab over the stage 2 gap above its floor: room for the slide jump, not for a jump higher than 1.1 m.</summary>
        public const double SlideJumpCeiling = 2.5;

        /// <summary>Headroom of the low doors: under the standing height, above the slide height.</summary>
        public const double LowClearance = 0.85;

        /// <summary>Anchors that are points in the air between two moves (no pad under them).</summary>
        public static bool IsAirborne(AnchorNode node) => node.Id.EndsWith("_air", StringComparison.Ordinal);

        public const double WalkwayWidth = 2.4;
        public const double WalkwayThickness = 0.5;

        /// <summary>
        /// True when some block's top surface lies within <paramref name="tolerance"/> of the point, under it.
        /// Handles the pitched and yawed boxes that the scene builder creates with Euler(pitch, yaw, 0).
        /// </summary>
        public static bool HasFloorAt(IReadOnlyList<RoomBlock> blocks, Vec3 point, double tolerance)
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                RoomBlock b = blocks[i];
                double yaw = b.YawDegrees * Math.PI / 180.0;
                double pitch = b.PitchDegrees * Math.PI / 180.0;
                double qx = point.X - b.Center.X, qy = point.Y - b.Center.Y, qz = point.Z - b.Center.Z;
                double x1 = qx * Math.Cos(yaw) - qz * Math.Sin(yaw);
                double z1 = qx * Math.Sin(yaw) + qz * Math.Cos(yaw);
                double y2 = qy * Math.Cos(pitch) + z1 * Math.Sin(pitch);
                double z2 = -qy * Math.Sin(pitch) + z1 * Math.Cos(pitch);
                if (Math.Abs(x1) <= b.Size.X * 0.5 + 1e-6
                    && Math.Abs(z2) <= b.Size.Z * 0.5 + 1e-6
                    && Math.Abs(y2 - b.Size.Y * 0.5) <= tolerance)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A character on foot needs ground. Every Walk or Slide edge whose straight line is not already carried by
        /// the authored blocks gets a walkway from anchor to anchor: a flat bridge, or a ramp when the anchors
        /// differ in height. Jumps, climbs and rides keep their gaps.
        /// </summary>
        private static void AddWalkways(RouteMultigraph g, List<RoomBlock> blocks)
        {
            var authored = new List<RoomBlock>(blocks);
            var done = new HashSet<string>();
            foreach (RouteEdge e in g.Edges)
            {
                if (e.Action != ActionKind.Walk && e.Action != ActionKind.Slide)
                {
                    continue;
                }

                int lo = Math.Min(e.FromIndex, e.ToIndex), hi = Math.Max(e.FromIndex, e.ToIndex);
                if (!done.Add(lo + ":" + hi))
                {
                    continue;
                }

                Vec3 a = g.Nodes[lo].Position, b = g.Nodes[hi].Position;
                bool carried = true;
                for (int i = 0; i <= 40 && carried; i++)
                {
                    carried = HasFloorAt(authored, Vec3.Lerp(a, b, i / 40.0), 0.25);
                }

                if (carried)
                {
                    continue;
                }

                double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
                double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                double pitch = -Math.Asin(dy / length);
                double yaw = Math.Atan2(dx, dz);
                // Local up of a box rotated by Euler(pitch, yaw, 0); the top face passes through both anchors.
                double ux = Math.Sin(pitch) * Math.Sin(yaw), uy = Math.Cos(pitch), uz = Math.Sin(pitch) * Math.Cos(yaw);
                double half = WalkwayThickness * 0.5;
                var center = new Vec3((a.X + b.X) * 0.5 - ux * half, (a.Y + b.Y) * 0.5 - uy * half, (a.Z + b.Z) * 0.5 - uz * half);
                bool sloped = Math.Abs(dy) > 0.05;
                blocks.Add(new RoomBlock(
                    (sloped ? "Ramp_" : "Walkway_") + g.Nodes[lo].Id + "_to_" + g.Nodes[hi].Id,
                    sloped ? RoomBlockKind.Ramp : RoomBlockKind.Floor,
                    center,
                    new Vec3(WalkwayWidth, WalkwayThickness, length + 1.0),
                    pitch * 180.0 / Math.PI,
                    yaw * 180.0 / Math.PI));
            }
        }

        /// <summary>
        /// Samples a physically matched 3D trajectory along an edge for visual replay (t in [0, 1]).
        /// </summary>
        public static Vec3 SampleEdgeTrajectory(AnchorNode from, AnchorNode to, RouteEdge edge, MovementParameters p, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            Vec3 a = from.Position;
            Vec3 b = to.Position;
            Vec3 linear = Vec3.Lerp(a, b, t);

            switch (edge.Action)
            {
                case ActionKind.Walk:
                    return linear;

                case ActionKind.Slide:
                    return linear;

                case ActionKind.Jump:
                {
                    double arc = 4.0 * t * (1.0 - t) * Math.Max(1.0, p.JumpHeight * 0.65);
                    return new Vec3(linear.X, linear.Y + arc, linear.Z);
                }

                case ActionKind.LedgeGrab:
                {
                    // Up the face of the ledge first, over its edge afterwards: the path never cuts through the ledge.
                    const double up = 0.7;
                    if (t < up)
                    {
                        double r = t / up;
                        return new Vec3(a.X + (b.X - a.X) * 0.15 * r, a.Y + (b.Y - a.Y + 0.2) * r, a.Z + (b.Z - a.Z) * 0.15 * r);
                    }

                    double f = 0.15 + 0.85 * (t - up) / (1.0 - up);
                    return new Vec3(a.X + (b.X - a.X) * f, b.Y + 0.2 * (1.0 - (t - up) / (1.0 - up)), a.Z + (b.Z - a.Z) * f);
                }

                case ActionKind.Drop:
                {
                    // Parabolic fall curve: stay near top height then accelerate downward.
                    double y = a.Y + (b.Y - a.Y) * (t * t);
                    return new Vec3(linear.X, y, linear.Z);
                }

                case ActionKind.WallRide:
                {
                    // Follow WallRun VerticalSpeedCurve rise-then-drift + hug the wall side slightly.
                    double tRide = edge.DurationSeconds * t;
                    double dyCurve = MovementPhysics.IntegrateWallRideVertical(p, tRide);
                    double dyEnd = MovementPhysics.IntegrateWallRideVertical(p, edge.DurationSeconds);
                    double yBlend = a.Y + dyCurve + t * ((b.Y - a.Y) - dyEnd);
                    double hug = Math.Sin(Math.PI * t) * 0.45;
                    Vec3 n = edge.Metadata.WallNormal;
                    return new Vec3(linear.X - n.X * hug, yBlend, linear.Z - n.Z * hug);
                }

                case ActionKind.WallKickAscent:
                {
                    // Bounces between the two walls, which stand on either side of the way forward, while rising.
                    // The climb is finished at 80% of the move and the last 30% of the way forward comes after it,
                    // so the path steps out of the chimney over the edge of the exit instead of through it.
                    int kicks = Math.Max(1, edge.Metadata.WallKickCount);
                    const double climb = 0.8;
                    double rise = Math.Min(1.0, t / climb);
                    // Between a back wall and a cliff (the wall normal lies along the way) nothing of the way forward
                    // is covered during the climb; between side walls 70% of it is.
                    Vec3 wall = edge.Metadata.WallNormal;
                    double span = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                    double along = span > 1e-6 ? Math.Abs(wall.X * (b.X - a.X) + wall.Z * (b.Z - a.Z)) / span : 0.0;
                    double early = 0.7 * (1.0 - Math.Min(1.0, along));
                    double forward = t < climb ? early * t / climb : early + (1.0 - early) * (t - climb) / (1.0 - climb);
                    double sway = t < climb ? Math.Sin(rise * Math.PI * (kicks + 1)) * (edge.Metadata.WallGapWidth * 0.5 - 0.35) : 0.0;
                    double hx = b.X - a.X, hz = b.Z - a.Z, hl = Math.Sqrt(hx * hx + hz * hz);
                    double sideX = hl > 1e-6 ? -hz / hl : 0.0, sideZ = hl > 1e-6 ? hx / hl : 1.0;
                    Vec3 wn = edge.Metadata.WallNormal;
                    if (Math.Abs(wn.X) + Math.Abs(wn.Z) > 1e-6) { sideX = wn.X; sideZ = wn.Z; }
                    double hop = t < climb ? 0.0 : 0.25 * Math.Sin(Math.PI * (t - climb) / (1.0 - climb));
                    return new Vec3(a.X + hx * forward + sideX * sway, a.Y + (b.Y - a.Y) * rise + hop, a.Z + hz * forward + sideZ * sway);
                }

                case ActionKind.WallKickBackflip:
                {
                    // Up beside the cliff, out from it after the kick, back over its edge in the backflip.
                    double hx = b.X - a.X, hz = b.Z - a.Z;
                    if (t < 0.3) return new Vec3(a.X + hx * 0.45 * (t / 0.3), a.Y + p.JumpHeight * (t / 0.3), a.Z + hz * 0.45 * (t / 0.3));
                    if (t < 0.6)
                    {
                        double r = (t - 0.3) / 0.3;
                        return new Vec3(a.X + hx * (0.45 - 0.55 * r), a.Y + p.JumpHeight + (b.Y - a.Y - p.JumpHeight - 0.6) * r, a.Z + hz * (0.45 - 0.55 * r));
                    }

                    double u = (t - 0.6) / 0.4;
                    return new Vec3(a.X + hx * (-0.1 + 1.1 * u), b.Y - 0.6 + 0.9 * Math.Sin(Math.PI * 0.5 * Math.Min(1.0, u * 1.6)) - 0.3 * Math.Max(0.0, u * 1.6 - 1.0) / 0.6,
                        a.Z + hz * (-0.1 + 1.1 * u));
                }

                case ActionKind.AirBackflip:
                {
                    // Two-stage vertical boost (initial jump + mid-air backflip kick).
                    double boost = t < 0.45
                        ? Math.Sin((t / 0.45) * Math.PI * 0.5) * 0.6
                        : 0.6 + Math.Sin(((t - 0.45) / 0.55) * Math.PI) * 0.85;
                    return new Vec3(linear.X, linear.Y + boost * (1.0 - t * 0.5), linear.Z);
                }

                case ActionKind.SlideJump:
                {
                    // Low, fast long-jump arc matching SlideJump (4 m/s vertical, 0.8g override).
                    double arc = 4.0 * t * (1.0 - t) * 1.15;
                    return new Vec3(linear.X, linear.Y + arc, linear.Z);
                }

                case ActionKind.PoundJump:
                {
                    // On the spot: jump to the apex, hang, pound down. Then the high jump carries across to the target.
                    double tJump = p.JumpApexTime, tHang = p.GroundPoundHangDuration, tFall = p.JumpHeight / p.GroundPoundFallSpeed;
                    double pre = tJump + tHang + tFall;
                    double s = t * edge.DurationSeconds;
                    if (s < tJump)
                    {
                        double r = 1.0 - s / tJump;
                        return new Vec3(a.X, a.Y + p.JumpHeight * (1.0 - r * r), a.Z);
                    }

                    if (s < tJump + tHang) return new Vec3(a.X, a.Y + p.JumpHeight, a.Z);
                    if (s < pre) return new Vec3(a.X, a.Y + p.JumpHeight * (1.0 - (s - tJump - tHang) / tFall), a.Z);
                    double u = s - pre;
                    double f = u / Math.Max(1e-6, edge.DurationSeconds - pre);
                    double y = a.Y + p.GroundPoundBounceVerticalSpeed * u - 0.5 * p.PseudoregaliaGravity * u * u;
                    return new Vec3(a.X + (b.X - a.X) * f, Math.Max(y, f >= 1.0 ? b.Y : double.NegativeInfinity), a.Z + (b.Z - a.Z) * f);
                }

                default:
                    return linear;
            }
        }
    }
}
