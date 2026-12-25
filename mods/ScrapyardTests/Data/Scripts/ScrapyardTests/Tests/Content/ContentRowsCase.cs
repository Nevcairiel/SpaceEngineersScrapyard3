using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Stands every structure of the mod once, in rows for someone to look at, and saves the
    /// world. Rows.txt in the mod's storage has what stands where. The place is the
    /// savannah, unless another takes more of them.
    /// </summary>
    public sealed class ContentRowsCase : IGameTest
    {
        private const string RowsFile = "Rows.txt";
        private const string LogPrefix = "ScrapyardTests: content-rows: ";

        private const int SettleTicks = 900;
        private const int MostTicksToSpawn = 6000;

        // The planning of one update, in milliseconds.
        private const double MostWork = 40;

        // It is tried before the numbered places.
        private const int Savannah = -1;

        private readonly ContentRequest _request;
        private readonly Stopwatch _clock = new Stopwatch();
        private IEnumerator<string> _run;
        private int _tick;

        private CheckWorld _world;
        private List<StructureDef> _structures;

        // The place that is tried: its map, and the plan of each structure that stands.
        private MapFrame _frame;
        private ClusterPlan[] _plans;

        public ContentRowsCase(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-rows"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _clock.Restart();
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext() && _run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Gives null to be called again in the next tick, or why the case fails.
        private IEnumerable<string> Run()
        {
            string problem;
            _world = CheckWorld.Open(_request, out problem);
            if (_world == null)
            {
                yield return problem;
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

            // The order of the registry: first the structures that stand by themselves in any file, then those in pools.
            _structures = new List<StructureDef>();
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                foreach (StructureDef form in CheckJobs.Forms(structure, true))
                {
                    if (_world.Structures.Contains(form))
                        _structures.Add(form);
                }
            }

            if (_structures.Count == 0)
            {
                Write("");
                yield break;
            }

            RowLayout best = null;
            MapFrame bestFrame = null;
            ClusterPlan[] bestPlans = null;
            int bestPlace = 0;
            for (int place = Savannah; place < CheckPlaces.Count && (best == null || best.Missing.Count > 0); place++)
            {
                _frame = new MapFrame(_world.Terrain, _world.Site(place == Savannah ? CheckPlaces.Savannah : CheckPlaces.At(place, CheckPlaces.Count)));
                _plans = new ClusterPlan[_structures.Count];
                List<CheckJob> jobs = CheckJobs.ForRows(ScrapyardSession.Content, _structures, _world.Terrain.Info);
                var layout = new RowLayout(_structures, (index, spot) => Stand(jobs[index], index, spot));
                while (layout.Step())
                {
                    if (_clock.Elapsed.TotalMilliseconds > MostWork)
                        yield return null;
                }

                if (best != null && layout.Placed.Count <= best.Placed.Count)
                    continue;
                best = layout;
                bestFrame = _frame;
                bestPlans = _plans;
                bestPlace = place;
            }

            Log(NameOf(bestPlace) + " takes " + best.Placed.Count + " of " + _structures.Count + " structures");
            if (best.Placed.Count == 0)
            {
                yield return "no structure stands at any place, the last for: " + best.Missing[best.Missing.Count - 1].Value;
                yield break;
            }

            int start = _tick, running = best.Placed.Count;
            var failures = new List<string>();
            foreach (RowPiece piece in best.Placed)
            {
                ScrapyardSession.Spawns.Spawn(bestPlans[piece.Index], founder.Value, job =>
                {
                    running--;
                    failures.AddRange(job.Failures);
                });
            }

            while (running > 0)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return running + " of the spawns have not ended after " + MostTicksToSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            Log("spawned in " + (_tick - start) + " ticks");
            for (int i = 0; i < SettleTicks; i++)
                yield return null;

            Write(Text(best, bestFrame, bestPlans, bestPlace, Grids()));
            if (failures.Count > 0)
                yield return "pieces that did not come into the world: " + string.Join("; ", failures);
            else if (!MyAPIGateway.Session.Save())
                yield return "Session.Save() returned false";
        }

        private static void Write(string text)
        {
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(RowsFile, typeof(ContentRowsCase)))
                writer.Write(text);
        }

        // Why the structure can't stand at the spot and look as the rows do, else null. Keeps its plan.
        private string Stand(CheckJob job, int index, Vector2D spot)
        {
            // On a map of its own: over the length of the rows the planet curves away.
            Vector3D site = _frame.ToWorld(spot), looks = -_frame.Forward;
            var own = new MapFrame(_world.Terrain, site);
            double heading = Headings.Of(new Vector2D(Vector3D.Dot(looks, own.Right), -Vector3D.Dot(looks, own.Forward)));

            // Most spots that won't do fail these, and the plan would try eight headings.
            Standing standing = PieceStand.At(_world.Terrain, own, job.Structure, Vector2D.Zero, heading, true);
            if (standing.Failure == null)
                standing = PieceStand.At(_world.Terrain, own, job.Structure, Vector2D.Zero, heading, false);
            if (standing.Failure != null)
                return standing.Failure;

            job.Rolled.PlanSeed = RowHeadings.SeedFor(heading);
            var planning = new PlanJob(job.Rolled, _world.Terrain, site);
            if (planning.Step(int.MaxValue) != PlanState.Planned)
                return planning.Rejection;
            if (!RowHeadings.Near(heading, planning.Plan.Pieces[0].Heading))
                return "it stands there only when turned another way";
            _plans[index] = planning.Plan;
            return null;
        }

        private string Text(RowLayout layout, MapFrame frame, ClusterPlan[] plans, int place, int grids)
        {
            var text = new StringBuilder();
            text.Append(NameOf(place)).Append(": ").Append(layout.Placed.Count).Append(" of ").Append(_structures.Count)
                .Append(" structures in ").Append(layout.Rows).Append(" rows, ").Append(grids).Append(" grids in the world\n");
            text.Append("Up ").Append(Text(frame.Up)).Append(", a row runs along ").Append(Text(frame.Right)).Append(", its pieces look along ").Append(Text(-frame.Forward)).Append('\n');

            int row = 0;
            foreach (RowPiece piece in layout.Placed)
            {
                if (piece.Row != row)
                    text.Append("\nRow ").Append(piece.Row).Append(": ").Append(piece.Structure.File).Append('\n');
                row = piece.Row;

                ClusterPlan plan = plans[piece.Index];
                text.Append("  ").Append(piece.Number).Append(' ').Append(Shown(piece.Structure)).Append(" at ").Append(Text(plan.Pieces[0].World.Translation));
                for (int i = 1; i < plan.Pieces.Count; i++)
                    text.Append(i == 1 ? " with " : ", ").Append(Shown(plan.Pieces[i].Structure));
                foreach (DroppedPiece dropped in plan.Dropped)
                    text.Append("; no room for ").Append(Shown(dropped.Structure)).Append(", ").Append(dropped.Reason);
                text.Append('\n');
            }

            if (layout.Missing.Count > 0)
                text.Append("\nStand nowhere there:\n");
            foreach (KeyValuePair<StructureDef, string> missing in layout.Missing)
                text.Append("  ").Append(Shown(missing.Key)).Append(": ").Append(missing.Value).Append('\n');
            return text.ToString();
        }

        private static string NameOf(int place)
        {
            return place == Savannah ? "Savannah" : "Place " + place;
        }

        private string Shown(StructureDef structure)
        {
            return CheckLines.Name(structure, _request.Mod);
        }

        private static string Text(Vector3D point)
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            return "(" + point.X.ToString("0.000", invariant) + ", " + point.Y.ToString("0.000", invariant) + ", " + point.Z.ToString("0.000", invariant) + ")";
        }

        private static int Grids()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            return entities.Count;
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
