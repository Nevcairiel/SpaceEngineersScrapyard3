using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Weapons;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.ComponentSystem;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// A processing rule that clears inventories, through the measure and the build: the
    /// example's hangar spawned three times at the loot cases' first site by a runner and
    /// tracker of the case's own, with a rule for every block, with one for Freight2 alone,
    /// and with none; each spawn closed and gone before the next. The prefab the game holds
    /// keeps its items throughout. Then the example's harvester with a rule that empties one
    /// of its grids: that one is left out, the others come. Then a grid of the case's own, written by the case, made
    /// once as written and once cleared by the builder's routine: a block with its items in
    /// an aggregate inside an aggregate, an assembler with items in its input and output, a
    /// block with them only in its own field and one with them in both. Each cleared block has
    /// the inventories of the uncleared one, with their limits, flags and constraints, and
    /// takes an item again. No loot queue takes part. Every grid it made is removed again.
    /// </summary>
    public sealed class ProcessingClearsTest : IGameTest, IAbandonableGameTest
    {
        private const string Harvester = "(NPC-SY) Combine Harvester 01";
        private const int MostTicksToClose = 60;
        private const int MostTicksToLeave = 300;

        // The blocks of the case's own grid, on its slab and clear of its armour block at (2,1,0).
        private static readonly Vector3I NestedAt = new Vector3I(0, 1, 0);
        private static readonly Vector3I AssemblerAt = new Vector3I(2, 1, 2);
        private static readonly Vector3I OwnFieldAt = new Vector3I(4, 1, 0);
        private static readonly Vector3I BothAt = new Vector3I(0, 1, 3);

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private long _founder;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();

        // Every grid of the case it has closed, kept until the game has closed it: a grid
        // marked for close is no longer listed among the case's grids, but is not gone yet.
        private readonly List<IMyCubeGrid> _closing = new List<IMyCubeGrid>();

        // The hangar's prefab as the game holds it, held by the case from before its first
        // spawn to its end, and what its three inventories hold there.
        private MyObjectBuilder_CubeGrid[] _held;
        private string _noted;

        // Set once the case's steps have ended: why it failed, or null; and when it began to leave.
        private bool _leaving;
        private string _failure;
        private int _leftAt;

        // What the last sweep while leaving threw; reported only if grids are still left, or
        // could not be listed, at the deadline.
        private string _sweepFailure;

        public string Name
        {
            get { return "processing-clears"; }
        }

        // Four spawns, each closed, the case's grids, and the end.
        public int TimeoutTicks
        {
            get { return 4 * (LootCase.MostTicksToSpawn + MostTicksToClose + 20) + MostTicksToClose + MostTicksToLeave + 100; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            if (!_leaving)
            {
                try
                {
                    if (_tracker != null)
                        _tracker.Update();
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();
                    if (_runner != null)
                        _runner.Update();
                    if (more && _run.Current == null)
                        return GameTestStatus.Running;
                    _failure = more ? _run.Current : null;
                }
                catch (Exception e)
                {
                    _failure = e.ToString();
                }

                // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
                // while it waits at a yield.
                _run = null;
                _leaving = true;
                _leftAt = _tick;
                Close();
                return GameTestStatus.Running;
            }

            if (!Left())
                return GameTestStatus.Running;
            context.Message = _failure;
            return _failure == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // The first stage of leaving, as a failure in the update begins it; once leaving,
        // it has run. The second stage cannot wait here for the grids to close, so the prefab
        // is let go at once, as Left() lets it go at its deadline; once, as there.
        public void Abandon()
        {
            if (!_leaving)
                Close();
            if (_held != null)
            {
                try
                {
                    ScrapyardSession.Prefabs.Release(LootCase.Hangar);
                }
                finally
                {
                    _held = null;
                }
            }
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

            var all = new ProcessingRuleSet();
            all.ClearInventories.Add(new ClearInventoriesRule());
            var freight2 = new ProcessingRuleSet();
            freight2.ClearInventories.Add(new ClearInventoriesRule { Subtype = "Freight2" });

            var spawns = new[]
            {
                new Spawn { Label = "<ClearInventories />", Processing = all, Freight2 = "[]", Freight3 = "[]", Turret = "[]" },
                new Spawn { Label = "<ClearInventories Subtype=\"Freight2\" />", Processing = freight2, Freight2 = "[]", Freight3 = LootCase.Freight3Prefab, Turret = LootCase.TurretPrefab },
                new Spawn { Label = "no clearing", Processing = new ProcessingRuleSet(), Freight2 = LootCase.Freight2Prefab, Freight3 = LootCase.Freight3Prefab, Turret = LootCase.TurretPrefab },
            };

            foreach (Spawn spawn in spawns)
            {
                foreach (string step in SpawnAndClose(spawn))
                    yield return step;
            }

            // A block without its inventory's data gets one of the game's own, which for the
            // turret is smaller and has other flags.
            Spawn uncleared = spawns[spawns.Length - 1];
            LootCase.Note(Name, uncleared.Label + ": " + uncleared.Limits);
            foreach (Spawn spawn in spawns)
            {
                if (spawn.Limits != uncleared.Limits)
                    yield return spawn.Label + ": the hangar has " + spawn.Limits + ", without clearing " + uncleared.Limits;
            }

            foreach (string step in EmptiedGrid())
                yield return step;

            wrong = OwnGrid();
            if (wrong != null)
                yield return wrong;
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

            _counted = true;

            if (_planet == null)
                return "no planet in the test world";
            if (ScrapyardSession.Prefabs == null)
                return "the session has no prefab loader";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);

            // Held before any spawn reads it: a prefab let go would be read anew by the next.
            _held = ScrapyardSession.Prefabs.Acquire(LootCase.Hangar);
            if (_held == null)
                return "the game has no prefab '" + LootCase.Hangar + "' with grids";

            _noted = PrefabItems();
            int turretGrid, turretIndex;
            var turretData = InPrefab(LootCase.TurretAt, out turretGrid, out turretIndex) as MyObjectBuilder_TurretBase;
            LootCase.Note(Name, "the prefab's data: " + _noted + "; the turret's gun base there: "
                + (turretData == null || turretData.GunBase == null ? "none" : turretData.GunBase.RemainingAmmo + " rounds of " + turretData.GunBase.CurrentAmmoMagazineName));
            foreach (Vector3I at in new[] { LootCase.Freight2At, LootCase.Freight3At, LootCase.TurretAt })
            {
                int grid, index;
                MyObjectBuilder_CubeBlock block = InPrefab(at, out grid, out index);
                if (block == null)
                    return "the prefab's data has no block at " + at;
                if (Count(PieceBuilder.Inventories(block)) == 0)
                    return "the prefab's block at " + at + " holds no items in its data: " + _noted;
            }

            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, LootCase.IsPlayer);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            return null;
        }

        // --- the three spawns ---------------------------------------------------------------

        // A hangar with processing rules of the case's own, and what its three inventories hold then.
        private sealed class Spawn
        {
            public string Label;
            public ProcessingRuleSet Processing;
            public string Freight2;
            public string Freight3;
            public string Turret;

            // Seen in the spawn: the inventories of the three blocks, whatever they hold.
            public string Limits;
        }

        // The hangar measured with the spawn's rules and spawned at the site; its three
        // inventories as the spawn expects, the prefab's data as noted; then its grids closed
        // and gone.
        private IEnumerable<string> SpawnAndClose(Spawn spawn)
        {
            string wrong;
            StructureDef structure = LootCase.HangarStructure(spawn.Processing, out wrong);
            if (structure == null)
            {
                yield return wrong;
                yield break;
            }

            wrong = Measured(spawn, structure.Piece);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            PlannedPiece piece;
            wrong = LootCase.Site(_planet, _terrain, TestSites.LootFirst, structure, out _frame, out piece);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            ClusterRecord record = null;
            foreach (string step in LootCase.SpawnHangar(_runner, _table, _frame, piece, _founder, () => _tick, _jobs, spawned => record = spawned))
                yield return step;
            if (record == null)
                yield return "the hangar's job gave no result";

            IMySlimBlock freight2 = LootCase.Find(record, LootCase.Freight2At, "CubeBlock", "Freight2");
            IMySlimBlock freight3 = LootCase.Find(record, LootCase.Freight3At, "CubeBlock", "Freight3");
            IMySlimBlock turret = LootCase.Find(record, LootCase.TurretAt, "InteriorTurret", "LargeInteriorTurret");
            if (freight2 == null || freight3 == null || turret == null)
            {
                yield return "the hangar's grids lack " + (freight2 == null ? "Freight2 at " + LootCase.Freight2At : freight3 == null ? "Freight3 at " + LootCase.Freight3At : "the turret at " + LootCase.TurretAt);
                yield break;
            }

            // Before their contents are read, which needs an inventory.
            spawn.Limits = "Freight2 " + LootCase.Limits(freight2) + ", Freight3 " + LootCase.Limits(freight3) + ", the turret " + LootCase.Limits(turret);
            if (freight2.FatBlock.InventoryCount == 0 || freight3.FatBlock.InventoryCount == 0 || turret.FatBlock.InventoryCount == 0)
            {
                yield return spawn.Label + ": a block of the hangar lost its inventory: " + spawn.Limits;
                yield break;
            }

            string held2 = LootCase.Contents(LootCase.Inventory(freight2));
            string held3 = LootCase.Contents(LootCase.Inventory(freight3));
            string heldTurret = LootCase.Contents(LootCase.Inventory(turret));
            LootCase.Note(Name, spawn.Label + ": Freight2 " + held2 + ", Freight3 " + held3 + ", the turret " + heldTurret + "; " + Gun(turret));
            if (held2 != spawn.Freight2 || held3 != spawn.Freight3 || heldTurret != spawn.Turret)
            {
                yield return spawn.Label + ": Freight2 holds " + held2 + ", Freight3 " + held3 + " and the turret " + heldTurret
                    + ", expected " + spawn.Freight2 + ", " + spawn.Freight3 + " and " + spawn.Turret;
                yield break;
            }

            wrong = (spawn.Freight2 == "[]" ? Takes("Freight2", freight2, 0, typeof(MyObjectBuilder_AmmoMagazine), LootCase.Magazine) : null)
                ?? (spawn.Freight3 == "[]" ? Takes("Freight3", freight3, 0, typeof(MyObjectBuilder_AmmoMagazine), LootCase.Magazine) : null)
                ?? (spawn.Turret == "[]" ? Takes("the turret", turret, 0, typeof(MyObjectBuilder_AmmoMagazine), LootCase.TurretMagazine) : null);
            if (wrong != null)
            {
                yield return spawn.Label + ": " + wrong;
                yield break;
            }

            wrong = PrefabAsNoted("after the build of " + spawn.Label);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // Gone before the next spawn stands at the same spot.
            CloseMine();
            int start = _tick;
            while (Open() > 0)
            {
                if (_tick - start > MostTicksToClose)
                {
                    yield return spawn.Label + ": " + Open() + " of the hangar's grids are not closed " + MostTicksToClose + " ticks after they were told to close";
                    yield break;
                }

                yield return null;
            }
        }

        // A prefab of six grids with a rule that removes the only block of one of them, its
        // wheel: the piece comes with the other five, each in the record under its own index.
        private IEnumerable<string> EmptiedGrid()
        {
            var wheels = new ProcessingRuleSet();
            wheels.RemoveBlocks.Add(new RemoveBlocksRule { Type = "Wheel" });
            string wrong;
            StructureDef structure = LootCase.Structure("EmptiedGrid", Harvester, wheels, out wrong);
            if (structure == null)
            {
                yield return wrong;
                yield break;
            }

            List<GridMeasure> measures = structure.Piece.Grids;
            List<GridMeasure> empty = measures.FindAll(grid => grid.Blocks == 0);
            if (measures.Count != 6 || empty.Count != 1 || empty[0].BlocksInFile != 1 || empty[0].Removed.Count != 1)
            {
                yield return "without its wheel the harvester's measure has " + measures.Count + " grids and " + empty.Count + " without a block, expected 6 and one that had one block";
                yield break;
            }

            int emptied = measures.IndexOf(empty[0]);
            PlannedPiece piece;
            wrong = LootCase.Site(_planet, _terrain, TestSites.LootFirst, structure, out _frame, out piece);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            ClusterRecord record = null;
            foreach (string step in LootCase.SpawnHangar(_runner, _table, _frame, piece, _founder, () => _tick, _jobs, spawned => record = spawned))
                yield return step;

            var seen = new List<int>();
            foreach (TrackedGrid tracked in record.Grids)
            {
                var grid = MyAPIGateway.Entities.GetEntityById(tracked.EntityId) as IMyCubeGrid;
                if (grid == null || grid.MarkedForClose)
                {
                    yield return "grid " + tracked.Grid + " of the harvester without a wheel is not in the world";
                    yield break;
                }

                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks);
                if (blocks.Count != measures[tracked.Grid].Blocks)
                    yield return "grid " + tracked.Grid + " of the harvester without a wheel has " + blocks.Count + " blocks, its measure " + measures[tracked.Grid].Blocks;
                seen.Add(tracked.Grid);
            }

            seen.Sort();
            var expected = new List<int>();
            for (int g = 0; g < measures.Count; g++)
            {
                if (g != emptied)
                    expected.Add(g);
            }

            int mine = LootCase.Mine(_before).Count;
            LootCase.Note(Name, "the harvester without its wheel, grid " + emptied + ": the grids " + string.Join(", ", seen) + " came, " + mine + " are in the world");
            if (string.Join(",", seen) != string.Join(",", expected) || mine != expected.Count)
                yield return "of the harvester without its wheel the grids " + string.Join(", ", seen) + " are tracked and " + mine + " in the world, expected " + string.Join(", ", expected);

            CloseMine();
            int start = _tick;
            while (Open() > 0)
            {
                if (_tick - start > MostTicksToClose)
                {
                    yield return Open() + " of the harvester's grids are not closed " + MostTicksToClose + " ticks after they were told to close";
                    yield break;
                }

                yield return null;
            }
        }

        // The measure lists the blocks to clear: every block of the spawned grids for the rule
        // without a selector, Freight2 alone for its rule, none without one.
        private string Measured(Spawn spawn, PieceMeasure piece)
        {
            int grid2, index2;
            InPrefab(LootCase.Freight2At, out grid2, out index2);
            var lists = new List<string>();
            for (int g = 0; g < piece.Grids.Count; g++)
            {
                GridMeasure grid = piece.Grids[g];
                lists.Add(grid.Cleared.Count + " of " + grid.BlocksInFile);
                bool right;
                if (spawn.Processing.ClearInventories.Count == 0)
                    right = grid.Cleared.Count == 0;
                else if (spawn.Processing.ClearInventories[0].Subtype == null)
                    right = grid.Blocks == 0 ? grid.Cleared.Count == 0 : EveryBlockInOrder(grid);
                else
                    right = g == grid2 ? grid.Cleared.Count == 1 && grid.Cleared[0] == index2 : grid.Cleared.Count == 0;
                if (!right)
                    return spawn.Label + ": grid " + g + " of the measure clears the blocks " + string.Join(",", grid.Cleared) + " of its " + grid.BlocksInFile
                        + (spawn.Processing.ClearInventories.Count > 0 && spawn.Processing.ClearInventories[0].Subtype != null ? ", expected Freight2 alone, block " + index2 + " of grid " + grid2 : "");
            }

            LootCase.Note(Name, spawn.Label + ": the measure clears, by grid, " + string.Join(", ", lists));
            return null;
        }

        private static bool EveryBlockInOrder(GridMeasure grid)
        {
            if (grid.Cleared.Count != grid.BlocksInFile)
                return false;
            for (int i = 0; i < grid.Cleared.Count; i++)
            {
                if (grid.Cleared[i] != i)
                    return false;
            }

            return true;
        }

        // What is seen of a gun after its inventory was cleared, live and in the data the
        // block would be saved with: noted, not asserted.
        private static string Gun(IMySlimBlock turret)
        {
            var gun = turret.FatBlock as IMyGunObject<MyGunBase>;
            var data = turret.FatBlock.GetObjectBuilderCubeBlock() as MyObjectBuilder_TurretBase;
            string live = gun == null || gun.GunBase == null ? "the turret is no gun with a gun base"
                : "the turret's gun has " + gun.GunBase.CurrentAmmo + " rounds loaded of " + gun.GunBase.CurrentAmmoMagazineId.SubtypeName;
            string saved = data == null || data.GunBase == null ? "its data has no gun base"
                : "its data says " + data.GunBase.RemainingAmmo + " rounds of " + data.GunBase.CurrentAmmoMagazineName;
            return live + ", " + saved + ", functional " + turret.FatBlock.IsFunctional;
        }

        // --- the prefab's data ----------------------------------------------------------------

        // The block at that place in the held prefab's grids, with its grid and index, or null.
        private MyObjectBuilder_CubeBlock InPrefab(Vector3I at, out int grid, out int index)
        {
            for (grid = 0; grid < _held.Length; grid++)
            {
                List<MyObjectBuilder_CubeBlock> blocks = _held[grid].CubeBlocks;
                for (index = 0; index < blocks.Count; index++)
                {
                    if ((Vector3I)blocks[index].Min == at)
                        return blocks[index];
                }
            }

            grid = index = -1;
            return null;
        }

        // The items of the three inventories in the held prefab's data.
        private string PrefabItems()
        {
            var text = new StringBuilder();
            string[] names = { "Freight2", "Freight3", "the turret" };
            Vector3I[] places = { LootCase.Freight2At, LootCase.Freight3At, LootCase.TurretAt };
            for (int i = 0; i < names.Length; i++)
            {
                int grid, index;
                MyObjectBuilder_CubeBlock block = InPrefab(places[i], out grid, out index);
                text.Append(i == 0 ? "" : ", ").Append(names[i]).Append(' ').Append(block == null ? "(none)" : Items(PieceBuilder.Inventories(block)));
            }

            return text.ToString();
        }

        private string PrefabAsNoted(string when)
        {
            string now = PrefabItems();
            return now == _noted ? null : when + ", the prefab's data holds " + now + ", expected as noted: " + _noted;
        }

        // Each inventory's items as type, subtype and amount, one bracket per inventory.
        private static string Items(List<MyObjectBuilder_Inventory> inventories)
        {
            var text = new StringBuilder();
            foreach (MyObjectBuilder_Inventory inventory in inventories)
            {
                text.Append('[');
                if (inventory.Items != null)
                {
                    for (int i = 0; i < inventory.Items.Count; i++)
                    {
                        MyObjectBuilder_InventoryItem item = inventory.Items[i];
                        text.Append(i == 0 ? "" : "; ").Append(BlockRemoval.TypeName(item.PhysicalContent.TypeId.ToString())).Append('/')
                            .Append(item.PhysicalContent.SubtypeName).Append(' ').Append(item.Amount.ToString());
                    }
                }

                text.Append(']');
            }

            return inventories.Count == 0 ? "(no inventory)" : text.ToString();
        }

        private static int Count(List<MyObjectBuilder_Inventory> inventories)
        {
            int items = 0;
            foreach (MyObjectBuilder_Inventory inventory in inventories)
                items += inventory.Items == null ? 0 : inventory.Items.Count;
            return items;
        }

        // --- the case's own grid ------------------------------------------------------------

        // One place the case wrote items to, kept by its reference.
        private sealed class WrittenPlace
        {
            public string What;
            public MyObjectBuilder_Inventory Data;
        }

        // The grid written by the case twice, in the air above the site, made as written and
        // made cleared by the builder's routine. Cleared, every place the case wrote items to
        // is empty in the data, and the blocks made from it hold nothing. As written, each
        // inventory holds what the game makes of what was written: else the cleared grid
        // would show nothing.
        private string OwnGrid()
        {
            Vector3D above = _frame.Origin + _frame.Up * 300;
            var writtenPlaces = new List<WrittenPlace>();
            var clearedPlaces = new List<WrittenPlace>();
            MyObjectBuilder_CubeGrid written = Written(above, "processing-clears as written", writtenPlaces);
            MyObjectBuilder_CubeGrid cleared = Written(above + Vector3D.CalculatePerpendicularVector(_frame.Up) * 40, "processing-clears cleared", clearedPlaces);
            foreach (MyObjectBuilder_CubeBlock block in cleared.CubeBlocks)
                PieceBuilder.EmptyInventories(block);

            LootCase.Note(Name, "the case's grid as written: " + DataItems(written) + "; cleared: " + DataItems(cleared));

            // On the data itself, before anything is made of it.
            foreach (WrittenPlace place in clearedPlaces)
            {
                if (place.Data.Items != null && place.Data.Items.Count > 0)
                    return "cleared by the builder's routine, " + place.What + " still holds " + place.Data.Items.Count + " items in the data";
            }

            foreach (WrittenPlace place in writtenPlaces)
            {
                if (place.Data.Items == null || place.Data.Items.Count != 1)
                    return "clearing the one grid's data changed the other's: " + place.What + " holds " + (place.Data.Items == null ? 0 : place.Data.Items.Count) + " items, written with one";
            }

            IMyCubeGrid asWritten = LootCase.Make(written);
            IMyCubeGrid clearedGrid = LootCase.Make(cleared);
            string madeWritten = Held(asWritten);
            string madeCleared = Held(clearedGrid);
            LootCase.Note(Name, "the case's grid made as written holds " + madeWritten + "; made cleared " + madeCleared);

            foreach (Vector3I at in new[] { NestedAt, AssemblerAt, OwnFieldAt, BothAt })
            {
                IMySlimBlock slim = asWritten.GetCubeBlock(at);
                IMySlimBlock emptied = clearedGrid.GetCubeBlock(at);
                if (slim == null || slim.FatBlock == null || emptied == null || emptied.FatBlock == null)
                    return "the case's grids lack the block at " + at + ": as written " + madeWritten + "; cleared " + madeCleared;
                if (ItemsIn(emptied.FatBlock) != 0)
                    return "made cleared, the block at " + at + " still holds items: " + madeCleared;

                string limits = LootCase.Limits(slim);
                string limitsCleared = LootCase.Limits(emptied);
                LootCase.Note(Name, LootCase.TypeOf(slim) + " of the case's grid: " + limits);
                if (limitsCleared != limits)
                    return "made cleared, " + LootCase.TypeOf(slim) + " has " + limitsCleared + ", as written " + limits;
            }

            // The generator is made with its own field, which replaces what its component held.
            var assembler = (IMyProductionBlock)asWritten.GetCubeBlock(AssemblerAt).FatBlock;
            string wrong = Holds("the cargo container", LootCase.Inventory(asWritten.GetCubeBlock(NestedAt)), "[Ingot/Iron 7]")
                ?? Holds("the assembler's input", (MyInventory)assembler.InputInventory, "[Ingot/Iron 50]")
                ?? Holds("the assembler's output", (MyInventory)assembler.OutputInventory, "[Component/SteelPlate 20]")
                ?? Holds("the connector", LootCase.Inventory(asWritten.GetCubeBlock(OwnFieldAt)), "[Ingot/Nickel 5]")
                ?? Holds("the oxygen generator", LootCase.Inventory(asWritten.GetCubeBlock(BothAt)), "[Ore/Ice 200]");
            if (wrong != null)
                return "made as written, " + wrong + ": " + madeWritten;

            wrong = Takes("the cargo container", clearedGrid.GetCubeBlock(NestedAt), 0, typeof(MyObjectBuilder_Ingot), "Iron")
                ?? Takes("the assembler's input", clearedGrid.GetCubeBlock(AssemblerAt), 0, typeof(MyObjectBuilder_Ingot), "Iron")
                ?? Takes("the assembler's output", clearedGrid.GetCubeBlock(AssemblerAt), 1, typeof(MyObjectBuilder_Component), "SteelPlate")
                ?? Takes("the connector", clearedGrid.GetCubeBlock(OwnFieldAt), 0, typeof(MyObjectBuilder_Ingot), "Nickel")
                ?? Takes("the oxygen generator", clearedGrid.GetCubeBlock(BothAt), 0, typeof(MyObjectBuilder_Ore), "Ice");
            return wrong == null ? null : "made cleared, " + wrong;
        }

        // Puts one item into an inventory that was cleared: null when the inventory accepts it
        // and it is then all it holds. Adding alone looks only at the room, not at the constraint.
        private static string Takes(string what, IMySlimBlock slim, int index, Type type, string subtype)
        {
            MyInventory inventory = LootCase.Inventory(slim, index);
            if (!inventory.CanItemsBeAdded(1, new MyDefinitionId(type, subtype)))
                return what + " does not accept " + subtype;
            inventory.AddItems(1, LootCase.Item(type, subtype));
            string expected = "[" + BlockRemoval.TypeName(new MyDefinitionId(type, subtype).TypeId.ToString()) + "/" + subtype + " 1]";
            string held = LootCase.Contents(inventory);
            return held == expected ? null : what + " holds " + held + " after one item was put in, expected " + expected;
        }

        private static string Holds(string what, MyInventory inventory, string expected)
        {
            string held = LootCase.Contents(inventory);
            return held == expected ? null : what + " holds " + held + ", expected " + expected;
        }

        // The slab with the four blocks, as the case writes them; each place it writes items to is kept.
        private MyObjectBuilder_CubeGrid Written(Vector3D at, string name, List<WrittenPlace> places)
        {
            MyObjectBuilder_CubeGrid grid = LootCase.Slab(at, _frame.Up, name);
            grid.CubeBlocks.Add(Nested(places));
            grid.CubeBlocks.Add(Assembler(places));
            grid.CubeBlocks.Add(OwnField(places));
            grid.CubeBlocks.Add(Both(places));
            return grid;
        }

        private static MyObjectBuilder_Inventory Kept(List<WrittenPlace> places, string what, MyObjectBuilder_Inventory inventory)
        {
            places.Add(new WrittenPlace { What = what, Data = inventory });
            return inventory;
        }

        // A cargo container whose items lie in an inventory in an aggregate in an aggregate.
        private static MyObjectBuilder_CubeBlock Nested(List<WrittenPlace> places)
        {
            MyObjectBuilder_CubeBlock block = LootCase.Block(typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", NestedAt);
            var inner = new MyObjectBuilder_InventoryAggregate { InventoryId = "Inventory", Inventories = new List<MyObjectBuilder_InventoryBase>() };
            inner.Inventories.Add(Kept(places, "the cargo container's inventory inside two aggregates",
                Inventory(MyInventoryFlags.CanReceive | MyInventoryFlags.CanSend, Item(typeof(MyObjectBuilder_Ingot), "Iron", 7))));
            var outer = new MyObjectBuilder_InventoryAggregate { InventoryId = "Inventory", Inventories = new List<MyObjectBuilder_InventoryBase>() };
            outer.Inventories.Add(inner);
            block.ComponentContainer = Container(outer);
            return block;
        }

        // An assembler with its input and output in an aggregate, as the game saves one.
        private static MyObjectBuilder_CubeBlock Assembler(List<WrittenPlace> places)
        {
            MyObjectBuilder_CubeBlock block = LootCase.Block(typeof(MyObjectBuilder_Assembler), "LargeAssembler", AssemblerAt);
            var aggregate = new MyObjectBuilder_InventoryAggregate { InventoryId = "Inventory", Inventories = new List<MyObjectBuilder_InventoryBase>() };
            aggregate.Inventories.Add(Kept(places, "the assembler's input", Inventory(MyInventoryFlags.CanReceive, Item(typeof(MyObjectBuilder_Ingot), "Iron", 50))));
            aggregate.Inventories.Add(Kept(places, "the assembler's output", Inventory(MyInventoryFlags.CanSend, Item(typeof(MyObjectBuilder_Component), "SteelPlate", 20))));
            block.ComponentContainer = Container(aggregate);
            return block;
        }

        // A connector with its items only in its own field, no component container.
        private static MyObjectBuilder_CubeBlock OwnField(List<WrittenPlace> places)
        {
            var block = (MyObjectBuilder_ShipConnector)LootCase.Block(typeof(MyObjectBuilder_ShipConnector), "Connector", OwnFieldAt);
            block.ComponentContainer = null;
            block.Inventory = Kept(places, "the connector's own field", Inventory(MyInventoryFlags.CanReceive | MyInventoryFlags.CanSend, Item(typeof(MyObjectBuilder_Ingot), "Nickel", 5)));
            return block;
        }

        // An oxygen generator with ice in its component container and other ice in its own field.
        private static MyObjectBuilder_CubeBlock Both(List<WrittenPlace> places)
        {
            var block = (MyObjectBuilder_OxygenGenerator)LootCase.Block(typeof(MyObjectBuilder_OxygenGenerator), "", BothAt);
            block.ComponentContainer = Container(Kept(places, "the oxygen generator's component", Inventory(MyInventoryFlags.CanReceive, Item(typeof(MyObjectBuilder_Ore), "Ice", 100))));
            block.Inventory = Kept(places, "the oxygen generator's own field", Inventory(MyInventoryFlags.CanReceive, Item(typeof(MyObjectBuilder_Ore), "Ice", 200)));
            return block;
        }

        private static MyObjectBuilder_ComponentContainer Container(MyObjectBuilder_InventoryBase inventory)
        {
            var container = new MyObjectBuilder_ComponentContainer { Components = new List<MyObjectBuilder_ComponentContainer.ComponentData>() };
            container.Components.Add(new MyObjectBuilder_ComponentContainer.ComponentData { TypeId = "MyInventoryBase", Component = inventory });
            return container;
        }

        private static MyObjectBuilder_Inventory Inventory(MyInventoryFlags flags, MyObjectBuilder_InventoryItem item)
        {
            var inventory = new MyObjectBuilder_Inventory { InventoryFlags = flags, nextItemId = 1, Items = new List<MyObjectBuilder_InventoryItem>() };
            inventory.Items.Add(item);
            return inventory;
        }

        private static MyObjectBuilder_InventoryItem Item(Type type, string subtype, int amount)
        {
            return new MyObjectBuilder_InventoryItem { Amount = amount, PhysicalContent = LootCase.Item(type, subtype), ItemId = 0 };
        }

        // The items in the data of the grid's four blocks, by place.
        private static string DataItems(MyObjectBuilder_CubeGrid grid)
        {
            var text = new List<string>();
            foreach (MyObjectBuilder_CubeBlock block in grid.CubeBlocks)
            {
                List<MyObjectBuilder_Inventory> inventories = PieceBuilder.Inventories(block);
                if (inventories.Count > 0)
                    text.Add(BlockRemoval.TypeName(block.TypeId.ToString()) + "/" + block.SubtypeName + " at " + (Vector3I)block.Min + " " + Items(inventories));
            }

            return string.Join(", ", text);
        }

        // What the made grid's four blocks hold, every inventory of each.
        private static string Held(IMyCubeGrid grid)
        {
            var text = new List<string>();
            foreach (Vector3I at in new[] { NestedAt, AssemblerAt, OwnFieldAt, BothAt })
            {
                IMySlimBlock slim = grid.GetCubeBlock(at);
                if (slim == null || slim.FatBlock == null)
                {
                    text.Add("nothing at " + at);
                    continue;
                }

                var inventories = new StringBuilder();
                for (int i = 0; i < slim.FatBlock.InventoryCount; i++)
                    inventories.Append(LootCase.Contents(LootCase.Inventory(slim, i)));
                text.Add(LootCase.TypeOf(slim) + " " + (inventories.Length == 0 ? "(no inventory)" : inventories.ToString()));
            }

            return string.Join(", ", text);
        }

        private static int ItemsIn(IMyCubeBlock block)
        {
            int items = 0;
            for (int i = 0; i < block.InventoryCount; i++)
                items += block.GetInventory(i).ItemCount;
            return items;
        }

        // --- the end ------------------------------------------------------------------------

        // Ends what may still run and closes the case's grids, each step whatever one before
        // it threw; the grids are swept again while the case leaves.
        private void Close()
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
                if (_counted)
                    CloseMine();
            });
            try
            {
                Calls.Each(steps.Count, i => steps[i]());
            }
            catch (Exception e)
            {
                Fail("closing the case's grids threw: " + e);
            }
        }

        // The case's grids that are not marked for close yet, kept and closed, each whatever
        // a close before it threw.
        private void CloseMine()
        {
            List<IMyCubeGrid> mine = LootCase.Mine(_before);
            foreach (IMyCubeGrid grid in mine)
            {
                if (!_closing.Contains(grid))
                    _closing.Add(grid);
            }

            Calls.Each(mine.Count, i => mine[i].Close());
        }

        // How many of the case's grids are not closed yet: kept ones the game has not closed,
        // and any not marked for close.
        private int Open()
        {
            int open = _closing.FindAll(grid => !grid.Closed).Count;
            foreach (IMyCubeGrid grid in LootCase.Mine(_before))
            {
                if (!_closing.Contains(grid))
                    open++;
            }

            return open;
        }

        // True once the case has left: every grid of its own closed, then the prefab's data
        // checked against what was noted and the prefab let go. While grids are left, or
        // they could not be listed, those not marked for close are closed again each tick. At
        // the deadline the case fails with what is left, and the prefab is let go all the same.
        private bool Left()
        {
            int grids = 0;
            try
            {
                _sweepFailure = null;
                if (_counted)
                {
                    CloseMine();
                    grids = Open();
                }
            }
            catch (Exception e)
            {
                _sweepFailure = e.ToString();
                grids = -1;
            }

            if (grids != 0)
            {
                if (_tick - _leftAt <= MostTicksToLeave)
                    return false;
                Fail(MostTicksToLeave + " ticks after the case began to leave, " + (grids < 0 ? "the case's grids could not be listed and swept" : grids + " grids of the case were not closed")
                    + (_sweepFailure == null ? "" : " (the last sweep threw: " + _sweepFailure + ")"));
            }

            if (_held != null)
            {
                try
                {
                    string wrong = _noted == null ? null : PrefabAsNoted("at the case's end");
                    if (wrong != null)
                        Fail(wrong);
                }
                catch (Exception e)
                {
                    Fail("reading the prefab's data at the end threw: " + e);
                }

                try
                {
                    ScrapyardSession.Prefabs.Release(LootCase.Hangar);
                }
                catch (Exception e)
                {
                    Fail("letting the prefab go threw: " + e);
                }

                _held = null;
            }

            return true;
        }

        private void Fail(string why)
        {
            _failure = _failure == null ? why : _failure + "; " + why;
        }
    }
}
