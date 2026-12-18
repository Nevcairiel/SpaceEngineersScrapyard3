using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using VRage.Game;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Plans clusters of the example themes on the test world's planet and holds the plans
    /// to a recorded text that was checked by hand. Every plan is also looked over by
    /// <see cref="PlanChecker"/> against the planet.
    /// </summary>
    /// <remarks>
    /// The recorded text depends on the planet's heights: when a game update changes them,
    /// the plans change and the text has to be recorded again. The case also measures how
    /// far the ground a grid would meet lies from the ground the planner asks for, and
    /// writes that to the game log; those numbers are not part of the text.
    /// </remarks>
    public sealed class ClusterPlansTest : IGameTest
    {
        private const string ExpectedFile = "Expected/ClusterPlans.txt";
        private const string ActualFile = "ClusterPlans.Actual.txt";
        private const string TestMod = "ScrapyardTests";
        private const string LogPrefix = "ScrapyardTests: ";

        // A line past the end of either text: what it compares as, and what the message shows.
        private const string End = "(the end)";

        private const int SamplesPerTick = 64;
        private const int MostTicksPerJob = 200;

        // What a height may be off on a planet; see PlanChecker.Check.
        private const double HeightTolerance = 0.02;

        // How far above and below the asked surface the meshed ground is looked for, in metres.
        private const double ProbeReach = 20;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private struct Site
        {
            public readonly string Theme;
            public readonly int Seed;
            /// <summary>From the planet's centre.</summary>
            public readonly Vector3D Direction;

            public Site(string theme, int seed, double x, double y, double z)
            {
                Theme = theme;
                Seed = seed;
                Direction = new Vector3D(x, y, z);
            }
        }

        private const string Farm = "ScrapyardExample/Farm";
        private const string Works = "ScrapyardExample/Works";
        private const string Paddock = "ScrapyardExampleAddOn/Paddock";

        // Chosen from 200 places all over the planet so that every theme is planned at
        // least twice and refused once, and that every kind of placement and pieces left
        // out for several reasons occur. Most of the planet is too rough for the example's
        // buildings: of 200 places 34 took the Works, 26 the Farm and 8 the Paddock, whose
        // hangar is 40 m long. Some places are used by two themes.
        private static readonly Site[] Sites =
        {
            new Site(Farm, 110, -0.752, 0.245, -0.036),
            new Site(Farm, 15, 0.959, 0.679, 0.087),
            new Site(Farm, 24, 0.005, 0.962, -0.649),
            new Site(Farm, 13, -0.656, 0.577, -0.601),
            new Site(Works, 2, 0.251, -0.073, 0.857),
            new Site(Works, 79, -0.975, 0.52, 0.179),
            new Site(Works, 20, -0.033, -0.129, 0.443),
            new Site(Works, 42, 0.114, 0.94, -0.415),
            new Site(Paddock, 11, -0.934, 0.541, -0.384),
            new Site(Paddock, 20, -0.033, -0.129, 0.443),
            new Site(Paddock, 110, -0.752, 0.245, -0.036),
            new Site(Paddock, 13, -0.656, 0.577, -0.601),
        };

        // More ground for the measurement only: slopes between those pieces are planned on,
        // and steeper ones. From 30° on the game adds detail to the ground that the planner's
        // query does not see.
        private static readonly Vector3D[] OtherSpots =
        {
            new Vector3D(-0.62, 0.484, -0.534),
            new Vector3D(0.944, -0.493, 0.013),
            new Vector3D(0.391, -0.279, -0.955),
            new Vector3D(0.395, -0.699, -0.909),
            new Vector3D(0.819, -0.078, -0.795),
            new Vector3D(-0.127, -0.6, -0.534),
            new Vector3D(-0.703, 0.349, 0.512),
            new Vector3D(-0.258, -0.512, 0.115),
            new Vector3D(-0.046, 0.359, 0.393),
            new Vector3D(-0.327, -0.489, -0.141),
            new Vector3D(-0.007, 0.714, 0.495),
            new Vector3D(0.219, 0.041, -0.065),
        };

        private sealed class Tally
        {
            public int Count, Missed;
            public double Sum, SumOfSizes, Lowest = double.MaxValue, Highest = double.MinValue;
        }

        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private Vector3D _centre;
        private PlanJob _job;
        private int _next;
        private int _ticks;
        private int _measured;
        private readonly StringBuilder _text = new StringBuilder();
        private readonly List<ClusterPlan> _plans = new List<ClusterPlan>();
        private readonly List<string> _plansThemes = new List<string>();
        private readonly List<string> _tallyNames = new List<string>();
        private readonly Dictionary<string, Tally> _tallies = new Dictionary<string, Tally>();

        // What has been measured, so that a place two jobs share is not counted twice.
        private readonly HashSet<string> _measuredPlaces = new HashSet<string>();

        public string Name
        {
            get { return "example-clusters-planned"; }
        }

        public int TimeoutTicks
        {
            get { return 3000; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            if (_terrain == null)
            {
                _planet = FindPlanet();
                if (_planet == null)
                    return Fail(context, "no planet in the test world");
                if (ScrapyardSession.Content == null)
                    return Fail(context, "the session has no content");

                _terrain = new PlanetTerrain(_planet);
                _centre = _planet.WorldMatrix.Translation;
            }

            if (_next < Sites.Length)
            {
                context.Message = PlanOn();
                if (context.Message == null)
                    return GameTestStatus.Running;

                // What was planned up to here helps to see what went wrong.
                Write(_text.ToString());
                return GameTestStatus.Failed;
            }

            // One site a tick: meshing the ground is slow.
            if (_measured < Sites.Length + OtherSpots.Length)
            {
                if (_measured < Sites.Length)
                    Measure(_measured);
                else
                    MeasureAround(new MapFrame(_terrain, WorldOf(OtherSpots[_measured - Sites.Length])), true);
                _measured++;
                return GameTestStatus.Running;
            }

            foreach (string name in _tallyNames)
                Log("ground " + name + ": " + Describe(_tallies[name]));

            context.Message = Compare(_text.ToString());
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Works on the current job for one tick. Returns what is wrong, or null.
        private string PlanOn()
        {
            Site site = Sites[_next];
            string name = "job " + (_next + 1).ToString(Invariant) + " (" + site.Theme + ", seed " + site.Seed.ToString(Invariant) + ")";
            if (_job == null)
            {
                _job = Start(site);
                if (_job == null)
                    return name + ": the theme is not known or can't be on this planet";
                _ticks = 0;
            }

            _ticks++;
            if (_job.Step(SamplesPerTick) == PlanState.Running)
                return _ticks >= MostTicksPerJob ? name + " is still running after " + MostTicksPerJob + " ticks" : null;

            Log(name + ": " + (_job.State == PlanState.Planned ? "planned" : "rejected") + " in " + _ticks.ToString(Invariant) + (_ticks == 1 ? " tick, " : " ticks, ")
                + _job.Samples.ToString(Invariant) + " samples");
            Describe(_next + 1, site, _job, _text);

            ClusterPlan plan = _job.Plan;
            _plans.Add(_job.State == PlanState.Planned ? plan : null);
            if (_job.State == PlanState.Planned)
            {
                string wrong = PlanChecker.Check(plan, _terrain, HeightTolerance);
                if (wrong != null)
                    return name + ": " + wrong;

                // The checker takes the bound from the plan, so here it is held against the roll.
                if (plan.RadiusBound != Roll(site).RadiusBound)
                    return name + ": RadiusBound is not the one its content was rolled with";
            }

            // However a job is stepped, it gives the same plan.
            PlanJob again = Start(site);
            while (again.Step(7) == PlanState.Running)
            {
            }

            string differs = Differs(_job, again);
            if (differs != null)
                return name + ", planned again 7 samples at a time: " + differs;

            _job = null;
            _next++;
            return null;
        }

        // Null: the theme is not known or has no cluster on this planet.
        private PlanJob Start(Site site)
        {
            RolledCluster rolled = Roll(site);
            return rolled == null ? null : new PlanJob(rolled, _terrain, WorldOf(site));
        }

        // Null: the theme is not known or has no cluster on this planet.
        private RolledCluster Roll(Site site)
        {
            ContentRegistry registry = ScrapyardSession.Content;
            ThemeDef theme;
            return registry.Themes.TryGetValue(site.Theme, out theme) ? ClusterRoll.Roll(registry, theme, _terrain.Info, site.Seed) : null;
        }

        private Vector3D WorldOf(Site site)
        {
            return WorldOf(site.Direction);
        }

        private Vector3D WorldOf(Vector3D direction)
        {
            return _centre + Vector3D.Normalize(direction) * _planet.AverageRadius;
        }

        private static string Differs(PlanJob first, PlanJob second)
        {
            if (first.State != second.State)
                return "it is " + second.State + ", not " + first.State;
            if (first.State != PlanState.Planned)
                return first.Rejection == second.Rejection ? null : "it is rejected for another reason: " + second.Rejection;
            if (first.Samples != second.Samples)
                return "it took " + second.Samples.ToString(Invariant) + " samples, not " + first.Samples.ToString(Invariant);
            if (first.Plan.Pieces.Count != second.Plan.Pieces.Count || first.Plan.Dropped.Count != second.Plan.Dropped.Count)
                return "it has other pieces";

            for (int i = 0; i < first.Plan.Dropped.Count; i++)
            {
                if (first.Plan.Dropped[i].Structure != second.Plan.Dropped[i].Structure || first.Plan.Dropped[i].Reason != second.Plan.Dropped[i].Reason)
                    return "left-out piece " + i.ToString(Invariant) + " is not the same or left out for another reason";
            }

            for (int i = 0; i < first.Plan.Pieces.Count; i++)
            {
                if (first.Plan.Pieces[i].Structure != second.Plan.Pieces[i].Structure || first.Plan.Pieces[i].World != second.Plan.Pieces[i].World)
                    return "piece " + i.ToString(Invariant) + " is not the same or not at the same place";
            }

            return null;
        }

        private static void Describe(int number, Site site, PlanJob job, StringBuilder text)
        {
            text.Append("Job ").Append(number.ToString(Invariant)).Append(": ").Append(site.Theme).Append(", seed ").Append(site.Seed.ToString(Invariant))
                .Append(", towards (").Append(site.Direction.X.ToString("0.####", Invariant)).Append(", ")
                .Append(site.Direction.Y.ToString("0.####", Invariant)).Append(", ")
                .Append(site.Direction.Z.ToString("0.####", Invariant)).Append(")\n");
            if (job.State == PlanState.Rejected)
            {
                text.Append("  rejected: ").Append(job.Rejection).Append('\n');
                return;
            }

            ClusterPlan plan = job.Plan;
            text.Append("  planned: radius ").Append(Number(plan.Radius)).Append(" m of ").Append(Number(plan.RadiusBound)).Append(" m at most\n");
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                PlannedPiece piece = plan.Pieces[i];
                text.Append("  ").Append(i.ToString(Invariant)).Append(": ").Append(piece.Structure.Key).Append(", ").Append(piece.Kind.ToString())
                    .Append(piece.Parent < 0 ? "" : " of " + piece.Parent.ToString(Invariant))
                    .Append(piece.Line < 0 ? "" : ", line " + piece.Line.ToString(Invariant))
                    .Append(", at (").Append(Number(piece.Spot.X)).Append(", ").Append(Number(piece.Spot.Y)).Append(")")
                    // A plain pinned piece hangs on its parent and has no height of its own.
                    .Append(double.IsNaN(piece.Bottom) ? "" : ", bottom " + Number(piece.Bottom))
                    .Append(", heading ").Append(Degrees(piece.Heading)).Append('\n');
            }

            foreach (DroppedPiece dropped in plan.Dropped)
            {
                text.Append("  left out: ").Append(dropped.Structure.Key).Append(" of ").Append(dropped.Parent.ToString(Invariant))
                    .Append(": ").Append(dropped.Reason).Append('\n');
            }
        }

        // Looks for the meshed ground at one site: under every piece that stands on the
        // terrain, at its footprint's corners and centre, and on a square around the site.
        private void Measure(int index)
        {
            Site site = Sites[index];
            var frame = new MapFrame(_terrain, WorldOf(site));

            string place = site.Direction.ToString();
            if (_measuredPlaces.Add(place))
                MeasureAround(frame, false);

            ClusterPlan plan = _plans[index];
            if (plan == null)
                return;

            foreach (PlannedPiece piece in plan.Pieces)
            {
                if (piece.Kind == PieceKind.Pinned)
                    continue;

                // The same piece at the same spot of a place two jobs share.
                if (!_measuredPlaces.Add(place + " " + piece.Structure.Key + " " + piece.Spot.ToString() + " " + piece.Heading.ToString("R", Invariant)))
                    continue;

                Standing standing = PieceStand.At(_terrain, frame, piece.Structure, piece.Spot, piece.Heading, false);
                Tally tally = TallyOf("under " + site.Theme + "'s " + (piece.Structure.Piece.HasStatic ? "static" : "dynamic") + " pieces, " + SlopeClass(standing.Slope));
                Probe(frame.ToWorld(piece.Footprint.Centre), tally);
                for (int corner = 0; corner < 4; corner++)
                    Probe(frame.ToWorld(piece.Footprint.Corner(corner)), tally);
            }
        }

        // On a square of 30 m around a place: seven by seven points, 5 m apart.
        private void MeasureAround(MapFrame frame, bool otherSpot)
        {
            GroundFit around = GroundSamples.Under(_terrain, frame.Origin, frame.Right, frame.Forward, frame.Up,
                new Vector2D(-15, -15), new Vector2D(15, 15), false);
            Tally tally = TallyOf(otherSpot
                ? "at a spot of slope " + around.Slope.ToString("0.0", Invariant) + "°"
                : "around the sites, " + SlopeClass(around.Slope));
            for (int i = 0; i < 7; i++)
            {
                for (int j = 0; j < 7; j++)
                    Probe(frame.ToWorld(new Vector2D(-15 + 5 * i, -15 + 5 * j)), tally);
            }
        }

        // How far the meshed ground at a point is above the ground the planner is given.
        private void Probe(Vector3D point, Tally tally)
        {
            Vector3D asked = _terrain.SurfaceAt(point);
            Vector3D up = _terrain.UpAt(asked);
            var line = new LineD(asked + up * ProbeReach, asked - up * ProbeReach);
            Vector3D? met;
            if (!_planet.GetIntersectionWithLine(ref line, out met) || !met.HasValue)
            {
                tally.Missed++;
                return;
            }

            double above = Vector3D.Dot(met.Value - asked, up);
            tally.Count++;
            tally.Sum += above;
            tally.SumOfSizes += Math.Abs(above);
            tally.Lowest = Math.Min(tally.Lowest, above);
            tally.Highest = Math.Max(tally.Highest, above);
        }

        private Tally TallyOf(string name)
        {
            Tally tally;
            if (!_tallies.TryGetValue(name, out tally))
            {
                tally = new Tally();
                _tallies.Add(name, tally);
                _tallyNames.Add(name);
            }

            return tally;
        }

        private static string SlopeClass(double slope)
        {
            return slope < 5 ? "slope under 5°" : slope < 10 ? "slope 5° to 10°" : slope < 25 ? "slope 10° to 25°" : "slope over 25°";
        }

        private static string Describe(Tally tally)
        {
            if (tally.Count == 0)
                return "no point met the meshed ground, " + tally.Missed.ToString(Invariant) + " missed";

            return tally.Count.ToString(Invariant) + " points, meshed ground above the asked ground: "
                + tally.Lowest.ToString("0.000", Invariant) + " to " + tally.Highest.ToString("0.000", Invariant)
                + " m, mean " + (tally.Sum / tally.Count).ToString("0.000", Invariant)
                + " m, mean distance " + (tally.SumOfSizes / tally.Count).ToString("0.000", Invariant) + " m, "
                + tally.Missed.ToString(Invariant) + " missed";
        }

        // Returns what is wrong, or null.
        private static string Compare(string actual)
        {
            string expected = ReadExpected();
            if (expected == null)
            {
                Write(actual);
                return "the testing mod has no file " + ExpectedFile + ". The plans are in " + ActualFile + " in the mod's storage";
            }

            // Whether the file ends in a line break says nothing about the plans.
            string[] want = expected.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string[] have = actual.TrimEnd('\n').Split('\n');
            int line = RecordedText.FirstDifference(want, have, End);
            if (line < 0)
                return null;

            // The job the differing line belongs to: the last one named up to it.
            string job = "";
            for (int i = 0; i <= line && i < have.Length; i++)
            {
                if (have[i].StartsWith("Job ", StringComparison.Ordinal))
                    job = " (" + have[i] + ")";
            }

            string wanted = line < want.Length ? want[line] : End;
            string had = line < have.Length ? have[line] : End;
            Write(actual);
            return "line " + (line + 1).ToString(Invariant) + job + " is \"" + had + "\", expected \"" + wanted
                + "\". The whole text is in " + ActualFile + " in the mod's storage. If a game update changed the planet's heights,"
                + " the plans have changed with them and the text has to be recorded again";
        }

        private static void Write(string actual)
        {
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ActualFile, typeof(ClusterPlansTest)))
                writer.Write(actual);
        }

        private static string ReadExpected()
        {
            foreach (MyObjectBuilder_Checkpoint.ModItem mod in MyAPIGateway.Session.Mods)
            {
                if (mod.Name != TestMod || !MyAPIGateway.Utilities.FileExistsInModLocation(ExpectedFile, mod))
                    continue;

                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(ExpectedFile, mod))
                    return reader.ReadToEnd();
            }

            return null;
        }

        internal static MyPlanet FindPlanet()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is MyPlanet);
            foreach (IMyEntity entity in entities)
                return (MyPlanet)entity;
            return null;
        }

        private static GameTestStatus Fail(GameTestContext context, string message)
        {
            context.Message = message;
            return GameTestStatus.Failed;
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }

        // To 0.1 m: a planet's heights carry some millimetres of noise.
        private static string Number(double value)
        {
            string text = value.ToString("0.0", Invariant);
            return text == "-0.0" ? "0.0" : text;
        }

        private static string Degrees(double heading)
        {
            double degrees = heading * 180 / Math.PI % 360;
            if (degrees < 0)
                degrees += 360;
            string text = degrees.ToString("0.0", Invariant);
            return text == "360.0" ? "0.0" : text;
        }
    }
}
