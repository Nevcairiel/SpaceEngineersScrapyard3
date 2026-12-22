using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Spawns single structures of the example mod on the test planet through the session's
    /// spawn runner and looks at the grids in the world: where they are, whose they are,
    /// what is left of them, and what becomes of a piece that fails, of one whose prefab
    /// can't be read or of a job that is unloaded. Every grid it made is removed again.
    /// </summary>
    public sealed class PiecesStandTest : IGameTest, IAbandonableGameTest
    {
        private const string LogPrefix = "ScrapyardTests: pieces-stand: ";
        private const string Fence = "(NPC-SY) Fence #01";
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const string Hangar = "(NPC-SY) Hangar #01";
        private const string Bridge = "(NPC-SY) Rail Bridge 1A";
        private const string Harvester = "(NPC-SY) Combine Harvester 01";

        // A piece is in the world long before this, also at the first use of its prefab.
        private const int MostTicksPerSpawn = 900;
        private const double PositionTolerance = 0.01;
        private const double AxisTolerance = 0.001;

        // Around a piece's pivot: what is found there is the piece's.
        private const double Near = 60;
        private const double Apart = 200;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private struct Seen
        {
            public IMyCubeGrid Grid;
            public MatrixD World;
            public bool Static;
            public int Blocks;
        }

        // One structure spawned alone, with what was in the world in the tick its job ended.
        private sealed class Shot
        {
            public StructureDef Structure;
            public ClusterPlan Plan;
            public SpawnJob Job;
            public double Reach;
            public int StartTick, DoneTick;
            public bool Done;
            public List<Seen> Grids;
            /// <summary>The farthest a grid was from its place when the job ended, in metres.</summary>
            public double Off;

            public MatrixD World
            {
                get { return Plan.Pieces[0].World; }
            }
        }

        private readonly HashSet<long> _before = new HashSet<long>();

        // What has to be undone when the case ends, however it ends.
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly List<SpawnRunner> _runners = new List<SpawnRunner>();
        private readonly List<ClusterTracker> _trackers = new List<ClusterTracker>();
        private readonly List<string> _heldNames = new List<string>();
        private PlaceholderPool _held;
        // A block of the truck's prefab that carries a builder while the truck is held.
        private MyObjectBuilder_CubeBlock _marked;
        private long _markedBuilder;
        // Whether the case has a use of the truck's prefab that it still has to end.
        private bool _truckHeld;
        private IEnumerator<string> _run;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private long _founder;
        private int _tick;
        private int _spots;

        public string Name
        {
            get { return "pieces-stand"; }
        }

        public int TimeoutTicks
        {
            get { return 8000 + 2 * MostTicksPerSpawn; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (!_run.MoveNext())
                {
                    context.Message = CleanUp() > 0 ? "grids were left in the world at the end" : null;
                    return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
                }

                if (_run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            CleanUp();
            return GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            var parts = new Func<IEnumerable<string>>[] { FencePart, TruckPart, HarvesterPart, BridgePart, HangarPart, TwicePart, ManyPart, FailurePart, UnreadablePart, FewerPart, UnloadPart };
            foreach (Func<IEnumerable<string>> part in parts)
            {
                foreach (string step in part())
                    yield return step;

                // What a part left is gone before the next looks at the world.
                Sweep();
                yield return null;
                yield return null;
            }
        }

        private string Setup()
        {
            MyPlanet planet = null;
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            if (planet == null)
                return "no planet in the test world";
            if (ScrapyardSession.Spawns == null)
                return "the session has no spawn runner";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            // The first site of the recorded plans.
            _terrain = new PlanetTerrain(planet);
            _frame = new MapFrame(_terrain, planet.WorldMatrix.Translation + Vector3D.Normalize(TestSites.Farm) * planet.AverageRadius);
            return null;
        }

        // --- the parts ----------------------------------------------------------------------

        private IEnumerable<string> FencePart()
        {
            Shot shot = Spawn(ScrapyardSession.Spawns, Structure(Fence), NextSpot(Structure(Fence)));
            while (!shot.Done)
                yield return Waited(shot);

            yield return Stands(shot);
            if (shot.Grids.Count != 1)
                yield return "the fence has " + shot.Grids.Count + " grids";

            IMyCubeGrid grid = shot.Grids[0].Grid;
            if (!grid.IsStatic)
                yield return "the fence is not static";
            if (grid.BigOwners.Count != 0)
                yield return "the fence has an owner though it has no block that can have one";
            if (!((MyCubeGrid)grid).DestructibleBlocks)
                yield return "the fence can't be damaged";
            Took("fence", shot);
        }

        private IEnumerable<string> TruckPart()
        {
            Shot shot = Spawn(ScrapyardSession.Spawns, Structure(Truck), NextSpot(Structure(Truck)));
            while (!shot.Done)
                yield return Waited(shot);

            yield return Stands(shot);
            yield return IsTheTruck(shot);
            Took("truck", shot);
        }

        private IEnumerable<string> HarvesterPart()
        {
            Shot shot = Spawn(ScrapyardSession.Spawns, Structure(Harvester), NextSpot(Structure(Harvester)));
            while (!shot.Done)
                yield return Waited(shot);

            yield return Stands(shot);
            if (shot.Grids.Count != 6)
                yield return "the harvester has " + shot.Grids.Count + " grids, expected 6";
            Took("harvester", shot);

            for (int i = 0; i < 10; i++)
                yield return null;

            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(shot.Grids[0].Grid, GridLinkTypeEnum.Mechanical, group);
            if (group.Count != 6)
                yield return "10 ticks on, " + group.Count + " of the harvester's 6 grids are in one mechanical group";
        }

        private IEnumerable<string> BridgePart()
        {
            Shot shot = Spawn(ScrapyardSession.Spawns, Structure(Bridge), NextSpot(Structure(Bridge)));
            while (!shot.Done)
            {
                // All of a piece's grids come in one tick.
                int there = Around(shot).Count;
                if (there != 0 && there != 18)
                    yield return "in a tick before its job ended, " + there + " of the bridge's 18 grids were in the world";
                yield return Waited(shot);
            }

            yield return Stands(shot);
            if (shot.Grids.Count != 18)
                yield return "the bridge has " + shot.Grids.Count + " grids, expected 18";
            Took("rail bridge", shot);

            // Its landing gears are saved unlocked, as the game exports every prefab, with
            // auto-lock on: what is at their pads they take hold of again. One of the four is
            // named DeleteThisBlock and gone.
            for (int i = 0; i < 60; i++)
                yield return null;

            int gears = 0, locked = 0, onBridge = 0;
            string holds = "";
            foreach (Seen seen in shot.Grids)
            {
                var blocks = new List<IMySlimBlock>();
                seen.Grid.GetBlocks(blocks);
                foreach (IMySlimBlock block in blocks)
                {
                    var gear = block.FatBlock as SpaceEngineers.Game.ModAPI.IMyLandingGear;
                    if (gear == null)
                        continue;

                    gears++;
                    IMyEntity held = gear.GetAttachedEntity();
                    bool own = held is IMyCubeGrid && shot.Grids.Exists(other => other.Grid == held);
                    if (gear.LockMode == SpaceEngineers.Game.ModAPI.Ingame.LandingGearMode.Locked)
                    {
                        locked++;
                        if (own)
                            onBridge++;
                    }

                    holds += " [" + gear.LockMode + ", holds " + (held == null ? "nothing" : own ? "a grid of the bridge" : held is IMyCubeGrid ? "another grid" : held.GetType().Name) + "]";
                }
            }

            Log("rail bridge after 60 ticks: " + locked + " of " + gears + " landing gears locked:" + holds);
            if (gears != 3)
                yield return "the bridge has " + gears + " landing gears, expected 3";
            if (onBridge == 0)
                yield return "60 ticks on, no landing gear of the bridge holds another of its grids";
        }

        private IEnumerable<string> HangarPart()
        {
            Shot shot = Spawn(ScrapyardSession.Spawns, Structure(Hangar), NextSpot(Structure(Hangar)));
            while (!shot.Done)
                yield return Waited(shot);

            yield return Stands(shot);
            Took("hangar", shot);

            Seen main = shot.Grids[0];
            foreach (Seen seen in shot.Grids)
            {
                if (seen.Blocks > main.Blocks)
                    main = seen;
            }

            if (!main.Static)
                yield return "the hangar's main grid is not static";

            for (int i = 0; i < 120; i++)
                yield return null;

            // The blocks named DeleteThisBlock held parts that now hang on nothing.
            if (main.Grid.Closed || main.Grid.MarkedForClose)
                yield return "120 ticks on, the hangar's main grid is gone";
            if (!main.Grid.IsStatic)
                yield return "120 ticks on, the hangar's main grid is no longer static";

            List<Seen> later = Around(shot);
            string text = "hangar after 120 ticks: " + later.Count + " grids (" + shot.Grids.Count + " when it came):";
            foreach (Seen seen in later)
            {
                text += " [" + seen.Blocks + " blocks, " + (seen.Static ? "static" : "dynamic") + ", "
                    + Vector3D.Distance(seen.World.Translation, shot.World.Translation).ToString("0.0", Invariant) + " m from the pivot]";
            }

            Log(text);
        }

        // One prefab used by two jobs at once.
        private IEnumerable<string> TwicePart()
        {
            StructureDef truck = Structure(Truck);

            // Held over both spawns, so that it is the very builders the pieces were made from that are looked at afterwards.
            MyObjectBuilder_CubeGrid[] own = ScrapyardSession.Prefabs.Acquire(Truck);
            if (own == null)
            {
                yield return "the truck's prefab has no grids";
                yield break;
            }

            // As in a prefab saved by a player of this very world: the game drops a builder it does not know.
            var identities = new List<IMyIdentity>();
            MyAPIGateway.Players.GetAllIdentites(identities);
            IMyIdentity player = identities.Find(identity => MyAPIGateway.Players.TryGetSteamId(identity.IdentityId) != 0);
            if (player == null)
            {
                ScrapyardSession.Prefabs.Release(Truck);
                yield return "the test world has no identity with a Steam id";
                yield break;
            }

            // Only terminal blocks are ever taken off the truck, so any other stays.
            _marked = own[0].CubeBlocks.Find(block => !(block is MyObjectBuilder_TerminalBlock));
            _markedBuilder = _marked.BuiltBy;
            _marked.BuiltBy = player.IdentityId;

            Shot first = Spawn(ScrapyardSession.Spawns, truck, NextSpot(truck));
            Shot second = Spawn(ScrapyardSession.Spawns, truck, NextSpot(truck));
            while (!first.Done || !second.Done)
                yield return Waited(first.Done ? second : first);

            yield return Stands(first) ?? Stands(second) ?? IsTheTruck(first) ?? IsTheTruck(second);

            var ids = new HashSet<long>();
            foreach (Shot shot in new[] { first, second })
            {
                var blocks = new List<IMySlimBlock>();
                shot.Grids[0].Grid.GetBlocks(blocks);
                if (!ids.Add(shot.Grids[0].Grid.EntityId))
                    yield return "the two trucks have one entity id";
                foreach (IMySlimBlock block in blocks)
                {
                    if (block.FatBlock != null && !ids.Add(block.FatBlock.EntityId))
                        yield return "a block of one truck has the entity id of another block";
                }
            }

            yield return PlaceholdersFree();

            // The prefab itself is as its file has it.
            MyPrefabDefinition definition = MyDefinitionManager.Static.GetPrefabDefinition(Truck);
            bool same = definition.Initialized && definition.CubeGrids == own;
            int inFile = own[0].CubeBlocks.Count;
            bool kept = _marked.BuiltBy == player.IdentityId;
            Unmark();
            if (!kept)
                yield return "the spawns changed a builder in the truck's prefab";
            if (!same)
                yield return "after two spawns the truck's prefab holds other builders than before";
            if (inFile != truck.Piece.Grids[0].BlocksInFile)
                yield return "after two spawns the truck's prefab has " + inFile + " blocks, its file " + truck.Piece.Grids[0].BlocksInFile;
            Took("two trucks at once, the first", first);
            Took("two trucks at once, the second", second);
        }

        // More pieces at once than there are placeholders free. 25 of the 30
        // are held here, so 35 fences go through the 5 that are left.
        private IEnumerable<string> ManyPart()
        {
            StructureDef fence = Structure(Fence);
            MyObjectBuilder_CubeGrid[] own = ScrapyardSession.Prefabs.Acquire(Fence);
            if (own == null)
            {
                yield return "the fence's prefab has no grids";
                yield break;
            }

            var held = new[] { (MyObjectBuilder_CubeGrid)own[0].Clone() };
            ScrapyardSession.Prefabs.Release(Fence);

            _held = new PlaceholderPool();
            for (int i = 0; i < 25; i++)
                _heldNames.Add(_held.Take(held));
            if (_heldNames.Contains(null))
                yield return "25 placeholders could not be taken before the fences";

            // Buried a little wherever they stand, the panels need no good ground.
            _spots += 20 - _spots % 20;
            Vector2D row = new Vector2D(0, Apart * (_spots / 20));
            _spots += 80;
            var shots = new List<Shot>();
            for (int i = 0; i < 35; i++)
                shots.Add(Spawn(ScrapyardSession.Spawns, fence, row + new Vector2D(20 * i, 0), 8));

            int most = 0;
            for (;;)
            {
                Shot open = shots.Find(shot => !shot.Done);
                if (open == null)
                    break;
                most = Math.Max(most, PlaceholdersTaken() - 25);
                yield return Waited(open);
            }

            int last = 0;
            for (int i = 0; i < shots.Count; i++)
            {
                if (shots[i].Job.State != SpawnState.Done)
                    yield return "fence " + (i + 1) + " of 35: " + string.Join("; ", shots[i].Job.Failures);
                if (shots[i].Grids.Count != 1)
                    yield return "fence " + (i + 1) + " of 35 has " + shots[i].Grids.Count + " grids";
                yield return Stands(shots[i]);
                last = Math.Max(last, shots[i].DoneTick - shots[i].StartTick);
            }

            Log("35 fences through 5 placeholders: the last stood after " + last + " ticks; at most " + most + " placeholders were seen taken in a tick");
            // All five in use at once shows that pieces waited: 35 can't go through 5 otherwise.
            if (most != 5)
                yield return "at most " + most + " placeholders were seen taken by the fences, expected the 5 that were free";

            ReturnHeld();
            yield return PlaceholdersFree();
        }

        // A prefab that is not as it was measured.
        private IEnumerable<string> FailurePart()
        {
            StructureDef truck = Structure(Truck);
            GridMeasure first = truck.Piece.Grids[0];
            var changed = new PieceMeasure { Blocks = truck.Piece.Blocks, Box = truck.Piece.Box, MeasuredBox = truck.Piece.MeasuredBox, HasStatic = truck.Piece.HasStatic };
            changed.Grids.AddRange(truck.Piece.Grids);
            changed.Grids[0] = new GridMeasure
            {
                Static = first.Static,
                ToPiece = first.ToPiece,
                Blocks = first.Blocks,
                BlocksInFile = first.BlocksInFile + 1,
                Removed = first.Removed,
            };

            Shot shot = Spawn(ScrapyardSession.Spawns, truck, NextSpot(truck));
            shot.Plan.Pieces[0].Structure = new StructureDef { Id = truck.Id, Mod = truck.Mod, Prefab = truck.Prefab, Piece = changed };
            while (!shot.Done)
                yield return Waited(shot);

            string expected = truck.Key + ": the prefab '" + Truck + "' is not as it was measured at load (grid 1 has " + first.BlocksInFile + " blocks, "
                + (first.BlocksInFile + 1) + " were measured). Restart the session";
            if (shot.Job.State != SpawnState.Failed || shot.Job.Outcomes[0] != PieceOutcome.Failed)
                yield return "the job of a changed prefab is " + shot.Job.State + ", its piece " + shot.Job.Outcomes[0];
            if (shot.Job.Failures.Count != 1 || shot.Job.Failures[0] != expected)
                yield return "the job of a changed prefab says '" + string.Join("; ", shot.Job.Failures) + "', expected '" + expected + "'";

            for (int i = 0; i < 30; i++)
                yield return null;
            if (Around(shot).Count != 0)
                yield return "a failed piece left " + Around(shot).Count + " grids in the world";
            yield return PlaceholdersFree();
        }

        // A prefab that can't be read: its file is in use, and someone else has unloaded
        // it. The runner writes into a log of the part, as the error is one it asks for. Once the
        // use has ended, the prefab can be read again.
        private IEnumerable<string> UnreadablePart()
        {
            StructureDef truck = Structure(Truck);
            if (ScrapyardSession.Prefabs.Acquire(Truck) == null)
            {
                yield return "the truck's prefab has no grids";
                yield break;
            }

            _truckHeld = true;
            MyPrefabDefinition definition = MyDefinitionManager.Static.GetPrefabDefinition(Truck);
            definition.Unload();
            if (definition.Initialized)
                yield return "the truck's prefab is loaded after its unload";

            var log = new List<string>();
            var tracker = new ClusterTracker(new ClusterTable(), id => false);
            var factory = new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), tracker);
            var runner = new SpawnRunner(factory, factory, tracker, log.Add);
            _trackers.Add(tracker);
            _runners.Add(runner);
            Shot shot = Spawn(runner, truck, NextSpot(truck));
            while (!shot.Done)
            {
                tracker.Update();
                runner.Update();
                yield return Waited(shot);
            }

            string expected = truck.Key + ": the prefab could not be read. Check the server log.";
            if (shot.Job.State != SpawnState.Failed || shot.Job.Failures.Count != 1 || shot.Job.Failures[0] != expected)
                yield return "the job of an unreadable prefab is " + shot.Job.State + " and says '" + string.Join("; ", shot.Job.Failures) + "', expected '" + expected + "'";

            List<string> errors = log.FindAll(line => line.StartsWith("Scrapyard: error: ", StringComparison.Ordinal));
            string head = "Scrapyard: error: making the grids of the prefab '" + Truck + "' failed: ";
            if (errors.Count != 1 || !errors[0].StartsWith(head, StringComparison.Ordinal) || !errors[0].Contains("someone else unloaded it"))
                yield return "for an unreadable prefab the log has the errors '" + string.Join(" / ", errors) + "', expected one that starts '" + head + "' and says that someone else unloaded it";

            for (int i = 0; i < 30; i++)
            {
                tracker.Update();
                runner.Update();
                yield return null;
            }

            if (Around(shot).Count != 0)
                yield return "a piece of an unreadable prefab left " + Around(shot).Count + " grids in the world";
            yield return PlaceholdersFree();
            tracker.Unload();
            runner.Unload();

            LetTruckGo();
            Shot again = Spawn(ScrapyardSession.Spawns, truck, NextSpot(truck));
            while (!again.Done)
                yield return Waited(again);
            yield return Stands(again) ?? IsTheTruck(again);
        }

        // The game creates fewer grids than the piece has. A grid whose blocks
        // are all removed though its measure says one is left stays in the builders, and the
        // game hands back one grid less.
        private IEnumerable<string> FewerPart()
        {
            StructureDef harvester = Structure(Harvester);
            PieceMeasure measure = harvester.Piece;
            int emptied = 0;
            for (int g = 1; g < measure.Grids.Count; g++)
            {
                if (measure.Grids[g].BlocksInFile < measure.Grids[emptied].BlocksInFile)
                    emptied = g;
            }

            GridMeasure small = measure.Grids[emptied];
            var changed = new PieceMeasure { Blocks = measure.Blocks, Box = measure.Box, MeasuredBox = measure.MeasuredBox, HasStatic = measure.HasStatic };
            changed.Grids.AddRange(measure.Grids);
            changed.Grids[emptied] = new GridMeasure { Static = small.Static, ToPiece = small.ToPiece, Blocks = 1, BlocksInFile = small.BlocksInFile };
            for (int b = 0; b < small.BlocksInFile; b++)
                changed.Grids[emptied].Removed.Add(b);

            Shot shot = Spawn(ScrapyardSession.Spawns, harvester, NextSpot(harvester));
            shot.Plan.Pieces[0].Structure = new StructureDef { Id = harvester.Id, Mod = harvester.Mod, Prefab = harvester.Prefab, Piece = changed };
            while (!shot.Done)
                yield return Waited(shot);

            string expected = harvester.Key + ": the game created 5 of its 6 grids";
            if (shot.Job.State != SpawnState.Failed || shot.Job.Failures.Count != 1 || shot.Job.Failures[0] != expected)
                yield return "a piece with an empty grid gave a job that is " + shot.Job.State + " and says '" + string.Join("; ", shot.Job.Failures) + "', expected '" + expected + "'";
            if (shot.Grids.Count != 0)
                yield return "a piece of which the game created too few grids left " + shot.Grids.Count + " of them in the world when its job ended";

            for (int i = 0; i < 30; i++)
                yield return null;
            if (Around(shot).Count != 0)
                yield return "a piece of which the game created too few grids left " + Around(shot).Count + " in the world";
            yield return PlaceholdersFree();
        }

        // The session ends while a job runs. A runner of its own is unloaded
        // at several points of a job: once as soon as the game is spawning the piece, then one
        // to six ticks in, which also catches the piece while its grids are made on a worker.
        // This is a runner unloaded in a running session. When a session really ends, the game
        // first waits for the spawns it has begun (see SpawnRunner.Unload).
        private IEnumerable<string> UnloadPart()
        {
            StructureDef truck = Structure(Truck);
            int duringSpawn = 0;
            for (int updates = 0; updates <= 6; updates++)
            {
                // A table and tracker of its own, unloaded first as the session's is.
                var tracker = new ClusterTracker(new ClusterTable(), id => false);
                var runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), tracker), tracker);
                _trackers.Add(tracker);
                _runners.Add(runner);
                Shot shot = Spawn(runner, truck, NextSpot(truck));

                // The first try waits for the stage that matters most; the others take what they find.
                int updated = 0;
                while (updates == 0 ? PlaceholdersTaken() == 0 && updated < 60 : updated < updates)
                {
                    tracker.Update();
                    runner.Update();
                    updated++;
                    yield return null;
                }

                bool doneBefore = shot.Done;
                int thereBefore = Around(shot).Count;
                bool spawning = !doneBefore && thereBefore == 0 && PlaceholdersTaken() == 1;
                if (spawning)
                    duringSpawn++;
                tracker.Unload();
                runner.Unload();
                for (int i = 0; i < 60; i++)
                {
                    runner.Update();
                    yield return null;
                }

                string when = "unloaded after " + updated + " updates";
                int there = Around(shot).Count;
                Log(when + ": " + (doneBefore ? "the job had ended" : spawning ? "the game was spawning the piece" : "the job was running") + ", " + thereBefore + " grids were in the world then, " + there + " 60 ticks on");
                if (doneBefore)
                {
                    // What the job had finished is the world's.
                    if (there != 1)
                        yield return when + ", when the job had ended: " + there + " grids are in the world, expected the truck";
                }
                else
                {
                    if (shot.Done)
                        yield return when + ": the job's end was still reported";
                    if (there != 0)
                        yield return when + ": " + there + " grids of the job are in the world 60 ticks on";
                }

                yield return PlaceholdersFree();
                Sweep();
                yield return null;
            }

            // Else nothing above has shown that grids arriving after the unload are closed.
            if (duringSpawn == 0)
                yield return "none of the unloads came while the game was spawning the piece";
        }

        // --- helpers ------------------------------------------------------------------------

        private static StructureDef Structure(string prefab)
        {
            foreach (StructureDef structure in ScrapyardSession.Content.Structures.Values)
            {
                if (structure.Prefab == prefab)
                    return structure;
            }

            throw new InvalidOperationException("no structure uses the prefab '" + prefab + "'");
        }

        // The next spot the structure can stand on as the planner would have it: a piece laid
        // into a slope it is not made for is damaged by the ground. Far enough from the last
        // one that a piece's grids are told from another's by where they are.
        private Vector2D NextSpot(StructureDef structure)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                var spot = new Vector2D(Apart * (_spots % 20), Apart * (_spots / 20));
                _spots++;
                Standing standing = PieceStand.At(_terrain, _frame, structure, spot, 0, false);
                if (standing.Failure == null)
                    return spot;
            }

            throw new InvalidOperationException("no spot near the site takes '" + structure.Prefab + "'");
        }

        // Plans the structure as the anchor of a cluster of its own and gives it to the runner.
        private Shot Spawn(SpawnRunner runner, StructureDef structure, Vector2D spot, double reach = Near)
        {
            Standing standing = PieceStand.At(_terrain, _frame, structure, spot, 0, false);
            if (!standing.World.IsValid())
                throw new InvalidOperationException("the ground at spot " + spot + " could not be read");

            var plan = new ClusterPlan { Site = _frame.Origin, Centre = _frame.Origin, Up = _frame.Up };
            plan.Pieces.Add(new PlannedPiece
            {
                Structure = structure,
                Kind = PieceKind.Anchor,
                World = standing.World,
                Spot = spot,
                Footprint = standing.Footprint,
                Bottom = standing.Bottom,
            });

            var shot = new Shot { Structure = structure, Plan = plan, Reach = reach, StartTick = _tick };
            _shots.Add(shot);
            shot.Job = runner.Spawn(plan, _founder, job =>
            {
                shot.Done = true;
                shot.DoneTick = _tick;
                shot.Grids = Around(shot);
            });
            return shot;
        }

        private string Waited(Shot shot)
        {
            return _tick - shot.StartTick > MostTicksPerSpawn ? "the job of '" + shot.Structure.Prefab + "' has not ended after " + MostTicksPerSpawn + " ticks" : null;
        }

        // The grids near the shot's pivot that this case made.
        private List<Seen> Around(Shot shot)
        {
            var found = new List<Seen>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (_before.Contains(entity.EntityId) || entity.MarkedForClose || Vector3D.Distance(entity.WorldMatrix.Translation, shot.World.Translation) > shot.Reach)
                    continue;

                var grid = (IMyCubeGrid)entity;
                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks);
                found.Add(new Seen { Grid = grid, World = grid.WorldMatrix, Static = grid.IsStatic, Blocks = blocks.Count });
            }

            return found;
        }

        // Every grid of the piece that has a block left is where its measure says, as the job's end saw it.
        private static string Stands(Shot shot)
        {
            shot.Off = 0;
            string name = "'" + shot.Structure.Prefab + "'";
            if (shot.Job.State != SpawnState.Done)
                return "the job of " + name + " is " + shot.Job.State + ": " + string.Join("; ", shot.Job.Failures);

            PieceMeasure measure = shot.Structure.Piece;
            var free = new List<Seen>(shot.Grids);
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                GridMeasure grid = measure.Grids[g];
                if (grid.Blocks == 0)
                    continue;

                MatrixD expected = grid.ToPiece * shot.World;
                int at = -1;
                double nearest = double.MaxValue;
                for (int i = 0; i < free.Count; i++)
                {
                    double distance = Vector3D.Distance(free[i].World.Translation, expected.Translation);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        at = i;
                    }
                }

                if (at < 0)
                    return name + ": no grid in the world for grid " + (g + 1) + " of " + measure.Grids.Count + " (" + shot.Grids.Count + " grids came)";

                Seen seen = free[at];
                free.RemoveAt(at);
                double axes = Math.Max(Vector3D.Distance(seen.World.Forward, expected.Forward), Vector3D.Distance(seen.World.Up, expected.Up));
                shot.Off = Math.Max(shot.Off, nearest);
                if (nearest > PositionTolerance || axes > AxisTolerance)
                    return name + ": grid " + (g + 1) + " is " + nearest.ToString("0.0000", Invariant) + " m from its place, its axes off by " + axes.ToString("0.00000", Invariant);
                if (seen.Static != grid.Static)
                    return name + ": grid " + (g + 1) + " is " + (seen.Static ? "" : "not ") + "static, against its measure";
                if (seen.Blocks != grid.Blocks)
                    return name + ": grid " + (g + 1) + " has " + seen.Blocks + " blocks, its measure " + grid.Blocks;
            }

            return free.Count == 0 ? null : name + ": " + free.Count + " more grids came than its measure has";
        }

        private string IsTheTruck(Shot shot)
        {
            if (shot.Grids.Count != 1)
                return "the truck has " + shot.Grids.Count + " grids";

            IMyCubeGrid grid = shot.Grids[0].Grid;
            if (shot.Grids[0].Static)
                return "the truck is static";
            if (!grid.BigOwners.Contains(_founder))
                return "the truck is not owned by the founder of SCRAP";

            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            if (blocks.Count != 509)
                return "the truck has " + blocks.Count + " blocks, expected 509";

            foreach (IMySlimBlock block in blocks)
            {
                // A builder would pay for the wreck from the block budget all NPCs of the world share.
                if (block.BuiltBy != 0)
                    return "a block of the truck was built by " + block.BuiltBy + ", not by nobody";
                if (block.OwnerId != 0 && block.OwnerId != _founder)
                    return "a block of the truck is owned by " + block.OwnerId + ", not by the founder of SCRAP";

                var terminal = block.FatBlock as IMyTerminalBlock;
                if (block.FatBlock is IMyRemoteControl)
                    return "the truck still has a Remote Control";
                if (terminal != null && terminal.CustomName == "DeleteThisBlock")
                    return "the truck still has a block named DeleteThisBlock";
            }

            return null;
        }

        private static int PlaceholdersTaken()
        {
            int taken = 0;
            for (int i = 0; i < PlaceholderPool.Count; i++)
            {
                if (MyDefinitionManager.Static.GetPrefabDefinition(PlaceholderPool.NameOf(i)).Initialized)
                    taken++;
            }

            return taken;
        }

        private static string PlaceholdersFree()
        {
            int taken = PlaceholdersTaken();
            return taken == 0 ? null : taken + " placeholders still hold builders";
        }

        // Puts the truck's prefab back as its file has it and lets go of it.
        private void Unmark()
        {
            if (_marked == null)
                return;

            _marked.BuiltBy = _markedBuilder;
            _marked = null;
            ScrapyardSession.Prefabs.Release(Truck);
        }

        private void LetTruckGo()
        {
            if (!_truckHeld)
                return;

            _truckHeld = false;
            ScrapyardSession.Prefabs.Release(Truck);
        }

        private void ReturnHeld()
        {
            foreach (string name in _heldNames)
            {
                if (name != null)
                    _held.Return(name);
            }

            _heldNames.Clear();
        }

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many grids were left.
        private int CleanUp()
        {
            // First, so that no failure below can leave the mark in the game's prefab.
            Unmark();
            LetTruckGo();
            foreach (Shot shot in _shots)
                shot.Job.Cancel();
            foreach (ClusterTracker tracker in _trackers)
                tracker.Unload();
            foreach (SpawnRunner runner in _runners)
                runner.Unload();
            ReturnHeld();
            return Sweep();
        }

        // Closes every grid that was not in the world when the case began. Returns how many there were.
        private int Sweep()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            int closed = 0;
            foreach (IMyEntity entity in entities)
            {
                if (_before.Contains(entity.EntityId) || entity.MarkedForClose)
                    continue;

                entity.Close();
                closed++;
            }

            return closed;
        }

        private void Took(string what, Shot shot)
        {
            Log(what + ": in the world " + (shot.DoneTick - shot.StartTick) + " ticks after Spawn, " + shot.Grids.Count + " grids, at most "
                + shot.Off.ToString("0.0000", Invariant) + " m from their places");
        }

        private static void Log(string line)
        {
            MyLog.Default.WriteLineAndConsole(LogPrefix + line);
        }
    }
}
