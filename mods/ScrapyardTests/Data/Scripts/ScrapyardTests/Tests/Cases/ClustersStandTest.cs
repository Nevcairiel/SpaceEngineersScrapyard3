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
    /// static ones stand where they were planned, how far the dynamic ones moved while they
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

        // The limits.
        private const double StaticMoved = 0.01, StaticTurned = 0.1;
        // Dynamic pieces settle: a wheelbarrow comes to lie on its legs at 11°. A piece of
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

        private readonly HashSet<long> _before = new HashSet<long>();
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

            var watch = new PieceWatch(new[] { plan }, _before);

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

                watch.Look(_tick);
                if (firstGrid < 0 && watch.Seen > 0)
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
                watch.Look(_tick);
            }

            _text.Append("  ticks: ").Append(Number(before, "0.0")).Append(" ms each before; the longest while it was planned and spawned ")
                .Append(Number(longest, "0.0")).Append(" ms, tick ").Append(longestAt).Append("; the first grid came in tick ").Append(firstGrid)
                .Append(", the job ended in tick ").Append(ended).Append('\n');
            Log(name + ": " + Number(before, "0.0") + " ms a tick before, longest " + Number(longest, "0.0") + " ms (tick " + longestAt + "), first grid in tick " + firstGrid + ", ended in tick " + ended);

            if (watch.Strangers > 0)
                _wrong.Add(name + ": " + watch.Strangers + " grids came into the world that are no piece's");
            IList<PieceStanding> stands = watch.Now();
            foreach (PieceStanding stand in stands)
                Measure(name, stand, stands);
        }

        // Writes the piece's line and holds it against the limits.
        private void Measure(string job, PieceStanding stand, IList<PieceStanding> stands)
        {
            int index = stand.Index;
            PlannedPiece piece = stand.Piece;
            PieceMeasure measure = piece.Structure.Piece;
            string name = job + ", piece " + index + " (" + piece.Structure.Key + ")";
            _text.Append("  ").Append(index).Append(": ").Append(piece.Structure.Key).Append(", ").Append(piece.Kind);

            MatrixD? now = stand.World;
            if (stand.Found != stand.Expected || now == null)
            {
                _text.Append(": ").Append(stand.Found).Append(" of its ").Append(stand.Expected).Append(" grids came").Append(now == null ? ", its main grid is not there" : "").Append('\n');
                _wrong.Add(name + ": " + stand.Found + " of its " + stand.Expected + " grids came" + (now == null ? ", and its main grid is not there" : ""));
                return;
            }

            _text.Append(", moved ").Append(Number(stand.Moved, "0.00")).Append(" m, turned ").Append(Number(stand.Turned, "0.0")).Append("°, ")
                .Append(stand.Static ? "static" : "dynamic, " + Number(stand.Speed, "0.00") + " m/s").Append(", ")
                .Append(stand.GridsNow).Append(" of ").Append(stand.Expected).Append(" grids")
                .Append(stand.Expected > 1 ? ", " + stand.InGroup + " in one mechanical group" : "")
                .Append(stand.Parts > 0 ? ", " + stand.Parts + " parts split off" : "")
                .Append(", blocks ").Append(stand.BlocksAtAdd).Append(" then ").Append(stand.BlocksNow);

            if (stand.BlocksNow < stand.BlocksAtAdd)
                _wrong.Add(name + ": it had " + stand.BlocksAtAdd + " blocks when it came and has " + stand.BlocksNow + " after " + SettleTicks + " ticks");
            if (stand.GridsNow != stand.Expected || stand.Parts > 0)
                _wrong.Add(name + ": " + stand.GridsNow + " of its " + stand.Expected + " grids are there and " + stand.Parts + " parts split off");
            else if (stand.Expected > 1 && stand.InGroup != stand.Expected)
                _wrong.Add(name + ": " + stand.InGroup + " of its " + stand.Expected + " grids are in one mechanical group");

            if (measure.HasStatic)
            {
                if (!stand.Static)
                    _wrong.Add(name + ": its main grid is no longer static");
                if (stand.Moved > StaticMoved || stand.Turned > StaticTurned)
                    _wrong.Add(name + ": a piece with a static grid moved " + Number(stand.Moved, "0.000") + " m and turned " + Number(stand.Turned, "0.00") + "°");
                _text.Append('\n');
                return;
            }

            double height = Vector3D.Dot(now.Value.Translation - piece.World.Translation, piece.World.Up);
            _text.Append("; height ").Append(Number(stand.HeightAfter10, "0.00")).Append(" m and ").Append(Number(stand.TurnedAfter10, "0.0")).Append("° after 10 ticks, ")
                .Append(Number(stand.HeightAfter60, "0.00")).Append(" m and ").Append(Number(stand.TurnedAfter60, "0.0")).Append("° after 60, ")
                .Append(Number(height, "0.00")).Append(" m at the end");

            PieceStanding parent = piece.Parent < 0 ? null : stands[piece.Parent];
            bool onLooseParent = piece.Kind == PieceKind.Pinned && parent != null && !parent.Piece.Structure.Piece.HasStatic;
            if (onLooseParent)
            {
                _text.Append(", ").Append(Number(stand.OffParent, "0.00")).Append(" m from its place on its parent, which had moved ").Append(Number(stand.ParentMovedAtAdd, "0.00"))
                    .Append(" m when it came ").Append(stand.AddTick - parent.AddTick).Append(" ticks after it");
                if (!(stand.OffParent <= OnParentMoved))
                    _wrong.Add(name + ": it is " + Number(stand.OffParent, "0.00") + " m from its place on its parent");
            }
            else if (stand.Moved > (stand.Expected > 1 ? LooseWithPartsMoved : LooseMoved) || stand.Turned > LooseTurned)
                _wrong.Add(name + ": a dynamic piece moved " + Number(stand.Moved, "0.00") + " m and turned " + Number(stand.Turned, "0.0") + "°");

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
