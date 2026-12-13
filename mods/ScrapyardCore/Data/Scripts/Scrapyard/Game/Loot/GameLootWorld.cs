using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.ModAPI;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game.Tracking;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace Scrapyard.Game.Loot
{
    /// <summary>
    /// The game's side of the loot: lists a grid's blocks that have an inventory, and empties
    /// and fills the first inventory of one of them. Game thread only: filling changes the
    /// container type's shared selection state.
    /// <para>
    /// Nothing is kept between calls, no grid, block or inventory and no answer about owners:
    /// every call finds the grid by its entity id, the block by its place in the grid and the
    /// entity id of its fat block, and asks the grid's owners afresh. A block that was moved
    /// to another grid is not followed there. Within a call the grid comes first, then the
    /// block and its first inventory, then the owners, for a fill then the container type,
    /// and only then is anything changed.
    /// </para>
    /// <para>
    /// The answers are those of <see cref="ILootWorld"/>. A filling that fails writes no line
    /// here: its text goes back in the answer and the queue writes it.
    /// </para>
    /// </summary>
    public sealed class GameLootWorld : ILootWorld
    {
        private readonly Func<long, bool> _isPlayer;
        private readonly Action<string> _log;

        /// <param name="isPlayer">Whether an identity is a player's; the one the tracker gets.</param>
        /// <param name="log">Gets the line of a block that could not be read while listing, whole and with the "Scrapyard: " prefix. Null: the line is lost.</param>
        public GameLootWorld(Func<long, bool> isPlayer, Action<string> log)
        {
            _isPlayer = isPlayer;
            _log = log;
        }

        /// <summary>
        /// Adds the grid's blocks that have an inventory to <paramref name="into"/>, the new
        /// entries sorted by their place, what was in it before left as it was. Nothing for a
        /// grid that is gone, closing or claimed. A block that throws while it is read is left
        /// out with a line; failing to get the grid's blocks or its owners is thrown on.
        /// </summary>
        public void Blocks(long grid, List<LootBlock> into)
        {
            IMyCubeGrid found = Grid(grid);
            if (found == null || ClusterTracker.Claimed(found, _isPlayer))
                return;

            var slims = new List<IMySlimBlock>();
            found.GetBlocks(slims);
            int start = into.Count;
            for (int i = 0; i < slims.Count; i++)
            {
                IMySlimBlock slim = slims[i];
                Vector3I? min = null;
                try
                {
                    min = slim.Min;
                    IMyCubeBlock fat = slim.FatBlock;
                    if (fat == null || fat.Closed || fat.MarkedForClose || !fat.HasInventory)
                        continue;

                    MyDefinitionId id = slim.BlockDefinition.Id;
                    into.Add(new LootBlock(BlockRemoval.TypeName(id.TypeId.ToString()), id.SubtypeName ?? "", grid, min.Value, fat.EntityId));
                }
                catch (Exception e)
                {
                    string where = min.HasValue
                        ? "block at (" + Whole(min.Value.X) + "," + Whole(min.Value.Y) + "," + Whole(min.Value.Z) + ")"
                        : "block " + Whole(i) + " of its listing";
                    Log("Scrapyard: error: loot: grid " + Whole(grid) + ", " + where + ": reading it: " + OneLine(TextOf(e)));
                }
            }

            into.Sort(start, into.Count - start, ByMin.Instance);
        }

        public LootResult Empty(LootBlock block)
        {
            IMyInventory inventory;
            try
            {
                LootOutcome? stop = Find(block, out inventory);
                if (stop.HasValue)
                    return new LootResult(stop.Value);
            }
            catch (Exception e)
            {
                return Failed("looking it up failed, nothing was changed: ", e);
            }

            LootResult? failed = Clear(inventory);
            return failed.HasValue ? failed.Value : new LootResult(LootOutcome.Done);
        }

        public LootResult Fill(LootBlock block, string containerType)
        {
            IMyInventory inventory;
            MyContainerTypeDefinition definition;
            MyInventory game;
            try
            {
                LootOutcome? stop = Find(block, out inventory);
                if (stop.HasValue)
                    return new LootResult(stop.Value);

                // Looked up before anything is cleared: a block whose type is missing keeps
                // what it has.
                definition = MyDefinitionManager.Static.GetContainerTypeDefinition(containerType);
                if (definition == null || definition.Items == null || definition.Items.Length == 0)
                    return new LootResult(LootOutcome.NoContainerType);

                game = inventory as MyInventory;
                if (game == null)
                    return new LootResult(LootOutcome.Failed, "its inventory is no MyInventory, nothing was changed");
            }
            catch (Exception e)
            {
                return Failed("looking it up failed, nothing was changed: ", e);
            }

            // The game adds only what an inventory lacks of an item it drew, so it is emptied
            // first; one that is not empty then is not filled.
            LootResult? failed = Clear(inventory);
            if (failed.HasValue)
                return failed.Value;

            try
            {
                game.GenerateContent(definition);
            }
            catch (Exception e)
            {
                // The game resets the type's selection at the end of a fill: one that threw
                // half way would leave it half selected for every later fill of that type.
                string text = "the inventory was cleared and filling it failed, it may be empty or partly filled: " + TextOf(e);
                try
                {
                    definition.DeselectAll();
                }
                catch (Exception reset)
                {
                    text += "; resetting the container type's selection failed too: " + TextOf(reset);
                }

                return new LootResult(LootOutcome.Failed, text);
            }

            try
            {
                return new LootResult(inventory.ItemCount > 0 ? LootOutcome.Done : LootOutcome.NothingGenerated);
            }
            catch (Exception e)
            {
                return Failed("it was filled, and reading it back failed: ", e);
            }
        }

        /// <summary>
        /// True only when the inventory took the datapad: the game's amount of datapads rose by
        /// one. The inventory is asked first, since adding does not ask its constraint; adding
        /// does not answer, nor does the inventory's answer know of its item slots, hence the
        /// amounts. What the game throws is thrown on.
        /// </summary>
        public bool AddDatapad(LootBlock block, string title, string body)
        {
            IMyInventory inventory;
            if (Find(block, out inventory).HasValue)
                return false;

            var datapad = MyObjectBuilderSerializer.CreateNewObject<MyObjectBuilder_Datapad>("Datapad");
            datapad.Name = title;
            datapad.Data = body;

            // Counts every datapad, whatever its text: right for a rise by one in one call.
            MyDefinitionId id = datapad.GetId();
            if (!inventory.CanItemsBeAdded(1, id))
                return false;

            MyFixedPoint before = inventory.GetItemAmount(id);
            inventory.AddItems(1, datapad);
            return inventory.GetItemAmount(id) - before == 1;
        }

        // Clears the inventory; null when it is empty afterwards, else the failure. The game
        // clears on the server only, and a handler of the inventory's events may put an item
        // back while it is cleared: a clear that left items is no emptying.
        private static LootResult? Clear(IMyInventory inventory)
        {
            try
            {
                inventory.Clear();
            }
            catch (Exception e)
            {
                return Failed("clearing it failed, some items may be gone: ", e);
            }

            int left;
            try
            {
                left = inventory.ItemCount;
            }
            catch (Exception e)
            {
                return Failed("it was cleared, and reading it back failed: ", e);
            }

            if (left > 0)
                return new LootResult(LootOutcome.Failed, "clearing it left " + Whole(left) + " items in it");
            return null;
        }

        // The listed block's first inventory, or why there is none to touch: Gone or Claimed.
        private LootOutcome? Find(LootBlock block, out IMyInventory inventory)
        {
            inventory = null;
            IMyCubeGrid grid = Grid(block.Grid);
            if (grid == null)
                return LootOutcome.Gone;

            // Any cell of a larger block gives that block: its own Min must be the listed one.
            IMySlimBlock slim = grid.GetCubeBlock(block.Min);
            if (slim == null || slim.Min != block.Min)
                return LootOutcome.Gone;

            IMyCubeBlock fat = slim.FatBlock;
            if (fat == null || fat.Closed || fat.MarkedForClose || block.Block == 0 || fat.EntityId != block.Block || fat.CubeGrid != grid)
                return LootOutcome.Gone;
            if (fat.InventoryCount <= 0)
                return LootOutcome.Gone;

            IMyInventory first = fat.GetInventory(0);
            if (first == null)
                return LootOutcome.Gone;

            // Read afresh: a grid whose owners are still to be recalculated does it for this.
            if (ClusterTracker.Claimed(grid, _isPlayer))
                return LootOutcome.Claimed;

            inventory = first;
            return null;
        }

        // The grid by its entity id; null when it is missing, closed or closing.
        private static IMyCubeGrid Grid(long entityId)
        {
            var grid = MyAPIGateway.Entities.GetEntityById(entityId) as IMyCubeGrid;
            if (grid == null || grid.Closed || grid.MarkedForClose)
                return null;
            return grid;
        }

        private static LootResult Failed(string what, Exception e)
        {
            return new LootResult(LootOutcome.Failed, what + TextOf(e));
        }

        // A log that is missing or throws loses the line and nothing else.
        private void Log(string line)
        {
            try
            {
                if (_log != null)
                    _log(line);
            }
            catch (Exception)
            {
            }
        }

        // An exception's whole text. Never throws.
        private static string TextOf(Exception e)
        {
            try
            {
                return e.ToString();
            }
            catch (Exception)
            {
                return e.GetType().Name + " (its text could not be read)";
            }
        }

        // A text as one line: its line breaks become spaces.
        private static string OneLine(string text)
        {
            if (text == null)
                return null;
            return text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        private static string Whole(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        // By Min: X, then Y, then Z.
        private sealed class ByMin : IComparer<LootBlock>
        {
            public static readonly ByMin Instance = new ByMin();

            public int Compare(LootBlock a, LootBlock b)
            {
                if (a.Min.X != b.Min.X)
                    return a.Min.X.CompareTo(b.Min.X);
                if (a.Min.Y != b.Min.Y)
                    return a.Min.Y.CompareTo(b.Min.Y);
                return a.Min.Z.CompareTo(b.Min.Z);
            }
        }
    }
}
