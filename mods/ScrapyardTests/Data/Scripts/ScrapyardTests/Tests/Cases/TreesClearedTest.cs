using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.Game.WorldEnvironment;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns pieces over trees, at a wooded place where three of the planet's sectors meet.
    /// A dumpster loads the ground there first, and the case notes the trees and picks one for
    /// each piece. Then:
    /// <para>1. three trucks, one after another, each on ground that is not loaded, so that the
    /// trees come after the truck. A box that is not turned with the truck would miss the tree
    /// of the first, one turned the wrong way that of the second;</para>
    /// <para>2. a truck on ground that another dumpster keeps loaded;</para>
    /// <para>3. there too, a cluster of two buildings, each over a tree of another sector;</para>
    /// <para>4. after each of them every other noted tree must still stand;</para>
    /// <para>5. a building by a runner whose settings turn the clearing off. Its tree must stay.</para>
    /// No truck may lose a block, come apart or move, which a tree in it can make it do. As a
    /// tree that the truck itself fells is gone too, the trees are looked at before it can.
    /// </summary>
    public sealed class TreesClearedTest : IGameTest, IAbandonableGameTest
    {
        private const string TruckKey = "ScrapyardExample/(NPC-SY) KCLang Truck #03";
        private const string DumpsterKey = "ScrapyardExample/(NPC-SY) Dumpster #01";
        private const string BuildingKey = "ScrapyardExample/(NPC-SY) Fence #01";
        private const string LogPrefix = "ScrapyardTests: trees-cleared: ";

        private const int WatchedTicks = 300;
        private const int MostTicksToSpawn = 900;

        // Until the ground is loaded, or gone after the last dynamic grid: some 180 ticks when
        // tried. A tree that a truck felled lies there for 1200 before that.
        private const int MostTicksForGround = 1600;

        // Longer than a cluster is watched after its job.
        private const int TicksWithoutClearing = 700;

        private const double MostMoved = 0.5;

        // What the runner must clear and leave, in metres beside a grid's box and above or
        // below it. Written out, not taken from ClearedGround: a wrong margin there must show.
        // No piece is set where a tree is between the two.
        private const double ClearedBeside = 2.3, LeftBeside = 2.7, ClearedAbove = 9, LeftAbove = 11;

        // Between the pieces of two steps, so that none reaches the other's trees.
        private const double Apart = 45;

        // From the planet's middle to the wooded place, found by a count of trees over the planet.
        // At many others a box that is not turned with the truck, or the wrong way, has its tree too.
        private static readonly Vector3D Place = new Vector3D(0.33340183093582515, 0.61973551796106241, -0.71047245330566688);

        // Where in the piece its tree is.
        private static readonly Vector2D[] Under = { Vector2D.Zero };
        private static readonly Vector2D[] Corners = { new Vector2D(-1.8, -4.8), new Vector2D(1.8, -4.8), new Vector2D(-1.8, 4.8), new Vector2D(1.8, 4.8) };

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private sealed class Tree
        {
            public long Sector;
            public int Index;
            public Vector3D Foot;

            /// <summary>A ray through its trunk was seen to hit it.</summary>
            public bool Blocks;
        }

        private sealed class Spot
        {
            public string Name;
            public PlannedPiece Piece;
            public Tree Over;
        }

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly HashSet<long> _keeper = new HashSet<long>();
        private readonly List<string> _wrong = new List<string>();
        private readonly List<Tree> _trees = new List<Tree>();
        private readonly HashSet<Tree> _cleared = new HashSet<Tree>();

        /// <summary>Said to be wrong once, which is enough.</summary>
        private readonly HashSet<Tree> _said = new HashSet<Tree>();

        private readonly List<Spot> _spots = new List<Spot>();
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private Vector3D _middle, _centre;
        private long _founder;
        private int _tick, _dataFirst, _jobFirst;
        private StructureDef _truck, _dumpster, _building;
        private SpawnJob _job;

        /// <summary>Where the cluster of <see cref="_job"/> is.</summary>
        private ClusterTable _table;

        private ClusterTracker _tracker;
        private SpawnRunner _runner;

        public string Name
        {
            get { return "trees-cleared"; }
        }

        public int TimeoutTicks
        {
            get { return 12000; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            bool more = false;
            try
            {
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                more = _run.MoveNext() && _run.Current == null;
                if (!more && _run.Current != null)
                    Wrong(_run.Current);
                if (_runner != null)
                    _runner.Update();
            }
            catch (Exception e)
            {
                more = false;
                Wrong(e.ToString());
            }

            if (more)
                return GameTestStatus.Running;

            try
            {
                CleanUp();
            }
            catch (Exception e)
            {
                Wrong("cleaning up threw: " + e);
            }

            if (_wrong.Count == 0)
                return GameTestStatus.Passed;

            context.Message = _wrong[0] + (_wrong.Count > 1 ? " (and " + (_wrong.Count - 1) + " more, see the game's log)" : "");
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // Gives null to be called again in the next tick, or what makes going on pointless.
        // Anything else that is wrong goes to Wrong, and the case goes on.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in NoteTrees())
                yield return step;
            foreach (string step in ChooseSpots())
                yield return step;

            foreach (string name in new[] { "first truck", "second truck", "third truck" })
            {
                foreach (string step in OnFreshGround(Named(name)))
                    yield return step;
            }

            Log(_dataFirst + " of 3 trucks had the trees' data before their collision, " + _jobFirst + " of 3 jobs ended before it");

            foreach (string step in KeepGround())
                yield return step;
            foreach (string step in OnLoadedGround("step 2", Named("truck on loaded ground")))
                yield return step;
            foreach (string step in OnLoadedGround("step 3", Named("building"), Named("building in another sector")))
                yield return step;
            foreach (string step in WithoutClearing(Named("building without clearing")))
                yield return step;

            _keeper.Clear();
            foreach (string step in Leave())
                yield return step;
        }

        private string Setup()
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
                return "no planet in the test world";
            if (ScrapyardSession.Spawns == null || ScrapyardSession.Tracking == null)
                return "the session has no spawn runner";
            if (!ScrapyardSession.Content.Structures.TryGetValue(TruckKey, out _truck) || !ScrapyardSession.Content.Structures.TryGetValue(DumpsterKey, out _dumpster)
                || !ScrapyardSession.Content.Structures.TryGetValue(BuildingKey, out _building))
                return "the example content has not all structures of this case";
            if (_truck.Piece.Grids.Count != 1 || _truck.Piece.HasStatic || _dumpster.Piece.Grids.Count != 1 || _dumpster.Piece.HasStatic || _building.Piece.Grids.Count != 1 || !_building.Piece.HasStatic)
                return "the structures of this case are not one grid each, two of them dynamic and the building static";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";

            _table = ScrapyardSession.Tracking.Table;
            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);
            _middle = _planet.PositionComp.GetPosition();
            _centre = _terrain.SurfaceAt(_middle + Vector3D.Normalize(Place) * _planet.AverageRadius);
            return null;
        }

        // --- before the steps -----------------------------------------------------------

        // Loads the ground with a dumpster and notes every tree of the sectors that came.
        private IEnumerable<string> NoteTrees()
        {
            PlannedPiece dumpster = DumpsterBy(piece => true);
            if (dumpster == null)
            {
                yield return "no place for the first dumpster";
                yield break;
            }

            _job = Spawn(ScrapyardSession.Spawns, null, dumpster);
            foreach (string step in GroundAt(_centre, true))
                yield return step;

            // The other sectors, and the runner's own clearing at the dumpster.
            for (int i = 0; i < 60; i++)
                yield return null;

            var sectors = new HashSet<long>();
            foreach (MyEnvironmentSector each in Sectors(_centre, 100))
            {
                MyEnvironmentSector sector = each;
                if (!Ready(sector))
                    continue;

                sectors.Add(sector.SectorId);
                EachTree(sector, (index, foot, stands) =>
                {
                    if (stands)
                        _trees.Add(new Tree { Sector = sector.SectorId, Index = index, Foot = foot, Blocks = Blocked(foot) });
                });
            }

            Log(_trees.Count + " trees noted in " + sectors.Count + " sectors, a ray hits " + _trees.FindAll(tree => tree.Blocks).Count + " of them");
        }

        // The most demanding first. A place needs a tree in the piece's box, others 5 to 20 m
        // from it, and none so close to the edge of what is cleared that it could be either.
        private IEnumerable<string> ChooseSpots()
        {
            foreach (string step in Choose("first truck", _truck, Corners, spot => LostUnturned(spot) && _trees.Exists(tree => OnlyInWorldBox(spot.Piece, tree))))
                yield return step;
            foreach (string step in Choose("second truck", _truck, Corners, spot => LostTurnedWrong(spot)))
                yield return step;
            foreach (string step in Choose("building", _building, Under, spot => true))
                yield return step;
            foreach (string step in Choose("building in another sector", _building, Under, spot => spot.Over.Sector != Named("building").Over.Sector))
                yield return step;
            foreach (string name in new[] { "third truck", "truck on loaded ground" })
            {
                foreach (string step in Choose(name, _truck, new[] { Vector2D.Zero, new Vector2D(0, -3), new Vector2D(0, 3) }, spot => true))
                    yield return step;
            }

            foreach (string step in Choose("building without clearing", _building, Under, spot => true))
                yield return step;
            foreach (string step in Leave())
                yield return step;
        }

        private IEnumerable<string> Choose(string name, StructureDef structure, Vector2D[] places, Func<Spot, bool> fits)
        {
            foreach (Tree tree in _trees)
            {
                if (!tree.Blocks || _trees.Exists(other => other != tree && Vector3D.Distance(other.Foot, tree.Foot) < 4)
                    || _spots.Exists(spot => Vector3D.Distance(spot.Piece.World.Translation, tree.Foot) < Apart))
                    continue;

                var frame = new MapFrame(_terrain, tree.Foot);
                for (int degrees = 0; degrees < 360; degrees += 5)
                {
                    if (degrees % 60 == 0)
                        yield return null;
                    foreach (Vector2D at in places)
                    {
                        // The tree is here in the piece: to its right, and behind its middle.
                        double heading = degrees * Math.PI / 180;
                        PlannedPiece piece = Stand(frame, structure, at.Y * Headings.Direction(heading) - at.X * Headings.Direction(heading + Math.PI / 2), heading);
                        if (piece == null)
                            continue;

                        var spot = new Spot { Name = name, Piece = piece, Over = tree };
                        if (Beside(piece, tree.Foot) > 0 || !_trees.TrueForAll(other => Expected(piece, other) != null) || Witnesses(piece) == 0 || !fits(spot))
                            continue;

                        _spots.Add(spot);
                        Log(name + ": at " + degrees + "°, " + _trees.FindAll(other => Expected(piece, other) == true).Count + " trees to clear, " + Witnesses(piece) + " others 5 to 20 m from it");
                        yield break;
                    }
                }
            }

            yield return "no tree here fits the " + name + ", " + _trees.Count + " were noted";
        }

        // Whether the tree would be left if the box lay along the world's axes.
        private static bool LostUnturned(Spot spot)
        {
            return IsLeft(spot.Piece.Structure.Piece.Grids[0].Box.Value, spot.Over.Foot - spot.Piece.World.Translation);
        }

        // Whether it would be left if its place were turned with the piece instead of back.
        private static bool LostTurnedWrong(Spot spot)
        {
            return IsLeft(spot.Piece.Structure.Piece.Grids[0].Box.Value, Vector3D.TransformNormal(spot.Over.Foot - spot.Piece.World.Translation, spot.Piece.World));
        }

        // Whether the tree is left only because the box is turned: it is in the box along the
        // world's axes around all that is cleared.
        private static bool OnlyInWorldBox(PlannedPiece piece, Tree tree)
        {
            BoundingBox box = piece.Structure.Piece.Grids[0].Box.Value;
            BoundingBoxD around = BoundingBoxD.CreateInvalid();
            for (int i = 0; i < 8; i++)
            {
                around.Include(Vector3D.Transform(new Vector3D((i & 1) == 0 ? box.Min.X - ClearedBeside : box.Max.X + ClearedBeside,
                    (i & 2) == 0 ? box.Min.Y - ClearedAbove : box.Max.Y + ClearedAbove, (i & 4) == 0 ? box.Min.Z - ClearedBeside : box.Max.Z + ClearedBeside), piece.World));
            }

            return Expected(piece, tree) == false && around.Contains(tree.Foot) == ContainmentType.Contains;
        }

        // --- the steps ------------------------------------------------------------------

        // Step 1: the trees come after the truck, with the ground it loads itself.
        private IEnumerable<string> OnFreshGround(Spot spot)
        {
            string name = "step 1, " + spot.Name;
            int ended = -1;
            _job = Spawn(ScrapyardSession.Spawns, () => ended = _tick, spot.Piece);
            foreach (string step in Arrival(name))
                yield return step;

            if (Sectors(spot.Over.Foot, 1).Count > 0)
                Wrong(name + ": the ground was loaded before the truck came");

            IMyCubeGrid grid = Mine()[0];
            Vector3D start = grid.WorldMatrix.Translation;
            int arrived = _tick, blocks = Blocks(), data = -1, collision = -1;
            for (int i = 0; i < WatchedTicks; i++)
            {
                yield return null;
                foreach (MyEnvironmentSector sector in Sectors(spot.Over.Foot, 1))
                {
                    if (sector.SectorId != spot.Over.Sector)
                        continue;
                    if (data < 0 && sector.DataView != null)
                        data = _tick;
                    if (collision < 0 && Ready(sector))
                        collision = _tick;
                }

                // One tick later, as the case may be updated before the session's runner.
                if (collision >= 0 && _tick == collision + 1)
                    AlreadyCleared(name, "a tick after its ground came", spot);
            }

            Log(name + ": ticks after its arrival: job ended " + (ended - arrived) + ", trees' data " + (data - arrived) + ", trees' collision " + (collision - arrived));
            if (ended < 0 || collision < 0)
                Wrong(name + ": " + (ended < 0 ? "its job did not end" : "the trees did not come") + " in " + WatchedTicks + " ticks");
            if (data >= 0 && data < collision)
                _dataFirst++;
            if (ended >= 0 && ended < collision)
                _jobFirst++;

            Unhurt(name, grid, start, blocks);
            CheckTrees(name, spot);
            foreach (string step in Leave())
                yield return step;
        }

        // A dumpster that stays, away from every noted tree and every place still to come.
        private IEnumerable<string> KeepGround()
        {
            PlannedPiece dumpster = DumpsterBy(piece => _trees.TrueForAll(tree => Beside(piece, tree.Foot) > 8)
                && _spots.TrueForAll(spot => Vector3D.Distance(spot.Piece.World.Translation, piece.World.Translation) > 20));
            if (dumpster == null)
            {
                yield return "no place for the dumpster that keeps the ground loaded";
                yield break;
            }

            _job = Spawn(ScrapyardSession.Spawns, null, dumpster);
            foreach (string step in Arrival("the dumpster that keeps the ground loaded"))
                yield return step;
            _keeper.Add(Mine()[0].EntityId);
            foreach (string name in new[] { "truck on loaded ground", "building", "building in another sector", "building without clearing" })
            {
                foreach (string step in GroundAt(Named(name).Over.Foot, true))
                    yield return step;
            }

            for (int i = 0; i < 60; i++)
                yield return null;
        }

        // Steps 2 and 3: the trees are there already.
        private IEnumerable<string> OnLoadedGround(string number, params Spot[] spots)
        {
            string name = number + ", " + spots[0].Name;
            Loaded(name, "at the call of Spawn", spots);
            var pieces = new List<PlannedPiece>();
            foreach (Spot spot in spots)
                pieces.Add(spot.Piece);
            _job = Spawn(ScrapyardSession.Spawns, null, pieces.ToArray());
            foreach (string step in Arrival(name))
                yield return step;

            Loaded(name, "at the arrival", spots);
            AlreadyCleared(name, "when the first piece came", spots);
            IMyCubeGrid grid = Mine()[0];
            Vector3D start = grid.WorldMatrix.Translation;
            int blocks = Blocks();
            for (int i = 0; i < WatchedTicks; i++)
                yield return null;

            if (_job.State != SpawnState.Done)
                Wrong(name + ": the job is " + _job.State + ": " + string.Join("; ", _job.Failures));
            if (spots.Length == 1)
                Unhurt(name, grid, start, blocks);
            CheckTrees(name, spots);
            foreach (string step in Leave())
                yield return step;
        }

        // Step 5: the setting. A runner of the case's own.
        private IEnumerable<string> WithoutClearing(Spot spot)
        {
            const string name = "step 5, building without clearing";
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => false);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker);
            _runner = new SpawnRunner(factory, factory, _tracker, line => MyLog.Default.WriteLineAndConsole(line), settings: new WorldSettings { ClearTrees = false });

            Loaded(name, "at the call of Spawn", spot);
            _job = Spawn(_runner, null, spot.Piece);
            foreach (string step in Arrival(name))
                yield return step;

            for (int i = 0; i < TicksWithoutClearing;)
            {
                if (!Loaded(name, "all the time", spot))
                    break;
                yield return null;
                i++;
            }

            // Nothing is cleared here: all trees but those of the steps before stand.
            CheckTrees(name);
        }

        // --- what a step looks at -------------------------------------------------------

        private void Unhurt(string name, IMyCubeGrid grid, Vector3D start, int blocks)
        {
            int now = Blocks(), grids = Mine().Count;
            double moved = grid.Closed ? double.NaN : Vector3D.Distance(grid.WorldMatrix.Translation, start);
            Log(name + ": moved " + moved.ToString("0.00", Invariant) + " m in " + WatchedTicks + " ticks, blocks " + blocks + " then " + now + " in " + grids + (grids == 1 ? " grid" : " grids"));
            if (grids != 1)
                Wrong(name + ": the truck came apart, there are " + grids + " grids");
            if (now != blocks)
                Wrong(name + ": the truck had " + blocks + " blocks and has " + now);
            if (!(moved < MostMoved))
                Wrong(name + ": the truck moved " + moved.ToString("0.00", Invariant) + " m");
        }

        // Before a truck had the time to fell its tree, which would look the same afterwards.
        private void AlreadyCleared(string name, string when, params Spot[] spots)
        {
            foreach (Spot spot in spots)
            {
                if ((Stands(spot.Over) != false || Blocked(spot.Over.Foot)) && _said.Add(spot.Over))
                    Wrong(name + ": the tree in the " + spot.Name + " was not cleared " + when);
            }
        }

        // What these pieces clear must be gone, from the ground's items and from its collision.
        // Every other tree must stand, unless a step before cleared it.
        private void CheckTrees(string name, params Spot[] spots)
        {
            foreach (Spot spot in spots)
            {
                foreach (Tree tree in _trees)
                {
                    if (Expected(spot.Piece, tree) == true)
                        _cleared.Add(tree);
                }
            }

            int gone = 0, standing = 0, unloaded = 0;
            var stands = new HashSet<Tree>();
            foreach (Tree tree in _trees)
            {
                bool? there = Stands(tree);
                if (there == null)
                {
                    unloaded++;
                    continue;
                }

                bool expected = !_cleared.Contains(tree);
                if (there == true)
                {
                    standing++;
                    stands.Add(tree);
                }
                else
                {
                    gone++;
                }

                string what = there != expected ? (expected ? " is gone" : " still stands")
                    : tree.Blocks && Blocked(tree.Foot) != expected ? (expected ? " stands, but nothing hits it" : " is gone, but its trunk still blocks")
                    : null;
                if (what != null && _said.Add(tree))
                    Wrong(name + (expected && spots.Length > 0 ? " (step 4)" : "") + ": the tree " + Where(tree, spots) + what);
            }

            foreach (Spot spot in spots)
            {
                if (Stands(spot.Over) == null)
                    Wrong(name + ": the ground under the " + spot.Name + " is not loaded");
                if (!_trees.Exists(tree => stands.Contains(tree) && IsWitness(spot.Piece, tree)))
                    Wrong(name + " (step 4): no tree stands 5 to 20 m from the " + spot.Name);
                if (spot.Name == "first truck" && !_trees.Exists(tree => stands.Contains(tree) && OnlyInWorldBox(spot.Piece, tree)))
                    Wrong(name + " (step 4): no tree stands beside the first truck in the box along the world's axes around it");
            }

            Log(name + ": " + gone + " trees gone, " + standing + " stand, " + unloaded + " on ground that is not loaded");
        }

        private bool Loaded(string name, string when, params Spot[] spots)
        {
            foreach (Spot spot in spots)
            {
                if (Stands(spot.Over) != null)
                    continue;

                Wrong(name + ": the ground under the " + spot.Name + " was not loaded " + when);
                return false;
            }

            return true;
        }

        private static string Where(Tree tree, Spot[] spots)
        {
            double nearest = double.MaxValue;
            foreach (Spot spot in spots)
                nearest = Math.Min(nearest, Beside(spot.Piece, tree.Foot));
            return tree.Index.ToString(Invariant) + " of sector " + tree.Sector.ToString("X", Invariant) + (spots.Length == 0 ? "" : ", " + nearest.ToString("0.0", Invariant) + " m beside the piece,");
        }

        // --- a tree and a piece ---------------------------------------------------------

        private static Vector3D InPiece(PlannedPiece piece, Vector3D point)
        {
            Vector3D from = point - piece.World.Translation;
            return new Vector3D(from.Dot(piece.World.Right), from.Dot(piece.World.Up), from.Dot(piece.World.Backward));
        }

        private static double Out(double min, double max, double value)
        {
            return Math.Max(0, Math.Max(min - value, value - max));
        }

        // How far a foot is from the piece's box, seen from above. 0: in it.
        private static double Beside(PlannedPiece piece, Vector3D foot)
        {
            BoundingBox box = piece.Structure.Piece.Grids[0].Box.Value;
            Vector3D local = InPiece(piece, foot);
            double x = Out(box.Min.X, box.Max.X, local.X), z = Out(box.Min.Z, box.Max.Z, local.Z);
            return Math.Sqrt(x * x + z * z);
        }

        // Whether the piece must have the tree cleared. Null: too close to the limit to say.
        private static bool? Expected(PlannedPiece piece, Tree tree)
        {
            BoundingBox box = piece.Structure.Piece.Grids[0].Box.Value;
            Vector3D local = InPiece(piece, tree.Foot);
            if (IsLeft(box, local))
                return false;

            bool cleared = Out(box.Min.X, box.Max.X, local.X) <= ClearedBeside && Out(box.Min.Z, box.Max.Z, local.Z) <= ClearedBeside && Out(box.Min.Y, box.Max.Y, local.Y) <= ClearedAbove;
            return cleared ? true : (bool?)null;
        }

        private static bool IsLeft(BoundingBox box, Vector3D local)
        {
            return Out(box.Min.X, box.Max.X, local.X) >= LeftBeside || Out(box.Min.Z, box.Max.Z, local.Z) >= LeftBeside || Out(box.Min.Y, box.Max.Y, local.Y) >= LeftAbove;
        }

        private static bool IsWitness(PlannedPiece piece, Tree tree)
        {
            double beside = Beside(piece, tree.Foot);
            return beside >= 5 && beside <= 20;
        }

        private int Witnesses(PlannedPiece piece)
        {
            return _trees.FindAll(tree => IsWitness(piece, tree)).Count;
        }

        // --- the ground -----------------------------------------------------------------

        private static List<MyEnvironmentSector> Sectors(Vector3D at, double reach)
        {
            var box = new BoundingBoxD(at - reach, at + reach);
            var found = new List<MyEntity>();
            MyGamePruningStructure.GetAllEntitiesInBox(ref box, found, MyEntityQueryType.Both);
            var sectors = new List<MyEnvironmentSector>();
            foreach (MyEntity entity in found)
            {
                var sector = entity as MyEnvironmentSector;
                if (sector != null && !sector.IsClosed)
                    sectors.Add(sector);
            }

            return sectors;
        }

        private static bool Ready(MyEnvironmentSector sector)
        {
            return sector.DataView != null && sector.HasPhysics;
        }

        private static void EachTree(MyEnvironmentSector sector, Action<int, Vector3D, bool> call)
        {
            MyEnvironmentDataView view = sector.DataView;
            for (int k = 0; k < view.LogicalSectors.Count; k++)
            {
                MyLogicalEnvironmentSectorBase logical = view.LogicalSectors[k];
                int first = view.SectorOffsets[k];
                logical.IterateItems((int i, ref ItemInfo item) =>
                {
                    if (sector.GetEnvironmentalItemDefinitionId(first + i) == "Tree")
                        call(first + i, logical.WorldPos + item.Position, item.ModelIndex >= 0);
                });
            }
        }

        // Null when its ground is not loaded with its collision.
        private static bool? Stands(Tree tree)
        {
            foreach (MyEnvironmentSector sector in Sectors(tree.Foot, 1))
            {
                if (sector.SectorId != tree.Sector || !Ready(sector))
                    continue;

                bool there = false;
                EachTree(sector, (index, foot, stands) => there |= index == tree.Index && stands);
                return there;
            }

            return null;
        }

        // Whether a ray through the place of the trunk hits what the planet's trees are made
        // of. More than one, as a trunk can be thin or lean.
        private bool Blocked(Vector3D foot)
        {
            Vector3D up = Vector3D.Normalize(foot - _middle), one = Vector3D.CalculatePerpendicularVector(up), other = Vector3D.Cross(up, one);
            var hits = new List<IHitInfo>();
            for (int height = 1; height <= 3; height++)
            {
                foreach (Vector3D side in new[] { one, other })
                {
                    Vector3D at = foot + height * up;
                    MyAPIGateway.Physics.CastRay(at - side, at + side, hits);
                    if (hits.Exists(hit => hit.HitEntity is MyEnvironmentSector))
                        return true;
                }
            }

            return false;
        }

        // Waits until the ground here is loaded with its collision, or gone.
        private IEnumerable<string> GroundAt(Vector3D at, bool there)
        {
            int start = _tick;
            while (true)
            {
                List<MyEnvironmentSector> sectors = Sectors(at, 1);
                if (there ? sectors.Count > 0 && sectors.TrueForAll(Ready) : sectors.Count == 0)
                    yield break;
                if (_tick - start > MostTicksForGround)
                {
                    // The steps on loaded ground still tell what else is wrong then.
                    if (there)
                        yield return "the ground was not loaded after " + MostTicksForGround + " ticks";
                    else
                        Wrong("the ground was still loaded " + MostTicksForGround + " ticks after everything on it was removed");
                    yield break;
                }

                yield return null;
            }
        }

        // --- pieces ---------------------------------------------------------------------

        private Spot Named(string name)
        {
            return _spots.Find(spot => spot.Name == name);
        }

        private PlannedPiece Stand(MapFrame frame, StructureDef structure, Vector2D spot, double heading)
        {
            Standing standing = PieceStand.At(_terrain, frame, structure, spot, heading, false);
            return standing.Failure != null ? null
                : new PlannedPiece { Structure = structure, Kind = PieceKind.Anchor, World = standing.World, Spot = spot, Heading = heading, Footprint = standing.Footprint, Bottom = standing.Bottom };
        }

        // Within 60 m of the middle of the place, the nearest first.
        private PlannedPiece DumpsterBy(Func<PlannedPiece, bool> fits)
        {
            var frame = new MapFrame(_terrain, _centre);
            for (int reach = 0; reach <= 60; reach += 5)
            {
                for (int degrees = 0; degrees < 360; degrees += 20)
                {
                    PlannedPiece piece = Stand(frame, _dumpster, reach * Headings.Direction(degrees * Math.PI / 180), 0);
                    if (piece != null && fits(piece))
                        return piece;
                }
            }

            return null;
        }

        private SpawnJob Spawn(SpawnRunner runner, Action ended, params PlannedPiece[] pieces)
        {
            Vector3D at = pieces[0].World.Translation;
            var plan = new ClusterPlan { Site = at, Centre = at, Up = Vector3D.Normalize(at - _middle) };
            foreach (PlannedPiece piece in pieces)
            {
                piece.Parent = plan.Pieces.Count == 0 ? -1 : 0;
                piece.Kind = plan.Pieces.Count == 0 ? PieceKind.Anchor : PieceKind.Scatter;
                plan.Pieces.Add(piece);
            }

            SpawnJob job = runner.Spawn(plan, _founder, done =>
            {
                if (ended != null)
                    ended();
            });
            _jobs.Add(job);
            return job;
        }

        private IEnumerable<string> Arrival(string name)
        {
            int start = _tick;
            while (Mine().Count == 0)
            {
                if (_tick - start > MostTicksToSpawn || _job.State == SpawnState.Failed)
                {
                    yield return name + ": did not come: the job is " + _job.State + ": " + string.Join("; ", _job.Failures);
                    yield break;
                }

                yield return null;
            }
        }

        // Takes away what the last step spawned. Without a dumpster that stays, waits until
        // the ground is gone too.
        private IEnumerable<string> Leave()
        {
            Sweep();
            int start = _tick;
            while (_table.Cluster(_job.Cluster) != null)
            {
                if (_tick - start > MostTicksToSpawn)
                {
                    yield return "cluster " + _job.Cluster + " has not ended " + MostTicksToSpawn + " ticks after its grids went";
                    yield break;
                }

                yield return null;
            }

            if (_keeper.Count > 0)
                yield break;
            foreach (Spot spot in _spots)
            {
                foreach (string step in GroundAt(spot.Over.Foot, false))
                    yield return step;
            }
        }

        private int Blocks()
        {
            int count = 0;
            foreach (IMyCubeGrid grid in Mine())
            {
                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks);
                count += blocks.Count;
            }

            return count;
        }

        // The grids that were not in the world when the case began, but for the dumpster that stays.
        private List<IMyCubeGrid> Mine()
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !_keeper.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            return mine;
        }

        private void Sweep()
        {
            foreach (IMyCubeGrid grid in Mine())
                grid.Close();
        }

        private void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }

        private void Wrong(string line)
        {
            Log("WRONG: " + line);
            _wrong.Add(line);
        }

        // Ends what may still run, so that nothing arrives after the sweep.
        private void CleanUp()
        {
            var steps = new List<Action>();
            foreach (SpawnJob job in _jobs)
            {
                SpawnJob each = job;
                steps.Add(() => each.Cancel());
            }

            steps.Add(() =>
            {
                if (_tracker != null)
                    _tracker.Unload();
            });
            steps.Add(() =>
            {
                if (_runner != null)
                    _runner.Unload();
            });
            steps.Add(() =>
            {
                _keeper.Clear();
                Sweep();
            });
            Calls.Each(steps.Count, i => steps[i]());
        }
    }
}
