using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Loot;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Library.Utils;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The game's side of the loot, called directly: what <see cref="GameLootWorld"/> lists,
    /// empties and fills on the example's hangar and on blocks the case places on a grid of
    /// its own, and what it answers when a filling throws, when a player has taken the grid,
    /// and when the block is gone, replaced, split off or closing. The hangar is spawned by a
    /// runner and tracker of the case's own; no queue takes part. Every grid it made is
    /// removed again.
    /// </summary>
    public sealed class LootWorldTest : IGameTest
    {
        // The first of the loot cases' two sites, away from the other cases' places;
        // loot-filled spawns there too, after this case has cleared it.
        private static readonly Vector3D Direction = LootCase.FirstSite;

        // The blocks the case places on its own grid. Listed by place: X, then Y, then Z.
        private static readonly Vector3I UnbuiltAt = new Vector3I(0, 1, 4);
        private static readonly Vector3I LowAt = new Vector3I(2, 1, 2);
        private static readonly Vector3I FarAt = new Vector3I(2, 1, 4);
        private static readonly Vector3I HighAt = new Vector3I(2, 2, 0);
        private static readonly Vector3I AssemblerAt = new Vector3I(4, 1, 0);

        private const string Unknown = "ScrapyardTests/NoSuchContainerType";
        private const string Thrown = "the case's handler throws on purpose";
        private const int MostTicksToClose = 60;

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private PlannedPiece _hangar;
        private long _founder;
        private long _player;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private readonly List<MyContainerTypeDefinition> _used = new List<MyContainerTypeDefinition>();

        private GameLootWorld _world;
        private readonly List<string> _lines = new List<string>();

        // The hangar's blocks, and what the prefab gave them.
        private IMySlimBlock _freight2;
        private IMySlimBlock _freight3;
        private IMySlimBlock _turret;
        private string _freight3Prefab;
        private string _turretPrefab;

        // The case's grid and what it placed on it.
        private IMyCubeGrid _placed;
        private IMySlimBlock _unbuilt;
        private IMySlimBlock _assembler;

        public string Name
        {
            get { return "loot-world"; }
        }

        public int TimeoutTicks
        {
            get { return LootCase.MostTicksToSpawn + MostTicksToClose + 300; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                bool more = _run.MoveNext();
                if (_runner != null)
                    _runner.Update();

                if (!more)
                {
                    // Cleared, never disposed: the enumerator waits at no yield now.
                    _run = null;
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

            // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
            // while it waits at a yield.
            _run = null;
            try
            {
                CleanUp();
            }
            catch (Exception e)
            {
                context.Message += "; cleaning up then threw: " + e;
            }

            return GameTestStatus.Failed;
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

            ClusterRecord record = null;
            foreach (string step in LootCase.SpawnHangar(_runner, _table, _frame, _hangar, _founder, () => _tick, _jobs, spawned => record = spawned))
                yield return step;
            if (record == null)
                yield break;

            _freight2 = LootCase.Find(record, LootCase.Freight2At, "CubeBlock", "Freight2");
            _freight3 = LootCase.Find(record, LootCase.Freight3At, "CubeBlock", "Freight3");
            _turret = LootCase.Find(record, LootCase.TurretAt, "InteriorTurret", "LargeInteriorTurret");
            if (_freight2 == null || _freight3 == null || _turret == null)
            {
                yield return "the hangar's grids lack " + (_freight2 == null ? "Freight2 at " + LootCase.Freight2At : _freight3 == null ? "Freight3 at " + LootCase.Freight3At : "the interior turret at " + LootCase.TurretAt);
                yield break;
            }

            _freight3Prefab = LootCase.Contents(LootCase.Inventory(_freight3));
            _turretPrefab = LootCase.Contents(LootCase.Inventory(_turret));

            // In the air above the site, clear of the hangar.
            _placed = LootCase.MakeGrid(_frame.Origin + _frame.Up * 300, _frame.Up, "loot-world placed");
            LootCase.Place(_placed, typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", FarAt);
            LootCase.Place(_placed, typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", HighAt);
            LootCase.Place(_placed, typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", LowAt);
            _assembler = LootCase.Place(_placed, typeof(MyObjectBuilder_Assembler), "LargeAssembler", AssemblerAt);
            _unbuilt = LootCase.Place(_placed, typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", UnbuiltAt, 0.1f);

            var parts = new Func<string>[] { Listing, FillAndEmpty, TwoInventories, NotFunctional, PutBack, ThrowsWhileClearing, ThrowsWhileFilling, Gone, SplitOff, Claim };
            foreach (Func<string> part in parts)
            {
                wrong = part();
                if (wrong != null)
                {
                    yield return wrong;
                    yield break;
                }
            }

            foreach (string step in Closing())
                yield return step;

            if (_lines.Count > 0)
            {
                yield return "the world wrote " + _lines.Count + " lines, expected none: " + string.Join(" | ", _lines);
                yield break;
            }

            // The hangar, the case's grid and what was split off: gone a tick before the end.
            if (_counted)
                LootCase.Sweep(_before);
            yield return null;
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

            var identities = new List<IMyIdentity>();
            MyAPIGateway.Players.GetAllIdentites(identities);
            IMyIdentity player = identities.Find(identity => LootCase.IsPlayer(identity.IdentityId));
            if (player == null)
                return "the test world has no identity with a Steam id";
            _player = player.IdentityId;

            _terrain = new PlanetTerrain(_planet);
            string wrong;
            StructureDef hangar = LootCase.HangarStructure(out wrong);
            if (hangar == null)
                return wrong;
            wrong = LootCase.Site(_planet, _terrain, Direction, hangar, out _frame, out _hangar);
            if (wrong != null)
                return wrong;
            LootCase.Note(Name, "the hangar stands at spot " + _hangar.Spot + " of the site");
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, LootCase.IsPlayer);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            _world = new GameLootWorld(LootCase.IsPlayer, _lines.Add);
            return null;
        }

        // --- the parts ----------------------------------------------------------------------

        // The hangar's three blocks each in its grid's listing, and the placed blocks in the
        // order of their places; an entry already in the list stays first.
        private string Listing()
        {
            var expected = new[] { _freight2, _freight3, _turret };
            var types = new[] { "CubeBlock/Freight2", "CubeBlock/Freight3", "InteriorTurret/LargeInteriorTurret" };
            for (int i = 0; i < expected.Length; i++)
            {
                List<LootBlock> listed;
                string wrong = Listed(expected[i].CubeGrid, out listed);
                if (wrong != null)
                    return "the hangar's listing: " + wrong;

                LootCase.Note(Name, "the listing of grid " + expected[i].CubeGrid.EntityId + ", which holds " + types[i] + ", has " + listed.Count + " blocks");
                LootBlock entry = LootCase.Entry(listed, expected[i].Min);
                if (entry == null)
                    return "the hangar's listing has nothing at " + expected[i].Min + ", where " + types[i] + " is";
                if (entry.Type + "/" + entry.Subtype != types[i] || entry.Grid != expected[i].CubeGrid.EntityId || entry.Block != expected[i].FatBlock.EntityId)
                    return "the hangar's listing has at " + entry.Min + " " + entry.Type + "/" + entry.Subtype + " on grid " + entry.Grid + " with block " + entry.Block
                        + ", expected " + types[i] + " on grid " + expected[i].CubeGrid.EntityId + " with block " + expected[i].FatBlock.EntityId;
            }

            List<LootBlock> placed;
            string wrongPlaced = Listed(_placed, out placed);
            if (wrongPlaced != null)
                return "the placed blocks' listing: " + wrongPlaced;

            var order = new[] { UnbuiltAt, LowAt, FarAt, HighAt, AssemblerAt };
            var placedTypes = new[] { "CargoContainer/LargeBlockSmallContainer", "CargoContainer/LargeBlockSmallContainer", "CargoContainer/LargeBlockSmallContainer", "CargoContainer/LargeBlockSmallContainer", "Assembler/LargeAssembler" };
            var seen = new List<string>();
            foreach (LootBlock block in placed)
                seen.Add(block.Min + " " + block.Type + "/" + block.Subtype);
            bool same = placed.Count == order.Length;
            for (int i = 0; same && i < order.Length; i++)
                same = placed[i].Min == order[i] && placed[i].Type + "/" + placed[i].Subtype == placedTypes[i];
            if (!same)
                return "the placed blocks are listed as " + string.Join(", ", seen) + "; expected the containers at " + UnbuiltAt + ", " + LowAt + ", " + FarAt + ", " + HighAt + " and the assembler at " + AssemblerAt + ", in that order";
            return null;
        }

        // Lists the grid after an entry of the case's own, which must stay first: the rest are
        // every block of the grid with an inventory, sorted, with live, distinct fat block ids.
        private string Listed(IMyCubeGrid grid, out List<LootBlock> listed)
        {
            var first = new LootBlock("Earlier", "", 0, new Vector3I(1000, 1000, 1000), 0);
            var into = new List<LootBlock> { first };
            _world.Blocks(grid.EntityId, into);
            listed = into.GetRange(1, into.Count - 1);
            if (into[0] != first)
                return "the entry that was in the list before is no longer first";

            var slims = new List<IMySlimBlock>();
            grid.GetBlocks(slims, slim => slim.FatBlock != null && slim.FatBlock.HasInventory);
            if (listed.Count != slims.Count)
                return "grid " + grid.EntityId + " has " + slims.Count + " blocks with an inventory, the listing " + listed.Count;

            var ids = new HashSet<long>();
            for (int i = 0; i < listed.Count; i++)
            {
                LootBlock block = listed[i];
                IMyEntity fat = MyAPIGateway.Entities.GetEntityById(block.Block);
                if (block.Block == 0 || fat == null || fat.MarkedForClose || !ids.Add(block.Block) || block.Grid != grid.EntityId)
                    return "the entry at " + block.Min + " has the block id " + block.Block + ", which is 0, not live or listed twice, or the grid " + block.Grid;
                if (i > 0)
                {
                    Vector3I a = listed[i - 1].Min, b = block.Min;
                    if (a.X > b.X || (a.X == b.X && (a.Y > b.Y || (a.Y == b.Y && a.Z >= b.Z))))
                        return "the entries at " + a + " and " + b + " are not in order";
                }
            }

            return null;
        }

        // The block's entry in a fresh listing of its grid, with its fat block's id.
        private LootBlock Fresh(IMySlimBlock slim)
        {
            var listed = new List<LootBlock>();
            _world.Blocks(slim.CubeGrid.EntityId, listed);
            LootBlock entry = LootCase.Entry(listed, slim.Min);
            return entry != null && entry.Block == slim.FatBlock.EntityId ? entry : null;
        }

        // Filled with ice, emptied twice; an unknown type touches nothing, and neither is a
        // block that is not called.
        private string FillAndEmpty()
        {
            LootBlock freight2 = Fresh(_freight2), freight3 = Fresh(_freight3);
            if (freight2 == null || freight3 == null)
                return "a fresh listing lacks Freight2 or Freight3";

            MyInventory inventory = LootCase.Inventory(_freight2);
            LootResult result = _world.Fill(freight2, LootCase.IceType);
            var ice = new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice");
            if (result.Outcome != LootOutcome.Done)
                return "filling Freight2 with ice answered " + Said(result) + ", expected Done";
            LootCase.Note(Name, "Freight2 filled with ice: " + LootCase.Contents(inventory) + "; the prefab gave Freight3 " + _freight3Prefab + " and the turret " + _turretPrefab);
            if (inventory.GetItemAmount(ice) <= 0 || inventory.GetItemAmount(ice) != Total(inventory))
                return "Freight2 filled with ice holds " + LootCase.Contents(inventory) + ", expected ice and nothing else";

            result = _world.Empty(freight2);
            if (result.Outcome != LootOutcome.Done || inventory.GetItems().Count != 0)
                return "emptying Freight2 answered " + Said(result) + " and left " + LootCase.Contents(inventory) + ", expected Done and nothing";
            result = _world.Empty(freight2);
            if (result.Outcome != LootOutcome.Done || inventory.GetItems().Count != 0)
                return "emptying the empty Freight2 answered " + Said(result) + ", expected Done";

            result = _world.Fill(freight3, Unknown);
            string freight3Now = LootCase.Contents(LootCase.Inventory(_freight3));
            if (result.Outcome != LootOutcome.NoContainerType || freight3Now != _freight3Prefab)
                return "filling Freight3 from an unknown type answered " + Said(result) + " and left " + freight3Now + ", expected NoContainerType and " + _freight3Prefab;

            string turretNow = LootCase.Contents(LootCase.Inventory(_turret));
            if (turretNow != _turretPrefab)
                return "the turret, which nothing called for, holds " + turretNow + ", expected what the prefab gave: " + _turretPrefab;
            return null;
        }

        // The assembler's input is emptied and filled, its output kept.
        private string TwoInventories()
        {
            MyInventory input = LootCase.Inventory(_assembler, 0), output = LootCase.Inventory(_assembler, 1);
            var iron = new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Iron");
            var steel = new MyDefinitionId(typeof(MyObjectBuilder_Component), "SteelPlate");
            var ice = new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice");
            input.AddItems(50, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Iron"));
            output.AddItems(20, LootCase.Item(typeof(MyObjectBuilder_Component), "SteelPlate"));
            if (input.GetItemAmount(iron) != 50 || output.GetItemAmount(steel) != 20)
                return "the assembler took " + LootCase.Contents(input) + " into its input and " + LootCase.Contents(output) + " into its output, expected 50 iron ingots and 20 steel plates";
            string outputBefore = LootCase.Contents(output);

            LootBlock assembler = Fresh(_assembler);
            if (assembler == null)
                return "a fresh listing lacks the assembler";
            LootResult result = _world.Empty(assembler);
            if (result.Outcome != LootOutcome.Done || input.GetItems().Count != 0 || LootCase.Contents(output) != outputBefore)
                return "emptying the assembler answered " + Said(result) + ", its input holds " + LootCase.Contents(input) + " and its output " + LootCase.Contents(output) + "; expected Done, nothing and " + outputBefore;

            input.AddItems(50, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Iron"));
            if (input.GetItemAmount(iron) != 50)
                return "the assembler's input did not take the iron ingots again: " + LootCase.Contents(input);
            if (input.CheckConstraint(ice))
                return "the assembler's input takes ice, so the part does not show a fill its constraint refuses";

            result = _world.Fill(assembler, LootCase.IceType);
            if (result.Outcome != LootOutcome.NothingGenerated || input.GetItems().Count != 0 || LootCase.Contents(output) != outputBefore)
                return "filling the assembler with ice answered " + Said(result) + ", its input holds " + LootCase.Contents(input) + " and its output " + LootCase.Contents(output) + "; expected NothingGenerated, nothing and " + outputBefore;
            return null;
        }

        // A container at a tenth of its build is listed and filled.
        private string NotFunctional()
        {
            if (_unbuilt.FatBlock.IsFunctional)
                return "the container placed at a tenth of its build is functional";
            LootBlock unbuilt = Fresh(_unbuilt);
            if (unbuilt == null)
                return "the container placed at a tenth of its build is not listed";

            MyInventory inventory = LootCase.Inventory(_unbuilt);
            LootResult result = _world.Fill(unbuilt, LootCase.IceType);
            if (result.Outcome != LootOutcome.Done || inventory.GetItemAmount(new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice")) <= 0)
                return "filling the unbuilt container with ice answered " + Said(result) + " and left " + LootCase.Contents(inventory) + ", expected Done and ice";
            return null;
        }

        // A handler that puts an item back while the inventory is cleared: neither a fill nor
        // an emptying takes the inventory for empty, and the fill generates nothing. The
        // game raises ContentsChanged after each removal, the volume refreshed, and again
        // inside the handler's own adding, so the handler adds once, when the last removal
        // has left the inventory empty.
        private string PutBack()
        {
            LootBlock unbuilt = Fresh(_unbuilt);
            if (unbuilt == null)
                return "a fresh listing lacks the unbuilt container";
            MyInventory inventory = LootCase.Inventory(_unbuilt);
            if (inventory.GetItems().Count == 0)
                return "the unbuilt container is empty before the part, so its clearing raises nothing";

            var gold = new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Gold");
            bool put = false;
            Action<MyInventoryBase> putBack = changed =>
            {
                if (put || inventory.GetItems().Count > 0)
                    return;
                put = true;
                inventory.AddItems(2, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Gold"));
            };

            const string left = "clearing it left 1 items in it";
            var said = new string[2];
            var held = new string[2];
            inventory.ContentsChanged += putBack;
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    put = false;
                    LootResult result = i == 0 ? _world.Fill(unbuilt, LootCase.IceType) : _world.Empty(unbuilt);
                    said[i] = put && result.Outcome == LootOutcome.Failed && result.Error == left ? null : Said(result) + (put ? "" : ", the handler put nothing back");
                    held[i] = inventory.GetItemAmount(gold) == 2 && inventory.GetItems().Count == 1 ? null : LootCase.Contents(inventory);
                }
            }
            finally
            {
                inventory.ContentsChanged -= putBack;
            }

            for (int i = 0; i < 2; i++)
            {
                string what = i == 0 ? "filling" : "emptying";
                if (said[i] != null)
                    return what + " the container whose handler puts 2 gold ingots back answered " + said[i] + ", expected Failed (" + left + ")";
                if (held[i] != null)
                    return what + " the container whose handler puts 2 gold ingots back left " + held[i] + ", expected the 2 gold ingots alone";
            }

            return null;
        }

        // A handler that throws before the first item is removed: nothing is generated, and
        // every item is still there.
        private string ThrowsWhileClearing()
        {
            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";
            MyInventory inventory = LootCase.Inventory(_freight2);
            LootResult result = _world.Fill(freight2, LootCase.IceType);
            if (result.Outcome != LootOutcome.Done)
                return "filling Freight2 before the throwing handler answered " + Said(result);
            string before = LootCase.Contents(inventory);

            int calls = 0;
            Action<MyInventoryBase> throws = changed =>
            {
                calls++;
                throw new InvalidOperationException(Thrown);
            };
            inventory.BeforeContentsChanged += throws;
            try
            {
                result = _world.Fill(freight2, LootCase.CargoType);
            }
            finally
            {
                inventory.BeforeContentsChanged -= throws;
            }

            if (result.Outcome != LootOutcome.Failed || result.Error == null || !result.Error.StartsWith("clearing it failed, some items may be gone: ", StringComparison.Ordinal) || !result.Error.Contains(Thrown))
                return "a fill whose clearing throws answered " + Said(result) + ", expected Failed with the clearing text";
            if (calls != 1 || LootCase.Contents(inventory) != before)
                return "a fill whose clearing throws called the handler " + calls + " times and left " + LootCase.Contents(inventory) + ", expected once and " + before;
            return null;
        }

        // A handler that throws once the inventory is empty, at the first item the fill adds:
        // the fill fails once, and the type's selection is reset. Under one seed the game's
        // first selection is the kind found first; a fill under that seed selects it, and with
        // it left selected the same seeded selection could not give it again.
        private string ThrowsWhileFilling()
        {
            MyContainerTypeDefinition type = MyDefinitionManager.Static.GetContainerTypeDefinition(LootCase.CargoType);
            if (type == null || type.Items == null || type.Items.Length < 2)
                return "the game has no container type '" + LootCase.CargoType + "' of two kinds or more";
            _used.Add(type);

            int seed = -1;
            MyDefinitionId kind = default(MyDefinitionId);
            for (int candidate = 1; candidate <= 1000 && seed < 0; candidate++)
            {
                MyContainerTypeDefinition.ContainerTypeItem item;
                using (MyRandom.Instance.PushSeed(candidate))
                    item = type.SelectNextRandomItem();
                type.DeselectAll();
                int index = Array.FindIndex(type.Items, each => each.DefinitionId == item.DefinitionId);
                if (index >= 0 && index < type.Items.Length - 1 && item.AmountMin > 0 && string.IsNullOrEmpty(item.Set))
                {
                    seed = candidate;
                    kind = item.DefinitionId;
                }
            }

            if (seed < 0)
                return "no seed up to 1000 selects a kind of '" + LootCase.CargoType + "' that is not the last";

            LootCase.Note(Name, "seed " + seed + " selects " + kind + " first, of " + type.Items.Length + " kinds");

            // Left selected, the kind is not given again under the same seed.
            MyDefinitionId again;
            using (MyRandom.Instance.PushSeed(seed))
                type.SelectNextRandomItem();
            using (MyRandom.Instance.PushSeed(seed))
                again = type.SelectNextRandomItem().DefinitionId;
            type.DeselectAll();
            LootCase.Note(Name, "with it left selected, seed " + seed + " selects " + again);
            if (again == kind)
                return "seed " + seed + " selected " + kind + " again while it was still selected, so the part cannot show the reset";

            LootBlock freight3 = Fresh(_freight3);
            if (freight3 == null)
                return "a fresh listing lacks Freight3";
            MyInventory inventory = LootCase.Inventory(_freight3);
            if (inventory.GetItems().Count == 0)
                return "Freight3 is empty before the fill that throws, so its clearing raises nothing";

            int empty = 0;
            Action<MyInventoryBase> throws = changed =>
            {
                if (inventory.GetItems().Count > 0)
                    return;
                empty++;
                throw new InvalidOperationException(Thrown);
            };
            LootResult result;
            inventory.BeforeContentsChanged += throws;
            try
            {
                using (MyRandom.Instance.PushSeed(seed))
                    result = _world.Fill(freight3, LootCase.CargoType);
            }
            finally
            {
                inventory.BeforeContentsChanged -= throws;
            }

            const string filling = "the inventory was cleared and filling it failed, it may be empty or partly filled: ";
            if (result.Outcome != LootOutcome.Failed || result.Error == null || !result.Error.StartsWith(filling, StringComparison.Ordinal) || !result.Error.Contains(Thrown) || result.Error.Contains("resetting"))
                return "a fill that throws at its first item answered " + Said(result) + ", expected Failed with the filling text alone";
            if (empty != 1 || inventory.GetItems().Count != 0)
                return "a fill that throws at its first item called the handler " + empty + " times on the empty inventory and left " + LootCase.Contents(inventory) + ", expected once and nothing";

            MyDefinitionId after;
            using (MyRandom.Instance.PushSeed(seed))
                after = type.SelectNextRandomItem().DefinitionId;
            type.DeselectAll();
            if (after != kind)
                return "after the fill that threw, seed " + seed + " selects " + after + ", before it " + kind + ": the type's selection was not reset";
            return null;
        }

        // Freight2 removed, then a copy of it at the same place: the old listing finds neither,
        // and a fresh listing finds the copy.
        private string Gone()
        {
            LootBlock old = Fresh(_freight2);
            if (old == null)
                return "a fresh listing lacks Freight2";
            IMyCubeGrid grid = _freight2.CubeGrid;
            MyObjectBuilder_CubeBlock builder = _freight2.GetObjectBuilder(true);
            builder.EntityId = 0;
            grid.RemoveBlock(_freight2, true);
            string wrong = Untouched(old, "Freight2 removed", LootOutcome.Gone);
            if (wrong != null)
                return wrong;

            IMySlimBlock copy = grid.AddBlock(builder, false);
            if (copy == null || copy.Min != LootCase.Freight2At || copy.FatBlock == null || copy.FatBlock.EntityId == 0 || copy.FatBlock.EntityId == old.Block)
                return "the copy of Freight2 is " + (copy == null ? "not placed" : "at " + copy.Min + " with the block id " + (copy.FatBlock == null ? "none" : copy.FatBlock.EntityId.ToString())) + ", expected another block id at " + LootCase.Freight2At;
            _freight2 = copy;
            LootCase.Note(Name, "Freight2 removed (block " + old.Block + ") and its copy placed at the same place: block " + copy.FatBlock.EntityId);

            MyInventory inventory = LootCase.Inventory(copy);
            inventory.Clear();
            inventory.AddItems(7, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Iron"));
            if (inventory.GetItemAmount(new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Iron")) != 7 || inventory.GetItems().Count != 1)
                return "the copy of Freight2 did not take 7 iron ingots alone: it holds " + LootCase.Contents(inventory);
            string known = LootCase.Contents(inventory);
            wrong = Untouched(old, "Freight2 replaced", LootOutcome.Gone);
            if (wrong != null)
                return wrong;
            if (LootCase.Contents(inventory) != known)
                return "the old listing changed the copy of Freight2: it holds " + LootCase.Contents(inventory) + ", expected " + known;

            LootBlock fresh = Fresh(copy);
            if (fresh == null)
                return "a fresh listing lacks the copy of Freight2";
            LootResult result = _world.Empty(fresh);
            if (result.Outcome != LootOutcome.Done || inventory.GetItems().Count != 0)
                return "emptying the copy of Freight2 from a fresh listing answered " + Said(result) + " and left " + LootCase.Contents(inventory);
            return null;
        }

        // Freight3 split off its grid: the block keeps its id on the new grid, the old listing
        // leaves it alone, and a listing of the new grid finds it.
        private string SplitOff()
        {
            LootBlock old = Fresh(_freight3);
            if (old == null)
                return "a fresh listing lacks Freight3";
            MyInventory inventory = LootCase.Inventory(_freight3);
            inventory.AddItems(5, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Nickel"));
            if (inventory.GetItemAmount(new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Nickel")) != 5 || inventory.GetItems().Count != 1)
                return "Freight3 did not take 5 nickel ingots alone before the split: it holds " + LootCase.Contents(inventory);
            string before = LootCase.Contents(inventory);

            IMyCubeGrid grid = _freight3.CubeGrid;
            long gridId = grid.EntityId;
            IMyCubeGrid split = grid.Split(new List<IMySlimBlock> { _freight3 }, true);
            if (split == null || split.EntityId == gridId || split.MarkedForClose)
                return "splitting Freight3 off its grid gave " + (split == null ? "no grid" : "the same grid or one that is closing");
            var original = MyAPIGateway.Entities.GetEntityById(gridId) as IMyCubeGrid;
            if (original == null || original.Closed || original.MarkedForClose)
                return "after Freight3 was split off, its old grid " + gridId + " is " + (original == null ? "not in the world" : "closing");

            var blocks = new List<IMySlimBlock>();
            split.GetBlocks(blocks, slim => slim.FatBlock != null && slim.FatBlock.EntityId == old.Block);
            if (blocks.Count != 1)
                return "the grid split off has no block with Freight3's id " + old.Block;
            IMySlimBlock moved = blocks[0];
            LootCase.Note(Name, "Freight3 split off grid " + grid.EntityId + " onto grid " + split.EntityId + " at " + moved.Min + ", block " + moved.FatBlock.EntityId + " (was " + old.Block + ")");
            string wrong = Untouched(old, "Freight3 split off", LootOutcome.Gone);
            if (wrong != null)
                return wrong;
            if (LootCase.Contents(LootCase.Inventory(moved)) != before)
                return "the old listing changed Freight3 on its new grid: it holds " + LootCase.Contents(LootCase.Inventory(moved)) + ", expected " + before;

            LootBlock found = Fresh(moved);
            if (found == null || found.Grid != split.EntityId)
                return "a listing of the grid split off lacks Freight3";
            return null;
        }

        // A player takes a block of the grid; in the same update, before the case's tracker
        // has heard of it and with nothing having read the owners, nothing is listed or touched.
        private string Claim()
        {
            IMyCubeGrid grid = _freight2.CubeGrid;
            MyCubeBlock owned = null;
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock slim in blocks)
            {
                if (slim.FatBlock != null && slim.FatBlock.OwnerId == _founder && slim.FatBlock.IsFunctional)
                {
                    owned = (MyCubeBlock)slim.FatBlock;
                    break;
                }
            }

            if (owned == null)
                return "Freight2's grid has no functional block that the founder of SCRAP owns";

            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";
            MyInventory inventory = LootCase.Inventory(_freight2);
            inventory.AddItems(3, LootCase.Item(typeof(MyObjectBuilder_Ingot), "Cobalt"));
            if (inventory.GetItemAmount(new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Cobalt")) != 3 || inventory.GetItems().Count != 1)
                return "Freight2 did not take 3 cobalt ingots alone before the claim: it holds " + LootCase.Contents(inventory);
            string before = LootCase.Contents(inventory);

            LootCase.Note(Name, "the block given to the player: " + LootCase.TypeOf(owned.SlimBlock) + " at " + ((IMySlimBlock)owned.SlimBlock).Min);
            owned.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            var listed = new List<LootBlock>();
            _world.Blocks(grid.EntityId, listed);
            if (listed.Count != 0)
                return "the claimed grid's listing has " + listed.Count + " blocks, expected none";
            string wrong = Untouched(freight2, "the grid claimed", LootOutcome.Claimed);
            if (wrong != null)
                return wrong;
            if (LootCase.Contents(inventory) != before)
                return "Freight2 on the claimed grid holds " + LootCase.Contents(inventory) + ", expected " + before;
            return null;
        }

        // The case's grid closed: at once, while it is marked for close, and once it is gone.
        private IEnumerable<string> Closing()
        {
            IMySlimBlock lowSlim = _placed.GetCubeBlock(LowAt);
            LootBlock low = lowSlim == null || lowSlim.FatBlock == null ? null : Fresh(lowSlim);
            if (low == null)
            {
                yield return "a fresh listing of the case's grid lacks the container at " + LowAt;
                yield break;
            }

            long id = _placed.EntityId;
            _placed.Close();
            if (!_placed.MarkedForClose)
            {
                yield return "the case's grid is not marked for close inside its Close()";
                yield break;
            }

            string wrong = ClosedGrid(id, low, "at once");
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            int start = _tick;
            while (MyAPIGateway.Entities.GetEntityById(id) != null)
            {
                if (_tick - start > MostTicksToClose)
                {
                    yield return "the case's grid was still in the world " + MostTicksToClose + " ticks after its Close()";
                    yield break;
                }

                yield return null;
            }

            wrong = ClosedGrid(id, low, "once it was gone");
            if (wrong != null)
                yield return wrong;
        }

        private string ClosedGrid(long id, LootBlock block, string when)
        {
            var listed = new List<LootBlock>();
            _world.Blocks(id, listed);
            if (listed.Count != 0)
                return "the closed grid's listing " + when + " has " + listed.Count + " blocks, expected none";
            return Untouched(block, "the grid closed, " + when, LootOutcome.Gone);
        }

        // Empty and Fill give the answer, AddDatapad false.
        private string Untouched(LootBlock block, string what, LootOutcome expected)
        {
            LootResult emptied = _world.Empty(block);
            LootResult filled = _world.Fill(block, LootCase.IceType);
            bool datapad = _world.AddDatapad(block, "A datapad", "That is not added.");
            if (emptied.Outcome != expected || filled.Outcome != expected || datapad)
                return what + ": emptying answered " + Said(emptied) + ", filling " + Said(filled) + " and the datapad " + datapad + "; expected " + expected + ", " + expected + " and false";
            return null;
        }

        // --- helpers ------------------------------------------------------------------------

        private static string Said(LootResult result)
        {
            return result.Outcome + (result.Error == null ? "" : " (" + result.Error + ")");
        }

        // The amount of every item in the inventory together.
        private static VRage.MyFixedPoint Total(MyInventory inventory)
        {
            VRage.MyFixedPoint total = 0;
            foreach (MyPhysicalInventoryItem item in inventory.GetItems())
                total += item.Amount;
            return total;
        }

        // Ends what may still run, so that nothing arrives after the sweep. Returns how many
        // grids were left. Each step is tried whatever one before it threw; the first
        // exception leaves afterwards.
        private int CleanUp()
        {
            int left = 0;
            var steps = new List<Action>();
            foreach (SpawnJob job in _jobs)
            {
                SpawnJob each = job;
                steps.Add(() => each.Cancel());
            }

            // A fill that threw half way leaves its type half selected.
            foreach (MyContainerTypeDefinition type in _used)
            {
                MyContainerTypeDefinition each = type;
                steps.Add(() => each.DeselectAll());
            }

            _used.Clear();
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
                    left = LootCase.Sweep(_before);
            });
            Calls.Each(steps.Count, i => steps[i]());
            return left;
        }
    }
}
