using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace OhMyGame.Prototype.RouteGraph
{
    public readonly struct HermiteKeyframe
    {
        public readonly double Time;
        public readonly double Value;
        public readonly double InTangent;
        public readonly double OutTangent;

        public HermiteKeyframe(double time, double value, double inTangent, double outTangent)
        {
            Time = time;
            Value = value;
            InTangent = inTangent;
            OutTangent = outTangent;
        }
    }

    /// <summary>
    /// Pure C# 9 cubic Hermite curve matching Unity AnimationCurve with ClampForever wrap mode.
    /// </summary>
    public sealed class HermiteCurve
    {
        private readonly HermiteKeyframe[] _keys;

        public HermiteCurve(HermiteKeyframe[] keys)
        {
            if (keys == null || keys.Length == 0)
            {
                throw new ArgumentException("HermiteCurve requires at least one keyframe.", nameof(keys));
            }

            _keys = keys;
        }

        public double Evaluate(double time)
        {
            if (_keys.Length == 1 || time <= _keys[0].Time)
            {
                return _keys[0].Value;
            }

            int last = _keys.Length - 1;
            if (time >= _keys[last].Time)
            {
                return _keys[last].Value;
            }

            for (int i = 0; i < last; i++)
            {
                HermiteKeyframe k0 = _keys[i];
                HermiteKeyframe k1 = _keys[i + 1];
                if (time >= k0.Time && time <= k1.Time)
                {
                    double dt = k1.Time - k0.Time;
                    if (dt <= 1e-12)
                    {
                        return k1.Value;
                    }

                    double u = (time - k0.Time) / dt;
                    double u2 = u * u;
                    double u3 = u2 * u;

                    double h00 = 2.0 * u3 - 3.0 * u2 + 1.0;
                    double h10 = u3 - 2.0 * u2 + u;
                    double h01 = -2.0 * u3 + 3.0 * u2;
                    double h11 = u3 - u2;

                    return h00 * k0.Value
                        + h10 * dt * k0.OutTangent
                        + h01 * k1.Value
                        + h11 * dt * k1.InTangent;
                }
            }

            return _keys[last].Value;
        }

        public double Integrate(double tStart, double tEnd, int steps = 200)
        {
            if (tEnd <= tStart)
            {
                return 0.0;
            }

            int n = Math.Max(4, steps);
            if ((n & 1) == 1)
            {
                n++;
            }

            double h = (tEnd - tStart) / n;
            double sum = Evaluate(tStart) + Evaluate(tEnd);
            for (int i = 1; i < n; i++)
            {
                double x = tStart + i * h;
                sum += ((i & 1) == 1 ? 4.0 : 2.0) * Evaluate(x);
            }

            return sum * h / 3.0;
        }
    }

    /// <summary>
    /// Movement constants sourced directly from PlayerMovement.PseudoregaliaBaseline.xml
    /// and PlatformerPlayerController.cs.
    /// </summary>
    public sealed class MovementParameters
    {
        public double UnityGravity { get; set; } = 9.81;
        public double WalkSpeed { get; set; } = 5.5;

        public double JumpHeight { get; set; } = 2.06422;
        public double JumpApexTime { get; set; } = 0.458716;
        public double JumpFallTime { get; set; } = 0.458716;

        public double LedgeClimbDuration { get; set; } = 0.34;
        /// <summary>
        /// How far above the feet at the jump apex a ledge top can be and still be grabbed. The game accepts a ledge
        /// top up to 0.8 m above the controller centre (PlatformerPlayerController.TraversalMetrics.cs,
        /// MaximumLedgeHeightFromCenter) and the centre is 0.65 m above the feet, so 1.45 m.
        /// </summary>
        public double LedgeExtraReachHeight { get; set; } = 1.45;

        public double SlideDuration { get; set; } = 0.6;
        public double SlideHeight { get; set; } = 0.4;
        public double StandingClearanceHeight { get; set; } = 1.6;
        public HermiteCurve SlideSpeedCurve { get; set; }

        public double SlideJumpHorizontalSpeed { get; set; } = 11.0;
        public double SlideJumpVerticalSpeed { get; set; } = 4.0;
        public double SlideJumpGravityScale { get; set; } = 0.8;
        public double SlideJumpOverrideDuration { get; set; } = 0.5;

        public int AirKickLimit { get; set; } = 3;
        public double WallKickVerticalSpeed { get; set; } = 9.0;
        public double WallKickAwaySpeed { get; set; } = 4.5;
        public double WallKickHitStopDuration { get; set; } = 0.1;
        public double WallKickBounceDelay { get; set; } = 0.04;

        public double GroundPoundHangDuration { get; set; } = 0.3;
        public double GroundPoundFallSpeed { get; set; } = 20.0;
        public double GroundPoundBounceVerticalSpeed { get; set; } = 12.75;

        public double AirBackflipHorizontalSpeed { get; set; } = 3.0;
        public double AirBackflipVerticalSpeed { get; set; } = 7.0;

        public double WallRunMaxDuration { get; set; } = 4.0;
        public int WallRunClingLimit { get; set; } = 5;
        public double WallRunEntryHorizontalSpeed { get; set; } = 10.0;
        public double WallRunEntryVerticalSpeed { get; set; } = 2.0;
        public double WallRunJumpHorizontalSpeed { get; set; } = 8.0;
        public double WallRunJumpVerticalSpeed { get; set; } = 7.0;
        public HermiteCurve WallRunForwardSpeedCurve { get; set; }
        public HermiteCurve WallRunVerticalSpeedCurve { get; set; }

        public double PseudoregaliaGravity => 2.0 * JumpHeight / (JumpApexTime * JumpApexTime);
        public double StandardJumpLaunchSpeed => PseudoregaliaGravity * JumpApexTime;

        public static MovementParameters CreateBaselineDefaults()
        {
            return new MovementParameters
            {
                SlideSpeedCurve = new HermiteCurve(new[]
                {
                    new HermiteKeyframe(0.0, 6.0, 46.840019, 46.840019),
                    new HermiteKeyframe(0.2, 12.0, -1.308092, -1.308092),
                    new HermiteKeyframe(0.7, 5.0, 0.0, 0.0)
                }),
                WallRunForwardSpeedCurve = new HermiteCurve(new[]
                {
                    new HermiteKeyframe(0.0, 6.0, 0.0, 0.0),
                    new HermiteKeyframe(0.15, 10.0, -0.571429, -0.571429),
                    new HermiteKeyframe(1.75, 5.0, -2.978723, -2.978723),
                    new HermiteKeyframe(2.5, 3.0, -3.083811, -3.083811),
                    new HermiteKeyframe(4.0, 1.0, 0.0, 0.0)
                }),
                WallRunVerticalSpeedCurve = new HermiteCurve(new[]
                {
                    new HermiteKeyframe(0.0, 0.5, 2.344981, 2.344981),
                    new HermiteKeyframe(0.15, 1.0, 0.0, 0.0),
                    new HermiteKeyframe(0.5, 0.5, -2.413793, -2.413793),
                    new HermiteKeyframe(1.6, -2.5, -3.0, -3.0),
                    new HermiteKeyframe(4.0, -10.0, 0.0, 0.0)
                })
            };
        }

        public static MovementParameters LoadFromXml(string xmlPath)
        {
            if (string.IsNullOrWhiteSpace(xmlPath) || !File.Exists(xmlPath))
            {
                throw new FileNotFoundException("PlayerMovement XML file not found.", xmlPath);
            }

            XDocument doc = XDocument.Load(xmlPath);
            XElement def = doc.Root?.Element("PlayerMovementDefinition");
            if (def == null)
            {
                throw new InvalidDataException("Missing PlayerMovementDefinition element in XML.");
            }

            var p = CreateBaselineDefaults();

            XElement ground = def.Element("GroundMovement");
            if (ground != null)
            {
                p.WalkSpeed = ReadDouble(ground, "WalkSpeed", p.WalkSpeed);
            }

            XElement jump = def.Element("JumpProfile");
            if (jump != null)
            {
                p.JumpHeight = ReadDouble(jump, "Height", p.JumpHeight);
                p.JumpApexTime = ReadDouble(jump, "ApexTime", p.JumpApexTime);
                p.JumpFallTime = ReadDouble(jump, "FallTime", p.JumpFallTime);
            }

            XElement ledge = def.Element("Ledge");
            if (ledge != null)
            {
                p.LedgeClimbDuration = ReadDouble(ledge, "ClimbDuration", p.LedgeClimbDuration);
            }

            XElement slide = def.Element("Slide");
            if (slide != null)
            {
                p.SlideDuration = ReadDouble(slide, "Duration", p.SlideDuration);
                p.SlideHeight = ReadDouble(slide, "Height", p.SlideHeight);
                p.SlideJumpHorizontalSpeed = ReadDouble(slide, "JumpHorizontalSpeed", p.SlideJumpHorizontalSpeed);
                p.SlideJumpVerticalSpeed = ReadDouble(slide, "JumpVerticalSpeed", p.SlideJumpVerticalSpeed);
                p.SlideJumpGravityScale = ReadDouble(slide, "JumpGravityScale", p.SlideJumpGravityScale);
                p.SlideJumpOverrideDuration = ReadDouble(slide, "JumpPhysicsOverrideDuration", p.SlideJumpOverrideDuration);
                HermiteCurve slideCurve = ReadCurve(slide.Element("SpeedCurve"));
                if (slideCurve != null)
                {
                    p.SlideSpeedCurve = slideCurve;
                }
            }

            XElement airKick = def.Element("AirKick");
            if (airKick != null)
            {
                p.AirKickLimit = (int)Math.Round(ReadDouble(airKick, "Limit", p.AirKickLimit));
                p.WallKickHitStopDuration = ReadDouble(airKick, "WallHitStopDuration", p.WallKickHitStopDuration);
                p.WallKickBounceDelay = ReadDouble(airKick, "WallBounceDelay", p.WallKickBounceDelay);
            }

            XElement wallSlideJump = def.Element("WallSlideAndJump");
            if (wallSlideJump != null)
            {
                p.WallKickAwaySpeed = ReadDouble(wallSlideJump, "PerfectJumpAwaySpeed", p.WallKickAwaySpeed);
                p.WallKickVerticalSpeed = ReadDouble(wallSlideJump, "PerfectJumpVerticalSpeed", p.WallKickVerticalSpeed);
            }

            XElement groundPound = def.Element("GroundPound");
            if (groundPound != null)
            {
                p.GroundPoundHangDuration = ReadDouble(groundPound, "HangDuration", p.GroundPoundHangDuration);
                p.GroundPoundFallSpeed = ReadDouble(groundPound, "FallSpeed", p.GroundPoundFallSpeed);
                p.GroundPoundBounceVerticalSpeed = ReadDouble(groundPound, "BounceVerticalSpeed", p.GroundPoundBounceVerticalSpeed);
            }

            XElement backflip = def.Element("Backflip");
            if (backflip != null)
            {
                p.AirBackflipHorizontalSpeed = ReadDouble(backflip, "AirBrakingHorizontalSpeed", p.AirBackflipHorizontalSpeed);
                p.AirBackflipVerticalSpeed = ReadDouble(backflip, "AirBrakingVerticalSpeed", p.AirBackflipVerticalSpeed);
            }

            XElement wallRun = def.Element("WallRun");
            if (wallRun != null)
            {
                p.WallRunMaxDuration = ReadDouble(wallRun, "MaximumDuration", p.WallRunMaxDuration);
                p.WallRunClingLimit = (int)Math.Round(ReadDouble(wallRun, "ClingLimit", p.WallRunClingLimit));
                p.WallRunEntryHorizontalSpeed = ReadDouble(wallRun, "EntryHorizontalSpeed", p.WallRunEntryHorizontalSpeed);
                p.WallRunEntryVerticalSpeed = ReadDouble(wallRun, "EntryVerticalSpeed", p.WallRunEntryVerticalSpeed);
                p.WallRunJumpHorizontalSpeed = ReadDouble(wallRun, "JumpHorizontalSpeed", p.WallRunJumpHorizontalSpeed);
                p.WallRunJumpVerticalSpeed = ReadDouble(wallRun, "JumpVerticalSpeed", p.WallRunJumpVerticalSpeed);
                HermiteCurve fwd = ReadCurve(wallRun.Element("ForwardSpeedCurve"));
                if (fwd != null)
                {
                    p.WallRunForwardSpeedCurve = fwd;
                }

                HermiteCurve vert = ReadCurve(wallRun.Element("VerticalSpeedCurve"));
                if (vert != null)
                {
                    p.WallRunVerticalSpeedCurve = vert;
                }
            }

            return p;
        }

        private static double ReadDouble(XElement el, string attrName, double fallback)
        {
            XAttribute attr = el.Attribute(attrName);
            if (attr == null)
            {
                return fallback;
            }

            return double.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v
                : fallback;
        }

        private static HermiteCurve ReadCurve(XElement curveElement)
        {
            if (curveElement == null)
            {
                return null;
            }

            var keys = new List<HermiteKeyframe>();
            foreach (XElement keyEl in curveElement.Elements("Key"))
            {
                double t = ReadDouble(keyEl, "Time", 0.0);
                double val = ReadDouble(keyEl, "Value", 0.0);
                double inTan = ReadDouble(keyEl, "InTangent", 0.0);
                double outTan = ReadDouble(keyEl, "OutTangent", 0.0);
                keys.Add(new HermiteKeyframe(t, val, inTan, outTan));
            }

            return keys.Count > 0 ? new HermiteCurve(keys.ToArray()) : null;
        }
    }

    public readonly struct EdgePhysicsCheck
    {
        public readonly bool IsReachable;
        public readonly double DurationSeconds;
        public readonly string Diagnostic;

        public EdgePhysicsCheck(bool isReachable, double durationSeconds, string diagnostic)
        {
            IsReachable = isReachable;
            DurationSeconds = durationSeconds;
            Diagnostic = diagnostic ?? string.Empty;
        }
    }

    /// <summary>
    /// Computes physically grounded edge durations and validates reachability from XML parameters.
    /// </summary>
    public static class MovementPhysics
    {
        public static AbilityMask GetRequiredAbilities(ActionKind action)
        {
            switch (action)
            {
                case ActionKind.Walk:
                case ActionKind.Jump:
                case ActionKind.LedgeGrab:
                case ActionKind.Drop:
                    return AbilityMask.None;
                case ActionKind.WallRide:
                    return AbilityMask.WallRide;
                case ActionKind.Slide:
                    return AbilityMask.Slide;
                case ActionKind.WallKickAscent:
                    return AbilityMask.WallKick;
                case ActionKind.AirBackflip:
                    return AbilityMask.AirBackflip;
                case ActionKind.SlideJump:
                    return AbilityMask.SlideJump;
                case ActionKind.PoundJump:
                    return AbilityMask.GroundPound;
                case ActionKind.WallKickBackflip:
                    return AbilityMask.WallKick | AbilityMask.AirBackflip;
                case ActionKind.SlideHop:
                    return AbilityMask.Slide;
                case ActionKind.SlideJumpRun:
                    return AbilityMask.SlideJump;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        /// <summary>
        /// Flight time an air kick adds to a jump when it is used about 0.2 m above the landing: the kick sets the
        /// vertical speed to +1.5 m/s and the horizontal speed stays. Measured on the real character: a slide jump
        /// goes from 9.17 m to 11.37 m, a 6-frame hop out of a slide from 7.78 m to 10.18 m. One air kick per jump.
        /// </summary>
        public const double AirKickStallSeconds = 0.20;

        /// <summary>Abilities that replace an action when owned, so that it is no longer available.</summary>
        public static AbilityMask GetExcludedAbilities(ActionKind action)
            => action == ActionKind.SlideHop ? AbilityMask.SlideJump : AbilityMask.None;

        public static EdgePhysicsCheck ComputeAndValidate(
            Vec3 from,
            Vec3 to,
            ActionKind action,
            MovementParameters p,
            EdgeMetadata meta = null)
        {
            meta = meta ?? new EdgeMetadata();
            double horiz = Vec3.HorizontalDistance(from, to);
            double dy = to.Y - from.Y;
            double dist3D = Vec3.Distance(from, to);

            if (dist3D < 1e-4)
            {
                return new EdgePhysicsCheck(false, 0.0, "Zero-length edge.");
            }

            switch (action)
            {
                case ActionKind.Walk:
                    return ValidateWalk(horiz, dy, dist3D, p, meta);
                case ActionKind.Jump:
                    return ValidateJump(horiz, dy, p, meta);
                case ActionKind.LedgeGrab:
                    return ValidateLedgeGrab(horiz, dy, p, meta);
                case ActionKind.Drop:
                    return ValidateDrop(horiz, dy, p);
                case ActionKind.WallRide:
                    return ValidateWallRide(horiz, dy, p, meta);
                case ActionKind.Slide:
                    return ValidateSlide(horiz, dy, p, meta);
                case ActionKind.WallKickAscent:
                    return ValidateWallKickAscent(horiz, dy, p, meta);
                case ActionKind.AirBackflip:
                    return ValidateAirBackflip(horiz, dy, p);
                case ActionKind.SlideJump:
                    return ValidateSlideJump(horiz, dy, p, meta);
                case ActionKind.PoundJump:
                    return ValidatePoundJump(horiz, dy, p);
                case ActionKind.WallKickBackflip:
                    return ValidateWallKickBackflip(horiz, dy, p);
                case ActionKind.SlideHop:
                    return ValidateSlideHop(horiz, dy, p);
                case ActionKind.SlideJumpRun:
                    return ValidateSlideJumpRun(horiz, dy, p);
                default:
                    return new EdgePhysicsCheck(false, 0.0, $"Unsupported action {action}.");
            }
        }

        private static EdgePhysicsCheck ValidateWalk(double horiz, double dy, double dist3D, MovementParameters p, EdgeMetadata meta)
        {
            if (meta.ClearanceHeight < p.StandingClearanceHeight)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Clearance {meta.ClearanceHeight:F2}m < standing height {p.StandingClearanceHeight:F2}m.");
            }

            double maxSlopeTan = Math.Tan(42.0 * Math.PI / 180.0);
            if (horiz < 1e-4 || Math.Abs(dy) > horiz * maxSlopeTan + 0.35)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Slope too steep for Walk (horiz={horiz:F2}m, dy={dy:F2}m).");
            }

            double duration = dist3D / p.WalkSpeed;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        /// <summary>
        /// The jump as measured on the real character at 60 fps (2026-12-07): how long the button is held decides
        /// the height. Frames held, apex above the floor (m), time to the apex (s), time in the air over flat
        /// floor (s). The last row is the button held until the landing, which also slows the fall.
        /// </summary>
        public static readonly double[][] JumpHops =
        {
            new[] { 3.0, 0.78, 0.250, 0.600 },
            new[] { 6.0, 1.09, 0.250, 0.650 },
            new[] { 9.0, 1.37, 0.250, 0.700 },
            new[] { 12.0, 1.58, 0.250, 0.716 },
            new[] { 15.0, 1.74, 0.283, 0.733 },
            new[] { 18.0, 1.85, 0.317, 0.750 },
            new[] { 24.0, 1.95, 0.417, 0.800 },
            new[] { 0.0, 1.97, 0.450, 0.967 },
        };

        // Flat floor with Slide, measured on the real character (2026-12-07).
        public const double SlideHopSpeed = 12.0;         // a plain jump out of a slide keeps the slide's speed
        public const double SlideHopLeadSeconds = 0.18;   // sliding before the jump, up to full speed
        public const double SlideHopLeadDistance = 1.7;
        public const double SlideHopStopSeconds = 0.30;   // coming to rest after the landing, stick let go
        public const double SlideHopStopDistance = 2.1;
        public const double SlideJumpRunLeadSeconds = 0.07;
        public const double SlideJumpRunLeadDistance = 0.45;
        public const double SlideJumpRunDistance = 9.17;  // one slide jump over flat floor; it stops dead on landing
        public const double SlideJumpRunSeconds = 0.833;

        /// <summary>The hop a slide hop over `horiz` metres of flat floor is taken with: the longest that still stops in time. Null: too short.</summary>
        public static double[] ChooseSlideHop(double horiz)
        {
            double[] best = null;
            foreach (double[] hop in JumpHops)
            {
                if (SlideHopLeadDistance + SlideHopSpeed * hop[3] + SlideHopStopDistance <= horiz + 1e-6) best = hop;
            }

            return best;
        }

        private static EdgePhysicsCheck ValidateSlideHop(double horiz, double dy, MovementParameters p)
        {
            if (Math.Abs(dy) > 0.05) return new EdgePhysicsCheck(false, 0.0, "SlideHop needs flat floor.");
            double[] hop = ChooseSlideHop(horiz);
            if (hop == null) return new EdgePhysicsCheck(false, 0.0, $"SlideHop needs {SlideHopLeadDistance + SlideHopSpeed * JumpHops[0][3] + SlideHopStopDistance:F1} m of flat floor (horiz={horiz:F2}m).");
            double covered = SlideHopLeadDistance + SlideHopSpeed * hop[3] + SlideHopStopDistance;
            return new EdgePhysicsCheck(true, SlideHopLeadSeconds + hop[3] + SlideHopStopSeconds + (horiz - covered) / p.WalkSpeed, "OK");
        }

        private static EdgePhysicsCheck ValidateSlideJumpRun(double horiz, double dy, MovementParameters p)
        {
            if (Math.Abs(dy) > 0.05) return new EdgePhysicsCheck(false, 0.0, "SlideJumpRun needs flat floor.");
            double cycle = SlideJumpRunLeadDistance + SlideJumpRunDistance;
            int jumps = (int)Math.Floor((horiz + 1e-6) / cycle);
            if (jumps < 1) return new EdgePhysicsCheck(false, 0.0, $"SlideJumpRun needs {cycle:F1} m of flat floor (horiz={horiz:F2}m).");
            return new EdgePhysicsCheck(true, jumps * (SlideJumpRunLeadSeconds + SlideJumpRunSeconds) + (horiz - jumps * cycle) / p.WalkSpeed, "OK");
        }

        /// <summary>Clearance a hop keeps over the edge it lands on.</summary>
        public const double JumpClearance = 0.15;

        /// <summary>Time in the air of a hop that lands `dy` above its take-off (below its apex).</summary>
        public static double HopAirTime(double[] hop, double dy)
        {
            double apex = hop[1], toApex = hop[2], flat = hop[3];
            return toApex + (flat - toApex) * Math.Sqrt(Math.Max(0.0, 1.0 - dy / apex));
        }

        /// <summary>
        /// The lowest hop that clears the rise and stays in the air long enough to cover the distance, or null.
        /// A low step is taken with a short press: less time in the air than the full jump.
        /// </summary>
        public static double[] ChooseHop(double horiz, double dy, MovementParameters p)
        {
            foreach (double[] hop in JumpHops)
            {
                if (hop[1] < dy + JumpClearance) continue;
                if (horiz > p.WalkSpeed * HopAirTime(hop, dy) + 1e-6) continue;
                return hop;
            }

            return null;
        }

        private static EdgePhysicsCheck ValidateJump(double horiz, double dy, MovementParameters p, EdgeMetadata meta)
        {
            if (meta.ClearanceHeight < p.StandingClearanceHeight)
            {
                return new EdgePhysicsCheck(false, 0.0, "Insufficient ceiling clearance for Jump.");
            }

            double[] hop = ChooseHop(horiz, dy, p);
            if (hop == null)
            {
                double[] full = JumpHops[JumpHops.Length - 1];
                return full[1] < dy + JumpClearance
                    ? new EdgePhysicsCheck(false, 0.0, $"Jump height {dy:F2}m exceeds max {full[1] - JumpClearance:F2}m.")
                    : new EdgePhysicsCheck(false, 0.0, $"Jump horiz {horiz:F2}m exceeds max {p.WalkSpeed * HopAirTime(full, dy):F2}m.");
            }

            return new EdgePhysicsCheck(true, Math.Max(HopAirTime(hop, dy), 0.15), "OK");
        }

        /// <summary>Hang, ledge jump and landing on top, after the jump that reaches the ledge (measured).</summary>
        public const double LedgeHangAndJumpSeconds = 1.45;

        private static EdgePhysicsCheck ValidateLedgeGrab(double horiz, double dy, MovementParameters p, EdgeMetadata meta)
        {
            if (meta.ClearanceHeight < p.StandingClearanceHeight)
            {
                return new EdgePhysicsCheck(false, 0.0, "Insufficient clearance for LedgeGrab.");
            }

            double maxHeight = p.JumpHeight + p.LedgeExtraReachHeight;
            if (dy < 0.4 || dy > maxHeight + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"LedgeGrab dy={dy:F2}m out of [0.40, {maxHeight:F2}]m.");
            }

            double g = p.PseudoregaliaGravity;
            double v0 = p.StandardJumpLaunchSpeed;
            double effectiveDy = Math.Min(dy, p.JumpHeight);
            double disc = Math.Max(0.0, v0 * v0 - 2.0 * g * effectiveDy);
            double tReach = dy >= p.JumpHeight ? p.JumpApexTime : (v0 + Math.Sqrt(disc)) / g;
            // For upward ledge grabs, grab occurs near apex rather than full descent.
            double tToLedge = Math.Min(tReach, p.JumpApexTime + 0.12);
            double maxHoriz = p.WalkSpeed * (tToLedge + 0.15);
            if (horiz > maxHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"LedgeGrab horiz {horiz:F2}m exceeds max {maxHoriz:F2}m.");
            }

            // The controller has no climb: the character hangs, jumps straight up off the ledge and comes down on
            // top of it. Measured on the real character: 1.9 s for the whole grab (2026-12-07).
            double duration = tToLedge + LedgeHangAndJumpSeconds;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        private static EdgePhysicsCheck ValidateDrop(double horiz, double dy, MovementParameters p)
        {
            if (dy >= -0.15)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Drop must descend (dy={dy:F2}m).");
            }

            double g = p.PseudoregaliaGravity;
            double tFall = Math.Sqrt(2.0 * (-dy) / g);
            // Allow short step-off + air drift during drop.
            double maxHoriz = p.WalkSpeed * tFall + 1.5;
            if (horiz > maxHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Drop horiz {horiz:F2}m exceeds max {maxHoriz:F2}m.");
            }

            double duration = Math.Max(tFall, horiz / p.WalkSpeed);
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        /// <summary>
        /// Exact integration of WallRun ForwardSpeedCurve and VerticalSpeedCurve from PlayerMovement.PseudoregaliaBaseline.xml.
        /// Supports pure wall ride along a wall or wall ride + exit jump (JumpHorizontalSpeed=8, JumpVerticalSpeed=7).
        /// </summary>
        private static EdgePhysicsCheck ValidateWallRide(double horiz, double dy, MovementParameters p, EdgeMetadata meta)
        {
            if (meta.WallLength <= 0.5)
            {
                return new EdgePhysicsCheck(false, 0.0, "WallRide edge requires WallLength > 0.5m.");
            }

            double maxSingleRideHoriz = IntegrateWallRideHorizontal(p, p.WallRunMaxDuration);
            double rideHorizTarget = meta.WallRideExitJump ? Math.Min(horiz, meta.WallLength) : horiz;

            if (!meta.WallRideExitJump && horiz > meta.WallLength + 0.5)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallRide horiz {horiz:F2}m exceeds WallLength {meta.WallLength:F2}m.");
            }

            if (rideHorizTarget > maxSingleRideHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallRide distance {rideHorizTarget:F2}m exceeds 4s curve reach {maxSingleRideHoriz:F2}m.");
            }

            double tRide = SolveWallRideTimeForHorizontalDistance(p, rideHorizTarget);
            double dyRide = IntegrateWallRideVertical(p, tRide);

            if (!meta.WallRideExitJump)
            {
                // Player can drop slightly onto a lower anchor or catch a slight rise from the initial 0.5s curve bump.
                double maxAllowedY = dyRide + 0.35;
                double minAllowedY = dyRide - 1.50;
                if (dy > maxAllowedY || dy < minAllowedY)
                {
                    return new EdgePhysicsCheck(
                        false,
                        0.0,
                        $"WallRide dy={dy:F2}m outside curve range [{minAllowedY:F2}, {maxAllowedY:F2}]m at t={tRide:F3}s (dyRide={dyRide:F2}m).");
                }

                double extraDropTime = dy < dyRide - 0.05
                    ? Math.Sqrt(2.0 * (dyRide - dy) / p.PseudoregaliaGravity)
                    : 0.0;
                return new EdgePhysicsCheck(true, tRide + extraDropTime, "OK");
            }
            else
            {
                // WallRide for rideHorizTarget along wall, then WallRunJump (vH=8 m/s, vV=7 m/s, g=19.62 m/s^2).
                double remHoriz = Math.Max(0.0, horiz - rideHorizTarget);
                double remDy = dy - dyRide;
                double g = p.PseudoregaliaGravity;
                double vJump = p.WallRunJumpVerticalSpeed;
                double disc = vJump * vJump - 2.0 * g * remDy;
                if (disc < 0.0)
                {
                    double maxExitRise = (vJump * vJump) / (2.0 * g);
                    return new EdgePhysicsCheck(
                        false,
                        0.0,
                        $"WallRide+ExitJump remDy={remDy:F2}m exceeds exit jump rise {maxExitRise:F2}m.");
                }

                double tJump = (vJump + Math.Sqrt(disc)) / g;
                double maxExitHoriz = p.WallRunJumpHorizontalSpeed * tJump;
                if (remHoriz > maxExitHoriz + 1e-6)
                {
                    return new EdgePhysicsCheck(
                        false,
                        0.0,
                        $"WallRide+ExitJump remHoriz={remHoriz:F2}m exceeds exit jump reach {maxExitHoriz:F2}m.");
                }

                return new EdgePhysicsCheck(true, tRide + tJump, "OK");
            }
        }

        public static double IntegrateWallRideHorizontal(MovementParameters p, double duration)
        {
            double t = Math.Max(0.0, Math.Min(duration, p.WallRunMaxDuration));
            return p.WallRunForwardSpeedCurve.Integrate(0.0, t, 160);
        }

        public static double IntegrateWallRideVertical(MovementParameters p, double duration)
        {
            double t = Math.Max(0.0, Math.Min(duration, p.WallRunMaxDuration));
            return p.WallRunVerticalSpeedCurve.Integrate(0.0, t, 160);
        }

        public static double SolveWallRideTimeForHorizontalDistance(MovementParameters p, double targetHoriz)
        {
            if (targetHoriz <= 0.0)
            {
                return 0.0;
            }

            double lo = 0.0;
            double hi = p.WallRunMaxDuration;
            for (int iter = 0; iter < 40; iter++)
            {
                double mid = 0.5 * (lo + hi);
                double dist = IntegrateWallRideHorizontal(p, mid);
                if (dist < targetHoriz)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return 0.5 * (lo + hi);
        }

        private static EdgePhysicsCheck ValidateSlide(double horiz, double dy, MovementParameters p, EdgeMetadata meta)
        {
            if (meta.ClearanceHeight < p.SlideHeight + 0.1)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Clearance {meta.ClearanceHeight:F2}m too low even for Slide ({p.SlideHeight:F2}m).");
            }

            if (Math.Abs(dy) > 0.35 + horiz * 0.25)
            {
                return new EdgePhysicsCheck(false, 0.0, $"Slide must be near-flat (horiz={horiz:F2}m, dy={dy:F2}m).");
            }

            double singleSlideDist = p.SlideSpeedCurve.Integrate(0.0, p.SlideDuration, 120);
            if (horiz <= singleSlideDist)
            {
                double lo = 0.0;
                double hi = p.SlideDuration;
                for (int i = 0; i < 36; i++)
                {
                    double mid = 0.5 * (lo + hi);
                    if (p.SlideSpeedCurve.Integrate(0.0, mid, 80) < horiz)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                return new EdgePhysicsCheck(true, 0.5 * (lo + hi), "OK");
            }

            // For long low tunnels or long flat stretches, chain full slides with minimal re-trigger delay (0.05s).
            int fullSlides = (int)Math.Floor(horiz / singleSlideDist);
            double remainder = horiz - fullSlides * singleSlideDist;
            double totalTime = fullSlides * p.SlideDuration + Math.Max(0, fullSlides - 1) * 0.05;
            if (remainder > 1e-4)
            {
                totalTime += 0.05;
                double lo = 0.0;
                double hi = p.SlideDuration;
                for (int i = 0; i < 32; i++)
                {
                    double mid = 0.5 * (lo + hi);
                    if (p.SlideSpeedCurve.Integrate(0.0, mid, 60) < remainder)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                totalTime += 0.5 * (lo + hi);
            }

            return new EdgePhysicsCheck(true, totalTime, "OK");
        }

        private static EdgePhysicsCheck ValidateWallKickAscent(double horiz, double dy, MovementParameters p, EdgeMetadata meta)
        {
            int kicks = meta.WallKickCount > 0 ? meta.WallKickCount : 2;
            if (kicks < 1 || kicks > p.AirKickLimit)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallKickCount {kicks} outside [1, {p.AirKickLimit}].");
            }

            if (meta.WallGapWidth <= 0.5 || meta.WallGapWidth > 4.5)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallGapWidth {meta.WallGapWidth:F2}m invalid for chimney wall kicks.");
            }

            double g = p.PseudoregaliaGravity;
            double singleKickRise = (p.WallKickVerticalSpeed * p.WallKickVerticalSpeed) / (2.0 * g);
            // Initial standard jump + N wall kicks (slightly conservative 85% vertical efficiency per bounce for lateral crossing).
            double maxHeight = p.JumpHeight + kicks * singleKickRise * 0.85;
            if (dy < 1.5 || dy > maxHeight + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallKickAscent dy={dy:F2}m exceeds max {maxHeight:F2}m for {kicks} kicks.");
            }

            double tInit = p.JumpApexTime * 0.75;
            double perKickTime = p.WallKickHitStopDuration + p.WallKickBounceDelay + (meta.WallGapWidth / p.WallKickAwaySpeed);
            double tFinalMantle = p.LedgeClimbDuration;
            double duration = tInit + kicks * perKickTime + tFinalMantle + Math.Max(0.0, horiz - meta.WallGapWidth) / p.WalkSpeed;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        /// <summary>
        /// Ground pound into the high jump (PlatformerPlayerController: groundPoundHangDuration, groundPoundFallSpeed,
        /// groundPoundBounceVerticalSpeed). Sequence on the spot: standard jump to its apex, hang, fall at the pound
        /// speed, then a jump off the landing at the bounce speed. Peak = v^2 / 2g = 4.14 m with v = 12.75 m/s.
        /// The target is reached on the way down, with walking-speed air control during the bounce only.
        /// </summary>
        private static EdgePhysicsCheck ValidatePoundJump(double horiz, double dy, MovementParameters p)
        {
            double g = p.PseudoregaliaGravity;
            double v = p.GroundPoundBounceVerticalSpeed;
            double peak = (v * v) / (2.0 * g);
            if (dy > peak - 0.05)
            {
                return new EdgePhysicsCheck(false, 0.0, $"PoundJump dy={dy:F2}m exceeds bounce peak {peak:F2}m (0.05m margin).");
            }

            if (dy < 1.0)
            {
                return new EdgePhysicsCheck(false, 0.0, $"PoundJump is for climbing (dy={dy:F2}m).");
            }

            double tBounce = (v + Math.Sqrt(v * v - 2.0 * g * dy)) / g;
            double maxHoriz = p.WalkSpeed * tBounce;
            if (horiz > maxHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"PoundJump horiz={horiz:F2}m exceeds max {maxHoriz:F2}m.");
            }

            double duration = p.JumpApexTime + p.GroundPoundHangDuration + p.JumpHeight / p.GroundPoundFallSpeed + tBounce;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        /// <summary>
        /// Jump to the apex beside a cliff, kick it (bounce: WallKickVerticalSpeed up, WallKickAwaySpeed away), and
        /// after a time tau backflip (AirBackflipVerticalSpeed up, AirBackflipHorizontalSpeed back towards the
        /// cliff). The character is over the cliff again after tau * away / back seconds; tau is chosen so that it
        /// is highest at that moment. Measured on the real character: the backflip adds 1.24 m and moves 3 m/s
        /// against the facing, which after the kick points away from the cliff.
        /// </summary>
        private static EdgePhysicsCheck ValidateWallKickBackflip(double horiz, double dy, MovementParameters p)
        {
            double g = p.PseudoregaliaGravity;
            double ratio = p.WallKickAwaySpeed / p.AirBackflipHorizontalSpeed;
            double bestHeight = double.NegativeInfinity, bestTau = 0.0;
            for (double tau = 0.05; tau <= 0.6; tau += 0.005)
            {
                double back = tau * ratio;
                double height = p.JumpHeight + p.WallKickVerticalSpeed * tau - 0.5 * g * tau * tau
                    + p.AirBackflipVerticalSpeed * back - 0.5 * g * back * back;
                if (height > bestHeight) { bestHeight = height; bestTau = tau; }
            }

            if (dy > bestHeight - 0.25)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallKickBackflip dy={dy:F2}m exceeds jump+kick+backflip {bestHeight:F2}m (0.25m margin).");
            }

            if (dy < p.JumpHeight || horiz > 3.0)
            {
                return new EdgePhysicsCheck(false, 0.0, $"WallKickBackflip is a climb over a cliff beside the character (dy={dy:F2}m, horiz={horiz:F2}m).");
            }

            double duration = p.JumpApexTime + p.WallKickBounceDelay + p.WallKickHitStopDuration + bestTau + bestTau * ratio + 0.15;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        private static EdgePhysicsCheck ValidateAirBackflip(double horiz, double dy, MovementParameters p)
        {
            double g = p.PseudoregaliaGravity;
            double vFlip = p.AirBackflipVerticalSpeed;
            double flipRise = (vFlip * vFlip) / (2.0 * g);
            double maxHeight = p.JumpHeight + flipRise; // ~2.064 + 1.249 = 3.313 m

            if (dy > maxHeight + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"AirBackflip dy={dy:F2}m exceeds jump+backflip max {maxHeight:F2}m.");
            }

            double remDy = dy - p.JumpHeight;
            double disc = vFlip * vFlip - 2.0 * g * remDy;
            if (disc < 0.0)
            {
                return new EdgePhysicsCheck(false, 0.0, $"AirBackflip remDy={remDy:F2}m unreachable.");
            }

            double tFlip = (vFlip + Math.Sqrt(disc)) / g;
            double maxHoriz = p.WalkSpeed * p.JumpApexTime + p.AirBackflipHorizontalSpeed * tFlip;
            if (horiz > maxHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"AirBackflip horiz={horiz:F2}m exceeds max {maxHoriz:F2}m.");
            }

            double duration = p.JumpApexTime + tFlip;
            return new EdgePhysicsCheck(true, duration, "OK");
        }

        /// <summary>
        /// Exact two-phase SlideJump gravity from PlatformerPlayerController.cs:1900-1909:
        /// Phase 1 (0 .. 0.5s): g1 = UnityGravity * 0.8 = 7.848 m/s^2, v0 = 4.0 m/s.
        /// Phase 2 (t > 0.5s):  g2 = PseudoregaliaGravity = 19.62 m/s^2.
        /// Flat-ground flight time = 0.8262s, flat reach = 9.088 m.
        /// </summary>
        private static EdgePhysicsCheck ValidateSlideJump(double horiz, double dy, MovementParameters p, EdgeMetadata meta = null)
        {
            double g1 = p.UnityGravity * p.SlideJumpGravityScale;
            double g2 = p.PseudoregaliaGravity;
            double v0 = p.SlideJumpVerticalSpeed;
            double tOver = p.SlideJumpOverrideDuration;

            double tApex1 = v0 / g1;
            double maxHeight;
            if (tApex1 <= tOver)
            {
                maxHeight = (v0 * v0) / (2.0 * g1);
            }
            else
            {
                double yAtOver = v0 * tOver - 0.5 * g1 * tOver * tOver;
                double vAtOver = v0 - g1 * tOver;
                maxHeight = yAtOver + (vAtOver * vAtOver) / (2.0 * g2);
            }

            if (dy > maxHeight + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"SlideJump dy={dy:F2}m exceeds peak height {maxHeight:F2}m.");
            }

            double yOver = v0 * tOver - 0.5 * g1 * tOver * tOver;
            double vOver = v0 - g1 * tOver;

            double tFlight;
            if (dy >= yOver && tApex1 < tOver)
            {
                // Lands during phase 1 after apex.
                double disc1 = Math.Max(0.0, v0 * v0 - 2.0 * g1 * dy);
                tFlight = (v0 + Math.Sqrt(disc1)) / g1;
            }
            else
            {
                // Lands during phase 2: yOver + vOver * dt - 0.5 * g2 * dt^2 = dy
                double c = yOver - dy;
                double disc2 = vOver * vOver + 2.0 * g2 * c;
                if (disc2 < 0.0)
                {
                    return new EdgePhysicsCheck(false, 0.0, $"SlideJump phase-2 target dy={dy:F2}m unreachable.");
                }

                double dt2 = (vOver + Math.Sqrt(disc2)) / g2;
                tFlight = tOver + dt2;
            }

            // An air kick 0.2 m above the landing adds 0.20 s of flight at full speed (measured: 9.17 m -> 11.37 m).
            if (meta != null && meta.AirKick) tFlight += AirKickStallSeconds;
            double maxHoriz = p.SlideJumpHorizontalSpeed * tFlight;
            if (horiz > maxHoriz + 1e-6)
            {
                return new EdgePhysicsCheck(false, 0.0, $"SlideJump horiz={horiz:F2}m exceeds max {maxHoriz:F2}m (t={tFlight:F3}s).");
            }

            return new EdgePhysicsCheck(true, Math.Max(tFlight, horiz / p.SlideJumpHorizontalSpeed), "OK");
        }
    }
}
