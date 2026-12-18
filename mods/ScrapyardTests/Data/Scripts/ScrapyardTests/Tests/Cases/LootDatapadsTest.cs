using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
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
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The datapads <see cref="GameLootWorld"/> adds: their text read back, how equal and
    /// different ones stack, the game's limits and the mod's beside them, a story of the
    /// mod's most bytes, and three inventories that do not take one: full, refusing it, and
    /// with every item slot taken. On the example's hangar, spawned by a runner and tracker
    /// of the case's own, and on blocks placed on a grid of the case's own; no queue takes
    /// part. Every grid it made is removed again.
    /// </summary>
    public sealed class LootDatapadsTest : IGameTest, IAbandonableGameTest
    {
        // The second of the loot cases' two sites, away from the other cases' places;
        // loot-filled spawns there too, after this case has cleared it.
        private static readonly Vector3D Direction = TestSites.LootSecond;

        private static readonly Vector3I AssemblerAt = new Vector3I(4, 1, 0);
        private static readonly Vector3I SlotsAt = new Vector3I(0, 1, 2);

        private const string Title = "Tag 41 – Grüße aus Öd";

        // What the game's data keeps of a datapad, in UTF-16 units (MyObjectBuilder_Datapad).
        private const int GameBodyLimit = 1000;
        private const int GameTitleLimit = 250;

        // The items that fill the item slots, one stack each.
        private static readonly string[] Ores = { "Stone", "Iron", "Nickel", "Cobalt", "Magnesium", "Silicon", "Silver", "Gold", "Platinum", "Uranium", "Ice", "Scrap" };
        private static readonly string[] Ingots = { "Stone", "Iron", "Nickel", "Cobalt", "Magnesium", "Silicon", "Silver", "Gold", "Platinum", "Uranium" };

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private PlannedPiece _hangar;
        private long _founder;
        private int _tick;

        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();

        private GameLootWorld _world;
        private readonly List<string> _lines = new List<string>();

        private IMySlimBlock _freight2;
        private IMySlimBlock _freight3;
        private IMyCubeGrid _placed;
        private IMySlimBlock _assembler;
        private IMySlimBlock _slots;

        private readonly MyDefinitionId _datapad = new MyDefinitionId(typeof(MyObjectBuilder_Datapad), "Datapad");

        public string Name
        {
            get { return "loot-datapads"; }
        }

        public int TimeoutTicks
        {
            get { return LootCase.MostTicksToSpawn + 300; }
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

            ClusterRecord record = null;
            foreach (string step in LootCase.SpawnHangar(_runner, _table, _frame, _hangar, _founder, () => _tick, _jobs, spawned => record = spawned))
                yield return step;
            if (record == null)
                yield return "the hangar's job gave no result";

            _freight2 = LootCase.Find(record, LootCase.Freight2At, "CubeBlock", "Freight2");
            _freight3 = LootCase.Find(record, LootCase.Freight3At, "CubeBlock", "Freight3");
            if (_freight2 == null || _freight3 == null)
            {
                yield return "the hangar's grids lack " + (_freight2 == null ? "Freight2 at " + LootCase.Freight2At : "Freight3 at " + LootCase.Freight3At);
                yield break;
            }

            _placed = LootCase.MakeGrid(_frame.Origin + _frame.Up * 300, _frame.Up, "loot-datapads placed");
            _assembler = LootCase.Place(_placed, typeof(MyObjectBuilder_Assembler), "LargeAssembler", AssemblerAt);
            _slots = LootCase.Place(_placed, typeof(MyObjectBuilder_CargoContainer), "LargeBlockSmallContainer", SlotsAt);

            var parts = new Func<string>[] { ReadBack, Stacks, Limits, LargestStory, Full, Refused, SlotsTaken };
            foreach (Func<string> part in parts)
            {
                wrong = part();
                if (wrong != null)
                {
                    yield return wrong;
                    yield break;
                }
            }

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

        // A title and a body of several paragraphs come back character for character.
        private string ReadBack()
        {
            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";
            string body = Body();
            if (!_world.AddDatapad(freight2, Title, body))
                return "adding a datapad to Freight2 answered false";

            MyInventory inventory = LootCase.Inventory(_freight2);
            List<MyPhysicalInventoryItem> pads = Datapads(inventory, Title);
            if (pads.Count != 1 || pads[0].Amount != 1)
                return "Freight2 holds " + LootCase.Contents(inventory) + ", expected one datapad titled '" + Title + "'";
            var pad = (MyObjectBuilder_Datapad)pads[0].Content;
            if (pad.Data != body)
                return "the datapad's text came back as " + Compare(body, pad.Data);
            return null;
        }

        // Two equal datapads make one stack of two; two different ones two stacks.
        private string Stacks()
        {
            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";
            MyInventory inventory = LootCase.Inventory(_freight2);

            bool first = _world.AddDatapad(freight2, "Twice", "The same text.");
            bool second = _world.AddDatapad(freight2, "Twice", "The same text.");
            List<MyPhysicalInventoryItem> twice = Datapads(inventory, "Twice");
            if (!first || !second || twice.Count != 1 || twice[0].Amount != 2)
                return "two equal datapads answered " + first + " and " + second + " and left " + LootCase.Contents(inventory) + ", expected true, true and one stack of two";

            bool one = _world.AddDatapad(freight2, "Apart", "The first text.");
            bool other = _world.AddDatapad(freight2, "Apart", "The second text.");
            List<MyPhysicalInventoryItem> apart = Datapads(inventory, "Apart");
            var texts = new List<string>();
            foreach (MyPhysicalInventoryItem item in apart)
                texts.Add(((MyObjectBuilder_Datapad)item.Content).Data + " x" + item.Amount);
            texts.Sort(StringComparer.Ordinal);
            if (!one || !other || apart.Count != 2 || texts[0] != "The first text. x1" || texts[1] != "The second text. x1")
                return "two datapads with different texts answered " + one + " and " + other + " and left " + LootCase.Contents(inventory) + ", expected true, true and two stacks of one, each with its text";
            return null;
        }

        // The game keeps a text of 1000 UTF-16 units and a title of 250, and cuts at them;
        // the mod's own limits are named beside them and held to them.
        private string Limits()
        {
            if (MyObjectBuilder_Datapad.DATA_CHAR_LIMIT != GameBodyLimit || MyObjectBuilder_Datapad.NAME_CHAR_LIMIT != GameTitleLimit)
                return "the game's datapad limits are " + MyObjectBuilder_Datapad.DATA_CHAR_LIMIT + " for the text and " + MyObjectBuilder_Datapad.NAME_CHAR_LIMIT + " for the title, expected "
                    + GameBodyLimit + " and " + GameTitleLimit;
            if (DatapadText.MaxBodyLength != MyObjectBuilder_Datapad.DATA_CHAR_LIMIT - 1 || DatapadText.MaxTitleLength != MyObjectBuilder_Datapad.NAME_CHAR_LIMIT)
                return "the mod's datapad limits are " + DatapadText.MaxBodyLength + " for the text and " + DatapadText.MaxTitleLength + " for the title, expected one below the game's "
                    + MyObjectBuilder_Datapad.DATA_CHAR_LIMIT + " and the game's " + MyObjectBuilder_Datapad.NAME_CHAR_LIMIT;
            LootCase.Note(Name, "the game keeps a datapad text of " + MyObjectBuilder_Datapad.DATA_CHAR_LIMIT + " UTF-16 units and a title of " + MyObjectBuilder_Datapad.NAME_CHAR_LIMIT
                + "; a datapad of the mod may have a text of " + DatapadText.MaxBodyLength + ", a title of " + DatapadText.MaxTitleLength + " and " + DatapadText.MaxBytes + " bytes of UTF-8 together");

            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";
            string title = Text('T', GameTitleLimit + 1);
            string body = Text('B', GameBodyLimit + 1);
            if (!_world.AddDatapad(freight2, title, body))
                return "adding the datapad over both limits answered false";

            MyInventory inventory = LootCase.Inventory(_freight2);
            List<MyPhysicalInventoryItem> pads = Datapads(inventory, title.Substring(0, GameTitleLimit));
            if (pads.Count != 1)
                return "Freight2 holds " + LootCase.Contents(inventory) + ", expected one datapad titled with the first " + GameTitleLimit + " characters of a title of " + title.Length;
            var pad = (MyObjectBuilder_Datapad)pads[0].Content;
            if (pad.Data != body.Substring(0, GameBodyLimit))
                return "a text of " + body.Length + " characters came back as " + Compare(body.Substring(0, GameBodyLimit), pad.Data);
            return null;
        }

        // A story of exactly the mod's most bytes, with letters of one, two and three bytes,
        // comes back whole.
        private string LargestStory()
        {
            LootBlock freight2 = Fresh(_freight2);
            if (freight2 == null)
                return "a fresh listing lacks Freight2";

            const string Title900 = "Tag 900 – Grüße aus 東京";
            const string More = "Öl und 界. ";
            var body = new StringBuilder(Body()).Append("\n\n");
            while (Encoding.UTF8.GetByteCount(Title900) + Encoding.UTF8.GetByteCount(body.ToString() + More) <= DatapadText.MaxBytes)
                body.Append(More);
            while (Encoding.UTF8.GetByteCount(Title900) + Encoding.UTF8.GetByteCount(body.ToString()) < DatapadText.MaxBytes)
                body.Append('.');
            string text = body.ToString();
            int bytes = Encoding.UTF8.GetByteCount(Title900) + Encoding.UTF8.GetByteCount(text);
            if (bytes != DatapadText.MaxBytes || text.Length > DatapadText.MaxBodyLength || DatapadText.HasSurrogate(text))
                return "the case's story of " + bytes + " bytes and " + text.Length + " UTF-16 units is not one the content would take at its limit of " + DatapadText.MaxBytes + " bytes";
            LootCase.Note(Name, "a story of " + bytes + " bytes: a title of " + Title900.Length + " UTF-16 units and a text of " + text.Length);

            if (!_world.AddDatapad(freight2, Title900, text))
                return "adding the story of " + bytes + " bytes answered false";
            MyInventory inventory = LootCase.Inventory(_freight2);
            List<MyPhysicalInventoryItem> pads = Datapads(inventory, Title900);
            if (pads.Count != 1 || pads[0].Amount != 1)
                return "Freight2 holds " + LootCase.Contents(inventory) + ", expected one datapad titled '" + Title900 + "'";
            var pad = (MyObjectBuilder_Datapad)pads[0].Content;
            if (pad.Data != text)
                return "the story of " + bytes + " bytes came back as " + Compare(text, pad.Data);
            return null;
        }

        // Freight3 filled with stone to what fits takes no datapad.
        private string Full()
        {
            LootBlock freight3 = Fresh(_freight3);
            if (freight3 == null)
                return "a fresh listing lacks Freight3";
            MyInventory inventory = LootCase.Inventory(_freight3);
            inventory.Clear();
            var stone = new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Stone");
            inventory.AddItems(inventory.ComputeAmountThatFits(stone), LootCase.Item(typeof(MyObjectBuilder_Ore), "Stone"));
            LootCase.Note(Name, "Freight3 filled with stone: " + LootCase.Contents(inventory) + ", " + inventory.CurrentVolume + " of " + inventory.MaxVolume + " m³; a datapad fits " + inventory.ComputeAmountThatFits(_datapad) + " times");
            if (inventory.GetItemAmount(stone) <= 0 || inventory.CanItemsBeAdded(1, _datapad))
                return "Freight3 filled with stone holds " + LootCase.Contents(inventory) + " and still takes a datapad, so the part does not show a full inventory";
            return Refusal(freight3, inventory, "the full Freight3");
        }

        // The assembler's input has room and refuses a datapad.
        private string Refused()
        {
            LootBlock assembler = Fresh(_assembler);
            if (assembler == null)
                return "a fresh listing lacks the assembler";
            MyInventory input = LootCase.Inventory(_assembler, 0);
            if (input.CurrentVolume >= input.MaxVolume || input.CheckConstraint(_datapad) || input.CanItemsBeAdded(1, _datapad))
                return "the assembler's input holds " + LootCase.Contents(input) + " and " + (input.CheckConstraint(_datapad) ? "takes" : "refuses") + " a datapad, so the part does not show a refusal by its constraint";
            string output = LootCase.Contents(LootCase.Inventory(_assembler, 1));
            string wrong = Refusal(assembler, input, "the assembler's input");
            if (wrong == null && LootCase.Contents(LootCase.Inventory(_assembler, 1)) != output)
                wrong = "the assembler's output changed: it holds " + LootCase.Contents(LootCase.Inventory(_assembler, 1)) + ", expected " + output;
            return wrong;
        }

        // A container with room, and every item slot taken: the inventory says it takes the
        // datapad, adding it adds nothing.
        private string SlotsTaken()
        {
            LootBlock slots = Fresh(_slots);
            if (slots == null)
                return "a fresh listing lacks the container for the slots";
            MyInventory inventory = LootCase.Inventory(_slots);
            MyObjectBuilder_Inventory builder = inventory.GetObjectBuilder();
            builder.Items.Clear();
            builder.MaxItemCount = 1;
            inventory.Init(builder);

            // The game multiplies the number by the world's inventory size where it does that.
            int most = inventory.MaxItemCount;
            LootCase.Note(Name, "the container set up with 1 item slot has " + most + " (the builder had " + builder.MaxItemCount + ")");
            var items = new List<MyObjectBuilder_PhysicalObject>();
            foreach (string ore in Ores)
                items.Add(LootCase.Item(typeof(MyObjectBuilder_Ore), ore));
            foreach (string ingot in Ingots)
                items.Add(LootCase.Item(typeof(MyObjectBuilder_Ingot), ingot));
            if (most < 1 || most > items.Count)
                return "the container set up with 1 item slot has " + most + " of them, more than the case has kinds of item (" + items.Count + ")";
            for (int i = 0; i < most; i++)
                inventory.AddItems(1, items[i]);

            if (inventory.GetItems().Count != most || inventory.CurrentVolume >= inventory.MaxVolume || !inventory.CanItemsBeAdded(1, _datapad))
                return "the container set up with " + most + " item slots holds " + LootCase.Contents(inventory) + " (" + inventory.CurrentVolume + " of " + inventory.MaxVolume
                    + " m³) and " + (inventory.CanItemsBeAdded(1, _datapad) ? "says" : "does not say") + " it takes a datapad; expected every slot taken, room, and yes";
            LootCase.Note(Name, "the container with every item slot taken: " + LootCase.Contents(inventory) + "; a datapad fits " + inventory.ComputeAmountThatFits(_datapad) + " times");
            return Refusal(slots, inventory, "the container with every item slot taken (" + most + ")");
        }

        // AddDatapad answers false and the inventory is as it was.
        private string Refusal(LootBlock block, MyInventory inventory, string what)
        {
            string before = LootCase.Contents(inventory);
            bool added = _world.AddDatapad(block, "Refused", "This datapad finds no room.");
            if (added || LootCase.Contents(inventory) != before)
                return "a datapad for " + what + " answered " + added + " and left " + LootCase.Contents(inventory) + ", expected false and " + before;
            return null;
        }

        // --- helpers ------------------------------------------------------------------------

        // The block's entry in a fresh listing of its grid, with its fat block's id.
        private LootBlock Fresh(IMySlimBlock slim)
        {
            var listed = new List<LootBlock>();
            _world.Blocks(slim.CubeGrid.EntityId, listed);
            LootBlock entry = LootCase.Entry(listed, slim.Min);
            return entry != null && entry.Block == slim.FatBlock.EntityId ? entry : null;
        }

        // The datapad stacks with that title.
        private static List<MyPhysicalInventoryItem> Datapads(MyInventory inventory, string title)
        {
            var pads = new List<MyPhysicalInventoryItem>();
            foreach (MyPhysicalInventoryItem item in inventory.GetItems())
            {
                var pad = item.Content as MyObjectBuilder_Datapad;
                if (pad != null && pad.Name == title)
                    pads.Add(item);
            }

            return pads;
        }

        // Blank lines, a line of 200 characters, letters beyond ASCII; line ends as the
        // engine writes them.
        private static string Body()
        {
            var line = new StringBuilder();
            for (int i = 0; i < 20; i++)
                line.Append("0123456789");
            return "The pump failed again last night.\nMarta says the well is fine.\n\n"
                + "Umlaute äöüÄÖÜß, éñ, „quoted“, …, €.\n\n"
                + line + "\n\n\nAfter two blank lines.\n  indented\tand a tab.\nLast line";
        }

        // A text of that length, numbered so that a cut shows where.
        private static string Text(char letter, int length)
        {
            var text = new StringBuilder();
            while (text.Length < length)
                text.Append(letter).Append((text.Length % 10).ToString());
            return text.ToString(0, length);
        }

        // "380 characters, expected 378, first difference at 12"
        private static string Compare(string expected, string found)
        {
            if (found == null)
                return "null";
            int i = 0;
            while (i < expected.Length && i < found.Length && expected[i] == found[i])
                i++;
            return found.Length + " characters, expected " + expected.Length + ", first difference at " + i;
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
