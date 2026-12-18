using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Plans and spawns three of the recorded example clusters through the session's
    /// runner, leaves each alone for a while and measures what its pieces did: whether the
    /// static ones stand where they were planned, how far the loose ones moved while they
    /// settled, and whether anything lost blocks. The server has no player, so the pieces
    /// are far from anyone. What was measured is written to ClusterStands.Actual.txt in
    /// the mod's storage; every grid is removed again.
    /// </summary>
    public sealed class ClustersStandTest : IGameTest, IAbandonableGameTest
    {
        private const string ActualFile = "ClusterStands.Actual.txt";
        private const string PlansFile = "Expected/ClusterPlans.txt";
        private const string TestMod = "ScrapyardTests";
        private const string LogPrefix = "ScrapyardTests: example-clusters-stand: ";

        private const int TicksBefore = 60;
        private const int SettleTicks = 900;
        private const int MostTicksToSpawn = 3000;

        // A grid is the piece's when it is first seen this near the place it was planned at.
        private const double SameGrid = 0.5;

        // The limits.
        private const double StaticMoved = 0.01, StaticTurned = 0.1;
        // Loose pieces settle: a wheelbarrow comes to lie on its legs at 11°. A piece of
        // several grids sinks into its wheels: a harvester 0.8 m here and up to 1.4 m on
        // other ground, leaning up to 10°.
        private const double LooseMoved = 1, LooseWithPartsMoved = 2, LooseTurned = 15, LooseUnderGround = 0.5;
        private const double OnParentMoved = 1;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private struct Site
        {
            /// <summary>Its number in the recorded plans.</summary>
            public readonly int Job;
            public readonly string Theme;
            public readonly int Seed;
            public readonly Vector3D Direction;

            public Site(int job, string theme, int seed, double x, double y, double z)
            {
                Job = job;
                Theme = theme;
                Seed = seed;
                Direction = new Vector3D(x, y, z);
            }
        }

        // A Farm with the hangar, its truck, both wheelbarrows and the fence along its wall;
        // a Works with scattered machines; a Paddock.
        private static readonly Site[] Sites =
        {
            new Site(1, "ScrapyardExample/Farm", 110, -0.752, 0.245, -0.036),
            new Site(5, "ScrapyardExample/Works", 2, 0.251, -0.073, 0.857),
            new Site(9, "ScrapyardExampleAddOn/Paddock", 11, -0.934, 0.541, -0.384),
        };

        // What the case knows of one planned piece.
        private sealed class Stand
        {
            public PlannedPiece Piece;
            /// <summary>For each grid of the measure: the grid in the world, once it was seen.</summary>
            public IMyCubeGrid[] Grids;
            /// <summary>Grids that came later near the piece: parts that split off.</summary>
            public readonly List<IMyCubeGrid> Parts = new List<IMyCubeGrid>();
            public int Expected, Found, BlocksAtAdd, AddTick = -1;
            /// <summary>The grid the others are placed by: the first with the most blocks.</summary>
            public int Main;
            /// <summary>How far the parent's pivot was from its planned place when this piece's first grid was seen; NaN without a parent.</summary>
            public double ParentMovedAtAdd = double.NaN;
            /// <summary>How far its pivot was above its planned place 10 and 60 ticks after it came, along the planned up.</summary>
            public double HeightAfter10 = double.NaN, HeightAfter60 = double.NaN;
            /// <summary>How far its up was from the planned one then, in degrees.</summary>
            public double TurnedAfter10 = double.NaN, TurnedAfter60 = double.NaN;
        }

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly HashSet<long> _known = new HashSet<long>();
        private readonly StringBuilder _text = new StringBuilder();
        private readonly List<string> _wrong = new List<string>();
        private readonly Stopwatch _clock = new Stopwatch();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private long _founder;
        private int _tick;
        private double _lastTickMs;

        public string Name
        {
            get { return "example-clusters-stand"; }
        }

        public int TimeoutTicks
        {
            get { return 3 * (TicksBefore + MostTicksToSpawn + SettleTicks) + 500; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            // From one call to the next: a whole tick of the server.
            _lastTickMs = _clock.IsRunning ? _clock.Elapsed.TotalMilliseconds : 0;
            _clock.Restart();
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext())
                {
                    if (_run.Current == null)
                        return GameTestStatus.Running;
                    _wrong.Add(_run.Current);
                }
            }
            catch (Exception e)
            {
                _wrong.Add(e.ToString());
            }

            Sweep();
            Write();
            if (_wrong.Count == 0)
                return GameTestStatus.Passed;

            context.Message = _wrong[0] + (_wrong.Count > 1 ? " (and " + (_wrong.Count - 1) + " more; all are at the end of " + ActualFile + " in the mod's storage)" : "");
            return GameTestStatus.Failed;
        }

        // As the update ends: what is over a limit so far goes to the file after what was
        // measured, so a timeout leaves the file as far as the case came.
        public void Abandon()
        {
            Sweep();
            Write();
        }

        // Gives null to be called again in the next tick, or what makes going on pointless.
        // What is over a limit goes to _wrong, and the case goes on to measure the rest.
        private IEnumerable<string> Run()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    _planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            if (_planet == null)
            {
                yield return "no planet in the test world";
                yield break;
            }

            if (ScrapyardSession.Spawns == null)
            {
                yield return "the session has no spawn runner";
                yield break;
            }

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
            {
                yield return "the world has no faction SCRAP with a founder";
                yield break;
            }

            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);
            foreach (Site site in Sites)
            {
                foreach (string step in Cluster(site))
                    yield return step;

                Sweep();
                for (int i = 0; i < 5; i++)
                    yield return null;
            }
        }

        private IEnumerable<string> Cluster(Site site)
        {
            string name = "job " + site.Job + " (" + site.Theme + ", seed " + site.Seed + ")";
            _text.Append("Job ").Append(site.Job).Append(": ").Append(site.Theme).Append(", seed ").Append(site.Seed).Append('\n');

            ThemeDef theme;
            if (!ScrapyardSession.Content.Themes.TryGetValue(site.Theme, out theme))
            {
                yield return name + ": the theme is not known";
                yield break;
            }

            Vector3D world = _planet.WorldMatrix.Translation + Vector3D.Normalize(site.Direction) * _planet.AverageRadius;

            // Planned here first, so that the case knows each piece's place when its grids come.
            // However a job is stepped, it gives the same plan.
            var planning = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, _terrain.Info, site.Seed), _terrain, world);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
            {
                yield return name + ": rejected: " + planning.Rejection;
                yield break;
            }

            ClusterPlan plan = planning.Plan;
            string differs = AgainstRecorded(site.Job, plan);
            if (differs != null)
                _wrong.Add(name + ": " + differs);

            var stands = new List<Stand>();
            foreach (PlannedPiece piece in plan.Pieces)
                stands.Add(StandOf(piece));

            // What a tick takes with nothing going on.
            double before = 0;
            for (int i = 0; i < TicksBefore; i++)
            {
                yield return null;
                before += _lastTickMs;
            }

            before /= TicksBefore;

            bool done = false;
            ClusterPlan spawned = null;
            SpawnJob job = null;
            string rejection = null;
            int start = _tick, firstGrid = -1;
            double longest = 0;
            int longestAt = 0;
            ScrapyardSession.Spawns.PlanAndSpawn(ClusterRoll.Roll(ScrapyardSession.Content, theme, _terrain.Info, site.Seed), _planet, world, _founder, (itsPlan, itsJob, why) =>
            {
                done = true;
                spawned = itsPlan;
                job = itsJob;
                rejection = why;
            });

            while (!done)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return name + ": not planned and spawned after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
                if (_lastTickMs > longest)
                {
                    longest = _lastTickMs;
                    longestAt = _tick - start;
                }

                Look(stands);
                if (firstGrid < 0 && _known.Count > 0)
                    firstGrid = _tick - start;
            }

            int ended = _tick - start;
            if (spawned == null)
            {
                yield return name + ": the runner rejected what the case had planned: " + rejection;
                yield break;
            }

            if (spawned.Pieces.Count != plan.Pieces.Count)
                _wrong.Add(name + ": the runner planned " + spawned.Pieces.Count + " pieces, the case " + plan.Pieces.Count);
            for (int i = 0; i < plan.Pieces.Count && i < spawned.Pieces.Count; i++)
            {
                if (spawned.Pieces[i].Structure != plan.Pieces[i].Structure || spawned.Pieces[i].World != plan.Pieces[i].World)
                {
                    yield return name + ": the runner's piece " + i + " is not the one the case planned";
                    yield break;
                }
            }

            if (job.State != SpawnState.Done || job.Failures.Count > 0)
                _wrong.Add(name + ": the job is " + job.State + (job.Failures.Count > 0 ? ": " + string.Join("; ", job.Failures) : ""));
            for (int i = 0; i < job.Outcomes.Count; i++)
            {
                if (job.Outcomes[i] != PieceOutcome.Added)
                    _wrong.Add(name + ": piece " + i + " is " + job.Outcomes[i]);
            }

            for (int i = 0; i < SettleTicks; i++)
            {
                yield return null;
                Look(stands);
            }

            _text.Append("  ticks: ").Append(Number(before, "0.0")).Append(" ms each before; the longest while it was planned and spawned ")
                .Append(Number(longest, "0.0")).Append(" ms, tick ").Append(longestAt).Append("; the first grid came in tick ").Append(firstGrid)
                .Append(", the job ended in tick ").Append(ended).Append('\n');
            Log(name + ": " + Number(before, "0.0") + " ms a tick before, longest " + Number(longest, "0.0") + " ms (tick " + longestAt + "), first grid in tick " + firstGrid + ", ended in tick " + ended);

            for (int i = 0; i < stands.Count; i++)
                Measure(name, i, stands, plan);
            _known.Clear();
        }

        private static Stand StandOf(PlannedPiece piece)
        {
            PieceMeasure measure = piece.Structure.Piece;
            var stand = new Stand { Piece = piece, Grids = new IMyCubeGrid[measure.Grids.Count], Main = -1 };
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                if (measure.Grids[g].Blocks == 0)
                    continue;

                stand.Expected++;
                if (stand.Main < 0 || measure.Grids[g].Blocks > measure.Grids[stand.Main].Blocks)
                    stand.Main = g;
            }

            return stand;
        }

        // Finds the grids that came since the last tick and gives each to its piece.
        private void Look(List<Stand> stands)
        {
            // What a piece does in its first ticks, while the planet may have no collision shape under it yet.
            foreach (Stand stand in stands)
            {
                int age = stand.AddTick < 0 ? -1 : _tick - stand.AddTick;
                if (age != 10 && age != 60)
                    continue;

                MatrixD? now = PieceNow(stand);
                if (now == null)
                    continue;

                double height = Vector3D.Dot(now.Value.Translation - stand.Piece.World.Translation, stand.Piece.World.Up);
                double turned = Angle(now.Value.Up, stand.Piece.World.Up);
                if (age == 10)
                {
                    stand.HeightAfter10 = height;
                    stand.TurnedAfter10 = turned;
                }
                else
                {
                    stand.HeightAfter60 = height;
                    stand.TurnedAfter60 = turned;
                }
            }

            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (_before.Contains(entity.EntityId) || entity.MarkedForClose || !_known.Add(entity.EntityId))
                    continue;

                var grid = (IMyCubeGrid)entity;
                Vector3D at = grid.WorldMatrix.Translation;
                Stand best = null;
                int bestGrid = -1;
                double nearest = SameGrid;
                foreach (Stand stand in stands)
                {
                    PieceMeasure measure = stand.Piece.Structure.Piece;
                    for (int g = 0; g < measure.Grids.Count; g++)
                    {
                        if (measure.Grids[g].Blocks == 0 || stand.Grids[g] != null)
                            continue;

                        double distance = Vector3D.Distance(at, (measure.Grids[g].ToPiece * stand.Piece.World).Translation);
                        if (distance < nearest)
                        {
                            nearest = distance;
                            best = stand;
                            bestGrid = g;
                        }
                    }
                }

                if (best != null)
                {
                    if (best.Found == 0)
                    {
                        best.AddTick = _tick;
                        if (best.Piece.Parent >= 0)
                        {
                            Stand parent = stands[best.Piece.Parent];
                            MatrixD? parentNow = PieceNow(parent);
                            best.ParentMovedAtAdd = parentNow == null ? double.NaN : Vector3D.Distance(parentNow.Value.Translation, parent.Piece.World.Translation);
                        }
                    }

                    best.Grids[bestGrid] = grid;
                    best.Found++;
                    best.BlocksAtAdd += Blocks(grid);
                    continue;
                }

                // A part that split off: it is its piece's, the one with the nearest grid.
                double near = double.MaxValue;
                foreach (Stand stand in stands)
                {
                    foreach (IMyCubeGrid other in stand.Grids)
                    {
                        if (other == null || other.Closed)
                            continue;

                        double distance = Vector3D.Distance(at, other.WorldMatrix.Translation);
                        if (distance < near)
                        {
                            near = distance;
                            best = stand;
                        }
                    }
                }

                if (best != null)
                    best.Parts.Add(grid);
                else
                    _wrong.Add("a grid came into the world that is no piece's, " + Blocks(grid) + " blocks");
            }
        }

        // Where the piece's frame is now, by its main grid. Null: that grid is not there.
        private static MatrixD? PieceNow(Stand stand)
        {
            IMyCubeGrid main = stand.Main < 0 ? null : stand.Grids[stand.Main];
            if (main == null || main.Closed)
                return null;
            return MatrixD.Invert(stand.Piece.Structure.Piece.Grids[stand.Main].ToPiece) * main.WorldMatrix;
        }

        private static int Blocks(IMyCubeGrid grid)
        {
            if (grid == null || grid.Closed)
                return 0;

            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return blocks.Count;
        }

        // Writes the piece's line and holds it against the limits.
        private void Measure(string job, int index, List<Stand> stands, ClusterPlan plan)
        {
            Stand stand = stands[index];
            PlannedPiece piece = stand.Piece;
            PieceMeasure measure = piece.Structure.Piece;
            string name = job + ", piece " + index + " (" + piece.Structure.Key + ")";
            _text.Append("  ").Append(index).Append(": ").Append(piece.Structure.Key).Append(", ").Append(piece.Kind);

            MatrixD? now = PieceNow(stand);
            if (stand.Found != stand.Expected || now == null)
            {
                _text.Append(": ").Append(stand.Found).Append(" of its ").Append(stand.Expected).Append(" grids came").Append(now == null ? ", its main grid is not there" : "").Append('\n');
                _wrong.Add(name + ": " + stand.Found + " of its " + stand.Expected + " grids came" + (now == null ? ", and its main grid is not there" : ""));
                return;
            }

            IMyCubeGrid main = stand.Grids[stand.Main];
            double moved = Vector3D.Distance(now.Value.Translation, piece.World.Translation);
            double turned = Angle(now.Value.Up, piece.World.Up);
            int blocksNow = 0, gridsNow = 0;
            foreach (IMyCubeGrid grid in stand.Grids)
            {
                blocksNow += Blocks(grid);
                if (grid != null && !grid.Closed)
                    gridsNow++;
            }

            foreach (IMyCubeGrid part in stand.Parts)
                blocksNow += Blocks(part);

            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(main, GridLinkTypeEnum.Mechanical, group);
            double speed = main.Physics == null ? 0 : main.Physics.LinearVelocity.Length();

            _text.Append(", moved ").Append(Number(moved, "0.00")).Append(" m, turned ").Append(Number(turned, "0.0")).Append("°, ")
                .Append(main.IsStatic ? "static" : "dynamic, " + Number(speed, "0.00") + " m/s").Append(", ")
                .Append(gridsNow).Append(" of ").Append(stand.Expected).Append(" grids")
                .Append(stand.Expected > 1 ? ", " + group.Count + " in one mechanical group" : "")
                .Append(stand.Parts.Count > 0 ? ", " + stand.Parts.Count + " parts split off" : "")
                .Append(", blocks ").Append(stand.BlocksAtAdd).Append(" then ").Append(blocksNow);

            if (blocksNow < stand.BlocksAtAdd)
                _wrong.Add(name + ": it had " + stand.BlocksAtAdd + " blocks when it came and has " + blocksNow + " after " + SettleTicks + " ticks");
            if (gridsNow != stand.Expected || stand.Parts.Count > 0)
                _wrong.Add(name + ": " + gridsNow + " of its " + stand.Expected + " grids are there and " + stand.Parts.Count + " parts split off");
            else if (stand.Expected > 1 && group.Count != stand.Expected)
                _wrong.Add(name + ": " + group.Count + " of its " + stand.Expected + " grids are in one mechanical group");

            if (measure.HasStatic)
            {
                if (!main.IsStatic)
                    _wrong.Add(name + ": its main grid is no longer static");
                if (moved > StaticMoved || turned > StaticTurned)
                    _wrong.Add(name + ": a piece with a static grid moved " + Number(moved, "0.000") + " m and turned " + Number(turned, "0.00") + "°");
                _text.Append('\n');
                return;
            }

            double height = Vector3D.Dot(now.Value.Translation - piece.World.Translation, piece.World.Up);
            _text.Append("; height ").Append(Number(stand.HeightAfter10, "0.00")).Append(" m and ").Append(Number(stand.TurnedAfter10, "0.0")).Append("° after 10 ticks, ")
                .Append(Number(stand.HeightAfter60, "0.00")).Append(" m and ").Append(Number(stand.TurnedAfter60, "0.0")).Append("° after 60, ")
                .Append(Number(height, "0.00")).Append(" m at the end");

            Stand parent = piece.Parent < 0 ? null : stands[piece.Parent];
            bool onLooseParent = piece.Kind == PieceKind.Pinned && parent != null && !parent.Piece.Structure.Piece.HasStatic;
            if (onLooseParent)
            {
                // Where it would be now, had it gone along with its parent.
                MatrixD? parentNow = PieceNow(parent);
                double off = parentNow == null ? double.NaN : Vector3D.Distance(now.Value.Translation, (piece.World * MatrixD.Invert(parent.Piece.World) * parentNow.Value).Translation);
                _text.Append(", ").Append(Number(off, "0.00")).Append(" m from its place on its parent, which had moved ").Append(Number(stand.ParentMovedAtAdd, "0.00"))
                    .Append(" m when it came ").Append(stand.AddTick - parent.AddTick).Append(" ticks after it");
                if (!(off <= OnParentMoved))
                    _wrong.Add(name + ": it is " + Number(off, "0.00") + " m from its place on its parent");
            }
            else if (moved > (stand.Expected > 1 ? LooseWithPartsMoved : LooseMoved) || turned > LooseTurned)
                _wrong.Add(name + ": a loose piece moved " + Number(moved, "0.00") + " m and turned " + Number(turned, "0.0") + "°");

            // Only for a piece of one grid: the box of one with wheels or other parts is
            // around all of them as they were saved, and it moves in itself as it settles.
            if (piece.Kind != PieceKind.Pinned && stand.Expected == 1)
            {
                // Its box as it lies now, against the ground the planner asks for.
                double deepest = Deepest(measure.Box, now.Value);
                _text.Append(", its deepest corner ").Append(Number(deepest, "0.00")).Append(" m under the ground (").Append(Number(Deepest(measure.Box, piece.World), "0.00")).Append(" m as planned)");
                if (deepest > LooseUnderGround)
                    _wrong.Add(name + ": a corner of its box is " + Number(deepest, "0.00") + " m under the ground");
            }

            _text.Append('\n');
        }

        // How far the lowest corner of a piece's box is under the ground, with the piece at this matrix.
        private double Deepest(BoundingBox box, MatrixD world)
        {
            double deepest = double.MinValue;
            foreach (Vector3 corner in box.Corners)
            {
                Vector3D point = Vector3D.Transform((Vector3D)corner, world);
                Vector3D ground = _terrain.SurfaceAt(point);
                deepest = Math.Max(deepest, Vector3D.Dot(ground - point, _terrain.UpAt(ground)));
            }

            return deepest;
        }

        // The pieces of the plan against the recorded text: the same structures of the same kinds in the same order.
        private static string AgainstRecorded(int job, ClusterPlan plan)
        {
            string recorded = ReadRecorded();
            if (recorded == null)
                return "the testing mod has no file " + PlansFile;

            var lines = new List<string>();
            bool inJob = false;
            foreach (string line in recorded.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("Job ", StringComparison.Ordinal))
                    inJob = line.StartsWith("Job " + job + ":", StringComparison.Ordinal);
                else if (inJob && line.Length > 2 && char.IsDigit(line[2]))
                    lines.Add(line);
            }

            if (lines.Count != plan.Pieces.Count)
                return "the plan has " + plan.Pieces.Count + " pieces, the recorded one " + lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string start = "  " + i + ": " + plan.Pieces[i].Structure.Key + ", " + plan.Pieces[i].Kind;
                if (!lines[i].StartsWith(start + ",", StringComparison.Ordinal) && !lines[i].StartsWith(start + " of ", StringComparison.Ordinal))
                    return "piece " + i + " is '" + start.Trim() + "', the recorded plan has '" + lines[i].Trim() + "'";
            }

            return null;
        }

        private static string ReadRecorded()
        {
            foreach (MyObjectBuilder_Checkpoint.ModItem mod in MyAPIGateway.Session.Mods)
            {
                if (mod.Name != TestMod || !MyAPIGateway.Utilities.FileExistsInModLocation(PlansFile, mod))
                    continue;

                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(PlansFile, mod))
                    return reader.ReadToEnd();
            }

            return null;
        }

        private static double Angle(Vector3D a, Vector3D b)
        {
            return Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1, 1)) * 180 / Math.PI;
        }

        private static string Number(double value, string format)
        {
            return double.IsNaN(value) ? "?" : value.ToString(format, Invariant);
        }

        // Closes every grid that was not in the world when the case began.
        private void Sweep()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    entity.Close();
            }
        }

        private void Write()
        {
            foreach (string wrong in _wrong)
                _text.Append("OVER A LIMIT: ").Append(wrong).Append('\n');
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ActualFile, typeof(ClustersStandTest)))
                writer.Write(_text.ToString());
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
