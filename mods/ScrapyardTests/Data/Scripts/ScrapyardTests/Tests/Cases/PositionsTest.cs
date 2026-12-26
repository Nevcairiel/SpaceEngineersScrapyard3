using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The engine's positions are where they were recorded with the test world at its place
    /// near the origin, in metres from the planet's centre: the way up and the ground in 24
    /// directions, and of the Farm that table-saved-first left standing its site and centre
    /// in the table and each static piece as planned and as the game has it.
    /// </summary>
    /// <remarks>
    /// Run-Tests.ps1 -FarPlanet moves the world to where a float has steps of 1 m. A
    /// position that goes through one there is up to half a metre off along each axis, in
    /// the plan and in the world alike, so a case that holds the one against the other
    /// would not see it. These figures do.
    /// </remarks>
    public sealed class PositionsPreciseTest : IGameTest
    {
        /// <summary>The site and the centre of the Farm's record as the first session had them.</summary>
        public const string SiteNote = "positions.site", CentreNote = "positions.centre";

        /// <summary>Its static grids: their number, and for each the entity id and its place.</summary>
        public const string GridsNote = "positions.grids", GridNote = "positions.grid.";

        private const string TestMod = "ScrapyardTests";
        private const string ExpectedFile = "Expected/Positions.txt";
        private const string ActualFile = "Positions.Actual.txt";
        private const int Directions = 24;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // The game gives the ground on a lattice of 4 to 8 mm that rounding alone can step
        // over, and every planned height rests on it. The site is given, not asked for.
        private static readonly Dictionary<string, double> Tolerances = new Dictionary<string, double>
        {
            { "up", 1e-9 },
            { "ground", 0.02 },
            { "site", 0.001 },
            { "centre", 0.02 },
            { "planned", 0.02 },
            { "measured", 0.02 },
        };

        public string Name
        {
            get { return "positions-precise"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check()
        {
            MyPlanet planet = ClusterPlansTest.FindPlanet();
            if (planet == null)
                return "no planet in the test world";

            string farmId = SessionNotes.Get(TableSavedFirstTest.FarmIdNote);
            ClusterRecord farm = farmId == null || ScrapyardSession.Tracking == null ? null : ScrapyardSession.Tracking.Table.Cluster(long.Parse(farmId, Invariant));
            if (farm == null)
                return "table-saved-first left no Farm to look at";

            var positions = new RecordedPositions(Tolerances);
            var terrain = new PlanetTerrain(planet);
            Vector3D centre = planet.PositionComp.GetPosition();
            for (int i = 0; i < Directions; i++)
            {
                Vector3D point = centre + Direction(i) * planet.AverageRadius;
                positions.Add("up " + i.ToString(Invariant), terrain.UpAt(point));
                positions.Add("ground " + i.ToString(Invariant), terrain.SurfaceAt(point) - centre);
            }

            positions.Add("site", farm.Site - centre);
            positions.Add("centre", farm.Centre - centre);

            // The plan the Farm was spawned from is gone; the same seed at the same site
            // gives it again.
            ThemeDef theme = ScrapyardSession.Content.Themes[farm.Theme];
            var planning = new PlanJob(ClusterRoll.Roll(ScrapyardSession.Content, theme, terrain.Info, farm.Seed), terrain, farm.Site);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
                return "the Farm was not planned again: " + planning.Rejection;

            string wrong = Pieces(positions, planning.Plan, farm, centre);
            if (wrong != null)
                return wrong;

            SessionNotes.Set(SiteNote, TableSavedFirstTest.Text(farm.Site));
            SessionNotes.Set(CentreNote, TableSavedFirstTest.Text(farm.Centre));

            string recorded = ReadExpected();
            wrong = recorded == null ? "the testing mod has no file " + ExpectedFile : positions.Difference(recorded);
            var largest = new List<string>();
            foreach (KeyValuePair<string, double> kind in positions.Largest)
                largest.Add(kind.Key + " " + kind.Value.ToString("G4", Invariant));
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: positions-precise: planet at " + TableSavedFirstTest.Text(centre)
                + "; largest distance from the recorded: " + string.Join(", ", largest));
            if (wrong == null)
                return null;

            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ActualFile, typeof(PositionsPreciseTest)))
                writer.Write(positions.Text);
            return wrong + ". This run's positions are in " + ActualFile + " in the mod's storage";
        }

        // The static pieces of the Farm: where each is planned and where its grids are.
        // Dynamic pieces have moved since they came. Notes the grids for the second session.
        private static string Pieces(RecordedPositions positions, ClusterPlan plan, ClusterRecord farm, Vector3D centre)
        {
            int noted = 0;
            var grids = new List<TrackedGrid>(farm.Grids);
            grids.Sort((a, b) => a.Piece != b.Piece ? a.Piece.CompareTo(b.Piece) : a.Grid.CompareTo(b.Grid));
            foreach (TrackedGrid tracked in grids)
            {
                var grid = MyAPIGateway.Entities.GetEntityById(tracked.EntityId) as IMyCubeGrid;
                if (grid == null || !grid.IsStatic)
                    continue;
                if (tracked.Piece < 0 || tracked.Piece >= plan.Pieces.Count || plan.Pieces[tracked.Piece].Structure.Key != tracked.Structure)
                    return "the Farm planned again has no " + tracked.Structure + " as its piece " + tracked.Piece;

                PlannedPiece piece = plan.Pieces[tracked.Piece];
                string name = tracked.Piece.ToString(Invariant) + "." + tracked.Grid.ToString(Invariant) + " " + tracked.Structure;
                positions.Add("planned " + name, (piece.Structure.Piece.Grids[tracked.Grid].ToPiece * piece.World).Translation - centre);
                positions.Add("measured " + name, grid.WorldMatrix.Translation - centre);
                SessionNotes.Set(GridNote + noted.ToString(Invariant), tracked.EntityId.ToString(Invariant) + " " + TableSavedFirstTest.Text(grid.WorldMatrix.Translation));
                noted++;
            }

            SessionNotes.Set(GridsNote, noted.ToString(Invariant));
            return noted == 0 ? "the Farm has no static grid" : null;
        }

        // Spread evenly over the sphere, none along an axis or a diagonal.
        private static Vector3D Direction(int i)
        {
            double y = 1 - 2 * (i + 0.5) / Directions;
            double around = 0.7 + i * Math.PI * (3 - Math.Sqrt(5));
            double level = Math.Sqrt(1 - y * y);
            return new Vector3D(level * Math.Cos(around), y, level * Math.Sin(around));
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
    }

    /// <summary>
    /// The second half, on the world the first session saved: the Farm's site and centre came
    /// back from the save to the last digit, and its static grids within a millimetre.
    /// </summary>
    public sealed class PositionsReloadedTest : IGameTest
    {
        private const double GridTolerance = 0.001;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public string Name
        {
            get { return "positions-reloaded"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check()
        {
            string id = SessionNotes.Get(TableSavedFirstTest.FarmIdNote), site = SessionNotes.Get(PositionsPreciseTest.SiteNote);
            string centre = SessionNotes.Get(PositionsPreciseTest.CentreNote), grids = SessionNotes.Get(PositionsPreciseTest.GridsNote);
            if (id == null || site == null || centre == null || grids == null)
                return "the first session did not note the Farm's positions";

            ClusterRecord farm = ScrapyardSession.Tracking == null ? null : ScrapyardSession.Tracking.Table.Cluster(long.Parse(id, Invariant));
            if (farm == null)
                return "no live record has the Farm's id " + id;
            if (TableSavedFirstTest.Text(farm.Site) != site)
                return "the Farm's site is " + TableSavedFirstTest.Text(farm.Site) + " after the load, before the save it was " + site;
            if (TableSavedFirstTest.Text(farm.Centre) != centre)
                return "the Farm's centre is " + TableSavedFirstTest.Text(farm.Centre) + " after the load, before the save it was " + centre;

            double most = 0;
            int count = int.Parse(grids, Invariant);
            for (int i = 0; i < count; i++)
            {
                string note = SessionNotes.Get(PositionsPreciseTest.GridNote + i.ToString(Invariant));
                int space = note.IndexOf(' ');
                var grid = MyAPIGateway.Entities.GetEntityById(long.Parse(note.Substring(0, space), Invariant)) as IMyCubeGrid;
                if (grid == null)
                    return "the Farm's grid " + note.Substring(0, space) + " is not in the loaded world";

                double moved = Vector3D.Distance(grid.WorldMatrix.Translation, TableSavedFirstTest.Point(note.Substring(space + 1)));
                if (!(moved <= GridTolerance))
                    return "the Farm's grid " + grid.EntityId + " is " + moved.ToString("0.0000", Invariant) + " m from where it was saved";
                most = Math.Max(most, moved);
            }

            MyLog.Default.WriteLineAndConsole("ScrapyardTests: positions-reloaded: site and centre equal, " + count.ToString(Invariant)
                + " static grids at most " + most.ToString("G4", Invariant) + " m from where they were saved");
            return null;
        }
    }
}
