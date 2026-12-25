using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;
using Scrapyard.Game.Spawning;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Stands three clusters of every theme of the mod in one world for someone to fly past,
    /// and saves it. Tour.txt in the mod's storage has what stands where.
    /// </summary>
    public sealed class ContentTourCase : IGameTest
    {
        private const string TourFile = "Tour.txt";
        private const string LogPrefix = "ScrapyardTests: content-tour: ";

        // The planning of one update, in milliseconds.
        private const double MostWork = 40;

        private readonly ContentRequest _request;
        private readonly Stopwatch _clock = new Stopwatch();
        private IEnumerator<string> _run;
        private CheckWorld _world;

        public ContentTourCase(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-tour"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _clock.Restart();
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

        private bool TimeIsUp
        {
            get { return _clock.Elapsed.TotalMilliseconds > MostWork; }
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

            if (_world.Themes.Count == 0)
            {
                Write("");
                yield break;
            }

            var frame = new MapFrame(_world.Terrain, _world.Site(CheckPlaces.Savannah));
            var layout = new TourLayout(_world.Themes, Roll, (theme, seed, spot) =>
            {
                var job = new PlanJob(Roll(theme, seed), _world.Terrain, frame.ToWorld(spot));
                return job.Step(int.MaxValue) == PlanState.Planned ? job.Plan : null;
            });
            while (layout.Step())
            {
                if (TimeIsUp)
                    yield return null;
            }

            Log(layout.Placed.Count + " clusters have a place, " + layout.Missing.Count + " have none");
            HashSet<long> before = SpawnGroup.GridsNow();
            var plans = new List<ClusterPlan>();
            foreach (TourCluster cluster in layout.Placed)
                plans.Add(cluster.Plan);
            var spawns = new SpawnGroup(plans, founder.Value, before);
            foreach (string step in spawns.Run())
                yield return step;

            Log("spawned in " + spawns.SpawnTicks + " ticks");
            var text = new StringBuilder();
            text.Append(layout.Placed.Count).Append(" clusters of ")
                .Append(_world.Themes.Count).Append(" themes, ").Append(layout.Missing.Count).Append(" without a place, ").Append(SpawnGroup.GridsNow().Count).Append(" grids in the world\n");
            text.Append("Up ").Append(Text(frame.Up)).Append(", the clusters of a theme along ").Append(Text(frame.Right)).Append(", the themes along ").Append(Text(frame.Forward)).Append('\n');
            AddClusters(text, layout);
            Write(text.ToString());

            if (!MyAPIGateway.Session.Save())
                yield return "Session.Save() returned false";
            else if (spawns.Failures.Count > 0)
                yield return "pieces that did not come into the world: " + string.Join("; ", spawns.Failures);
        }

        // Null: the theme does not come here.
        private RolledCluster Roll(ThemeDef theme, int seed)
        {
            return theme.Weight > 0 ? ClusterRoll.Roll(ScrapyardSession.Content, theme, _world.Terrain.Info, seed) : null;
        }

        private void AddClusters(StringBuilder text, TourLayout layout)
        {
            ThemeDef theme = null;
            foreach (TourCluster cluster in layout.Placed)
            {
                if (cluster.Theme != theme)
                    text.Append("\nTheme ").Append(Shown(cluster.Theme.Key)).Append('\n');
                theme = cluster.Theme;

                ClusterPlan plan = cluster.Plan;
                text.Append("  ").Append(cluster.Number).Append(": seed ").Append(plan.Seed).Append(" at ").Append(Text(plan.Centre))
                    .Append(", radius ").Append(Number(PlanExtent.Of(plan))).Append(" m\n");
                text.Append("    anchor: ").Append(CheckLines.Name(plan.Pieces[0].Structure, _request.Mod)).Append('\n');
                for (int i = 1; i < plan.Pieces.Count; i++)
                {
                    PlannedPiece piece = plan.Pieces[i];
                    text.Append("    ").Append(ThemeTally.NameOf(theme, piece.Slot, plan.Pieces[piece.Parent].Structure)).Append(": ").Append(CheckLines.Name(piece.Structure, _request.Mod)).Append('\n');
                }

                foreach (DroppedPiece dropped in plan.Dropped)
                {
                    text.Append("    ").Append(ThemeTally.NameOf(theme, dropped.Slot, plan.Pieces[dropped.Parent].Structure)).Append(": no room for ")
                        .Append(CheckLines.Name(dropped.Structure, _request.Mod)).Append(", ").Append(dropped.Reason).Append('\n');
                }
            }

            if (layout.Missing.Count > 0)
                text.Append("\nWithout a place:\n");
            foreach (KeyValuePair<ThemeDef, int> missing in layout.Missing)
                text.Append("  Theme ").Append(Shown(missing.Key.Key)).Append(' ').Append(missing.Value).Append('\n');
        }

        private string Shown(string key)
        {
            return ContentIds.Shown(key, _request.Mod);
        }

        private static string Text(Vector3D point)
        {
            CultureInfo invariant = CultureInfo.InvariantCulture;
            return "(" + point.X.ToString("0.000", invariant) + ", " + point.Y.ToString("0.000", invariant) + ", " + point.Z.ToString("0.000", invariant) + ")";
        }

        private static string Number(double value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static void Write(string text)
        {
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(TourFile, typeof(ContentTourCase)))
                writer.Write(text);
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
