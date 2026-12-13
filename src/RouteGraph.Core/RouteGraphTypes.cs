using System;
using System.Collections.Generic;

namespace OhMyGame.Prototype.RouteGraph
{
    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, double s) => new Vec3(a.X * s, a.Y * s, a.Z * s);

        public double Length() => Math.Sqrt(X * X + Y * Y + Z * Z);
        public double HorizontalLength() => Math.Sqrt(X * X + Z * Z);

        public static double Distance(Vec3 a, Vec3 b) => (b - a).Length();
        public static double HorizontalDistance(Vec3 a, Vec3 b) => (b - a).HorizontalLength();

        public static Vec3 Lerp(Vec3 a, Vec3 b, double t)
        {
            return new Vec3(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t,
                a.Z + (b.Z - a.Z) * t);
        }

        public bool Equals(Vec3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Vec3 other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                hash = (hash * 397) ^ Z.GetHashCode();
                return hash;
            }
        }

        public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
    }

    /// <summary>
    /// Unlockable traversal abilities for the RouteGraph module.
    /// Base P0 actions (Walk, Jump, LedgeGrab, Drop) require AbilityMask.None.
    /// WallRide is a base move in the game; this module treats it as the last ability to be acquired
    /// (user decision 2026-12-07) so that a wall-ride-only passage can open as the final shortcut.
    /// WallKick and AirKick are always granted together in-game and share one flag.
    /// Grapple is excluded by user decision.
    /// </summary>
    [Flags]
    public enum AbilityMask
    {
        None = 0,
        Slide = 1 << 0,
        WallKick = 1 << 1,
        AirBackflip = 1 << 2,
        SlideJump = 1 << 3,
        WallRide = 1 << 4,
        /// <summary>Ground pound and the high jump that follows it (the game's ability.ground-pound).</summary>
        GroundPound = 1 << 5
    }

    public enum ActionKind
    {
        Walk = 0,
        Jump = 1,
        LedgeGrab = 2,
        Drop = 3,
        WallRide = 4,
        Slide = 5,
        WallKickAscent = 6,
        AirBackflip = 7,
        SlideJump = 8,
        /// <summary>Jump, ground pound, then the high jump off the landing.</summary>
        PoundJump = 9,
        /// <summary>
        /// Jump at a cliff, kick it, and backflip in the air: the backflip carries the character back towards the
        /// cliff and 1.24 m higher, over its top. One wall kick and the air backflip in place of two wall kicks.
        /// </summary>
        WallKickBackflip = 10,
        /// <summary>
        /// Flat floor with Slide: slide, then a plain jump out of the slide, which keeps the slide's 12 m/s.
        /// Not available once SlideJump is owned: the jump out of a slide is then the slide jump.
        /// </summary>
        SlideHop = 11,
        /// <summary>Flat floor with SlideJump: slide jumps of 9.17 m at 11 m/s, the rest on foot.</summary>
        SlideJumpRun = 12
    }

    public sealed class AbilityProfile
    {
        public string Id { get; }
        public string DisplayName { get; }
        public AbilityMask Abilities { get; }
        public string Description { get; }

        public AbilityProfile(string id, string displayName, AbilityMask abilities, string description)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            Abilities = abilities;
            Description = description ?? string.Empty;
        }

        public static IReadOnlyList<AbilityProfile> CreateStandardProfiles()
        {
            // Acquisition order of the demo (user decision 2026-12-07). The course uses them in reverse:
            // the shortcut nearest the start needs the ability that is acquired last.
            const AbilityMask p1 = AbilityMask.Slide;
            const AbilityMask p2 = p1 | AbilityMask.WallKick;
            const AbilityMask p3 = p2 | AbilityMask.GroundPound;
            const AbilityMask p4 = p3 | AbilityMask.SlideJump;
            const AbilityMask p5 = p4 | AbilityMask.WallRide;
            const AbilityMask p6 = p5 | AbilityMask.AirBackflip;
            return new[]
            {
                new AbilityProfile("P0", "P0: Base (Walk, Jump, Ledge, Drop)", AbilityMask.None,
                    "No acquired ability: every section is crossed by its longest way round."),
                new AbilityProfile("P1", "P1: + Slide", p1,
                    "Low tunnels and fast sliding on flat ground; opens the last shortcut before the goal."),
                new AbilityProfile("P2", "P2: + WallKick / AirKick", p2,
                    "Wall-kick shafts onto high decks; opens the fourth shortcut."),
                new AbilityProfile("P3", "P3: + GroundPound / HighJump", p3,
                    "Pound, then the high jump onto 4 m decks; opens the third shortcut."),
                new AbilityProfile("P4", "P4: + SlideJump", p4,
                    "Long slide jump across 8-9 m pits; opens the second shortcut."),
                new AbilityProfile("P5", "P5: + WallRide", p5,
                    "Wall ride across the first chasm, which no jump can cross; the whole chain of shortcuts is open."),
                new AbilityProfile("P6", "P6: + AirBackflip", p6,
                    "Air backflip after a wall kick: over the cliff of a shaft without the second kick.")
            };
        }
    }

    public sealed class AnchorNode
    {
        public int Index { get; }
        public string Id { get; }
        public string Label { get; }
        public Vec3 Position { get; }

        public AnchorNode(int index, string id, string label, Vec3 position)
        {
            Index = index;
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            Position = position;
        }
    }

    public sealed class EdgeMetadata
    {
        /// <summary>Ceiling clearance height (m). Used to gate standing vs slide tunnels.</summary>
        public double ClearanceHeight { get; set; } = 3.0;

        /// <summary>Available wall length (m) for WallRide edges.</summary>
        public double WallLength { get; set; }

        /// <summary>Outward surface normal of the wall for WallRide visualization and validation.</summary>
        public Vec3 WallNormal { get; set; }

        /// <summary>Whether the WallRide ends with a WallRun jump-off impulse.</summary>
        public bool WallRideExitJump { get; set; }

        /// <summary>Number of wall kicks chained inside a WallKickAscent edge (1..3).</summary>
        public int WallKickCount { get; set; }

        /// <summary>Horizontal spacing between opposing walls in a WallKick chimney (m).</summary>
        public double WallGapWidth { get; set; }

        /// <summary>
        /// The jump is stretched by an air kick just before it would land (Jump in the air, with WallKick): the kick
        /// lifts the fall to 1.5 m/s upward and the horizontal speed is kept. The edge then needs WallKick as well.
        /// </summary>
        public bool AirKick { get; set; }

        /// <summary>Abilities that take this edge away when owned (the slide hop is replaced by the slide jump).</summary>
        public AbilityMask ExcludedAbilities { get; set; }

        /// <summary>Optional human-readable note for debugging or HUD display.</summary>
        public string Note { get; set; } = string.Empty;
    }

    public sealed class RouteEdge
    {
        public int EdgeIndex { get; }
        public string EdgeId { get; }
        public int FromIndex { get; }
        public int ToIndex { get; }
        public ActionKind Action { get; }
        public AbilityMask RequiredAbilities { get; }
        public double DurationSeconds { get; }
        public EdgeMetadata Metadata { get; }

        public RouteEdge(
            int edgeIndex,
            string edgeId,
            int fromIndex,
            int toIndex,
            ActionKind action,
            AbilityMask requiredAbilities,
            double durationSeconds,
            EdgeMetadata metadata = null)
        {
            if (durationSeconds <= 0.0 || double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Edge duration must be strictly positive.");
            }

            EdgeIndex = edgeIndex;
            EdgeId = edgeId ?? throw new ArgumentNullException(nameof(edgeId));
            FromIndex = fromIndex;
            ToIndex = toIndex;
            Action = action;
            RequiredAbilities = requiredAbilities;
            DurationSeconds = durationSeconds;
            Metadata = metadata ?? new EdgeMetadata();
        }

        public bool IsEnabledFor(AbilityMask availableAbilities)
        {
            return (availableAbilities & RequiredAbilities) == RequiredAbilities
                && (availableAbilities & Metadata.ExcludedAbilities) == AbilityMask.None;
        }
    }

    public sealed class RouteMultigraph
    {
        private readonly List<AnchorNode> _nodes = new List<AnchorNode>();
        private readonly Dictionary<string, int> _nodeById = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<RouteEdge> _edges = new List<RouteEdge>();
        private readonly List<List<RouteEdge>> _outgoing = new List<List<RouteEdge>>();

        public IReadOnlyList<AnchorNode> Nodes => _nodes;
        public IReadOnlyList<RouteEdge> Edges => _edges;
        public int NodeCount => _nodes.Count;
        public int EdgeCount => _edges.Count;

        public AnchorNode AddNode(string id, string label, Vec3 position)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Node ID cannot be empty.", nameof(id));
            }

            if (_nodeById.ContainsKey(id))
            {
                throw new InvalidOperationException($"Duplicate node ID '{id}'.");
            }

            int index = _nodes.Count;
            var node = new AnchorNode(index, id, label, position);
            _nodes.Add(node);
            _nodeById[id] = index;
            _outgoing.Add(new List<RouteEdge>());
            return node;
        }

        public int GetNodeIndex(string id)
        {
            if (!_nodeById.TryGetValue(id, out int idx))
            {
                throw new KeyNotFoundException($"Node '{id}' does not exist in graph.");
            }

            return idx;
        }

        public AnchorNode GetNode(string id) => _nodes[GetNodeIndex(id)];

        public RouteEdge AddEdge(
            string edgeId,
            string fromId,
            string toId,
            ActionKind action,
            AbilityMask requiredAbilities,
            double durationSeconds,
            EdgeMetadata metadata = null)
        {
            return AddEdge(edgeId, GetNodeIndex(fromId), GetNodeIndex(toId), action, requiredAbilities, durationSeconds, metadata);
        }

        public RouteEdge AddEdge(
            string edgeId,
            int fromIndex,
            int toIndex,
            ActionKind action,
            AbilityMask requiredAbilities,
            double durationSeconds,
            EdgeMetadata metadata = null)
        {
            if (fromIndex < 0 || fromIndex >= _nodes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(fromIndex));
            }

            if (toIndex < 0 || toIndex >= _nodes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(toIndex));
            }

            if (fromIndex == toIndex)
            {
                throw new ArgumentException("Self-loop edges are not allowed in simple-path traversal graphs.");
            }

            var edge = new RouteEdge(
                _edges.Count,
                edgeId,
                fromIndex,
                toIndex,
                action,
                requiredAbilities,
                durationSeconds,
                metadata);

            _edges.Add(edge);
            _outgoing[fromIndex].Add(edge);
            return edge;
        }

        public IReadOnlyList<RouteEdge> GetOutgoingEdges(int nodeIndex) => _outgoing[nodeIndex];

        public List<RouteEdge> GetAvailableEdges(AbilityMask abilities)
        {
            var result = new List<RouteEdge>(_edges.Count);
            for (int i = 0; i < _edges.Count; i++)
            {
                if (_edges[i].IsEnabledFor(abilities))
                {
                    result.Add(_edges[i]);
                }
            }

            return result;
        }

        public RouteMultigraph CloneWithTransformedCosts(Func<RouteEdge, double> durationTransform)
        {
            if (durationTransform == null)
            {
                throw new ArgumentNullException(nameof(durationTransform));
            }

            var clone = new RouteMultigraph();
            for (int i = 0; i < _nodes.Count; i++)
            {
                AnchorNode n = _nodes[i];
                clone.AddNode(n.Id, n.Label, n.Position);
            }

            for (int i = 0; i < _edges.Count; i++)
            {
                RouteEdge e = _edges[i];
                double newDuration = durationTransform(e);
                clone.AddEdge(e.EdgeId, e.FromIndex, e.ToIndex, e.Action, e.RequiredAbilities, newDuration, e.Metadata);
            }

            return clone;
        }
    }
}
