using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Scrapyard.Game.Authoring;
using Scrapyard.Engine.Authoring;
using VRage.Game;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Commands;
using Scrapyard.Game.Content;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The commands, given to a command server as the server itself would give them: a
    /// theme with its seed and place spawns the recorded cluster and spawns it the same
    /// again, a structure comes with what its own slots bring, the list names the cluster
    /// it brought and a repeat of it brings the same at another place, given as numbers or
    /// as a GPS entry, and a command that can't be run, among them one with here from the
    /// server, which has no place, gives one line that says why and brings no grid. The
    /// request for a cluster around a random player brings one without a word, with the
    /// director off, and says only what is in its way. The
    /// command server works over a table, a tracker and a runner of the case's own, so that
    /// what the list counts is the case's alone. /sy director tells of the session's director
    /// through the session's server, and of a director of the case's own, never updated, which
    /// it switches; a server without a director says so, and one who is no admin switches
    /// nothing.
    /// </summary>
    public sealed class CommandsTest : IGameTest, IAbandonableGameTest
    {
        private sealed class Bag : IToolInventory
        {
            public int Count;
            public bool Live => true;
            public bool Available => true;
            public bool Empty => Count == 0;
            public bool HasRoom => true;
            public bool HasOne => Count == 1;
            public void AddOne() { Count++; }
        }

        private const int MostTicks = 3000;
        private const int QuietTicks = 30;

        // How a line that did not come back whole through the wire is recorded.
        private const string NotSent = "not unpacked";
        private const int MostSites = 12;
        private const string Truck = "(NPC-SY) KCLang Truck #03";
        private const string TruckKey = "ScrapyardExample/" + Truck;
        private const string LogPrefix = "ScrapyardTests: commands-spawn: ";

        // What a theme or a structure without a place, or with here, gets from the server
        // itself; and a repeat with here, which needs no place.
        private const string NoPlace = "you have no place in the world, so the command needs one: at <x> <y> <z> or at <GPS entry>";
        private const string NoPlaceHere = "ERROR  you have no place in the world, so here has no place for you: give at <x> <y> <z> or at <GPS entry>, or no place for the cluster's own site";

        // How far a grid of the repeated truck may stand and be turned from the first's, both
        // in the update after their job ended. Measured over four runs: the truck on the map
        // of its site 0.0649 to 0.0653 m and under 0.001 degrees (its grid's origin is above
        // the ground, which slopes another way at the other site); the wheelbarrow against
        // its truck 0.0001 to 0.0056 m and under 0.001 degrees. About three and ten times
        // that for the distances, and 0.1 degrees for the turns.
        private const double AnchorMoved = 0.2, AnchorTurned = 0.1, OnTruckMoved = 0.05, OnTruckTurned = 0.1;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<string> _replies = new List<string>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private int _tick;

        private ClusterTable _table;

        // How the first truck's grids stood in the update after its job ended, to be held
        // against the repeat's at the same age: a dynamic piece settles after.
        private Dictionary<string, Pose> _firstOnMap;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;

        // A director of the case's own over its table and runner, with its world. Not updated,
        // so that it plans nothing, but for the part of /sy spawn, which sets _driven.
        private Director _director;
        private bool _driven;
        private GameDirectorWorld _world;

        public string Name
        {
            get { return "commands-spawn"; }
        }

        // The most the case can wait for: every command that spawns waits up to MostTicks
        // and one more tick for its answer (four Farms, the truck, its repeat at a place and
        // its repeat at a GPS entry at up to MostSites sites each, the repeat at the truck's
        // own site, and the truck that can't stand); every one that is refused waits
        // QuietTicks (fourteen refusals, four who are no admin, five repeats; the answers too
        // long for the wire come at once); /sy spawn waits up to MostTicks once; each sweep 5 ticks (five), and the setup and the
        // steps in between a few ticks more.
        public int TimeoutTicks
        {
            get { return (4 + 3 * MostSites + 2 + 1) * (MostTicks + 1) + 23 * QuietTicks + 5 * 5 + 100; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            try
            {
                // The tracker before the runner, as the session has it; the case's step in between.
                if (_tracker != null)
                    _tracker.Update();
                if (_run == null)
                    _run = Run().GetEnumerator();
                bool more = _run.MoveNext();
                if (_driven && _director != null)
                    _director.Update(500);
                if (_runner != null)
                    _runner.Update();
                if (more && _run.Current == null)
                    return GameTestStatus.Running;
                context.Message = more ? _run.Current : null;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            try
            {
                CleanUp();
            }
            catch (Exception e)
            {
                context.Message = (context.Message == null ? "" : context.Message + "; ") + "cleaning up threw: " + e;
            }

            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        public void Abandon()
        {
            CleanUp();
        }

        // A table, a tracker, a runner and a command server of the case's own, in place of
        // those it had. Their runner writes into the game log, as the session's does.
        private CommandServer Own()
        {
            UnloadDirector();
            if (_tracker != null)
                _tracker.Unload();
            if (_runner != null)
                _runner.Unload();
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, id => MyAPIGateway.Players.TryGetSteamId(id) != 0);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker);
            return new CommandServer(ScrapyardSession.Content, new GameFactions(), _runner, _tracker, id => true);
        }

        // A director and its world of the case's own, over the case's table and runner, in
        // place of those it had. Its lines go to the game log with the case's prefix: the run
        // fails on a line of the session's director that is not its start.
        private Director OwnDirector(CountingWorld counting = null, DirectorSettings settings = null)
        {
            UnloadDirector();
            Action<string> log = line => MyLog.Default.WriteLineAndConsole(LogPrefix + "own director: " + line);
            _world = new GameDirectorWorld(log);
            IDirectorWorld world = _world;
            if (counting != null)
            {
                counting.Inner = _world;
                world = counting;
            }

            _director = new Director(ScrapyardSession.Content, _table, world, new GameFactions(), null, _runner.Spawn, settings ?? new DirectorSettings(), new Random(), log);
            return _director;
        }

        /// <summary>
        /// The game's world as the director sees it, with players of the case's own after the
        /// game's, counting how often the players are read and which planets are asked for.
        /// </summary>
        private sealed class CountingWorld : IDirectorWorld
        {
            public IDirectorWorld Inner;
            public readonly List<PlayerState> Extra = new List<PlayerState>();
            public readonly List<long> PlanetsAsked = new List<long>();
            public int PlayersRead;

            public void Players(List<PlayerState> into)
            {
                PlayersRead++;
                Inner.Players(into);
                into.AddRange(Extra);
            }

            public PlanetGround Planet(long id)
            {
                PlanetsAsked.Add(id);
                return Inner.Planet(id);
            }
        }

        // The case's director and its world, before its runner and tracker, as the session has it.
        private void UnloadDirector()
        {
            if (_director != null)
                _director.Unload();
            if (_world != null)
                _world.Unload();
            _director = null;
            _world = null;
        }

        // Ends what may still run, so that nothing arrives after the sweep. Each step is
        // tried whatever one before it threw; the first exception leaves afterwards.
        private void CleanUp()
        {
            // The case's own registries and the steps' state go with it. Cleared, not
            // disposed: the game's compiler counts every yield as leaving and re-entering
            // the method, and disposing an iterator that is suspended counts one leaving
            // more, which unbalances the profiler and watchdog it injects.
            _run = null;

            var steps = new Action[]
            {
                () =>
                {
                    if (_director != null)
                        _director.Unload();
                    _director = null;
                },
                () =>
                {
                    if (_world != null)
                        _world.Unload();
                    _world = null;
                },
                () =>
                {
                    if (_tracker != null)
                        _tracker.Unload();
                },
                () =>
                {
                    if (_runner != null)
                        _runner.Unload();
                },
                () => Sweep(),
            };
            Calls.Each(steps.Length, i => steps[i]());
        }

        // Gives null to be called again in the next tick, or what is wrong. Ends when all is well.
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

            if (ScrapyardSession.Commands == null)
            {
                yield return "the session has no command server";
                yield break;
            }

            // The session's own server, as the session wired it, with what spawns nothing. Its
            // table is fed by other cases: the totals' numbers are theirs.
            var defs = MyDefinitionManager.Static;
            var toolId = ToolInventory.Id;
            var hand = defs.TryGetHandItemForPhysicalItem(toolId);
            var physical = defs.TryGetPhysicalItemDefinition(toolId) as MyToolItemDefinition;
            if (hand == null || hand.Id != new MyDefinitionId(typeof(MyObjectBuilder_HandToolBase), ToolInventory.Subtype) ||
                physical == null || defs.GetPhysicalItemForHandItem(hand.Id) != physical || !physical.Public ||
                physical.PrimaryActions.Count != 0 || physical.SecondaryActions.Count != 0 ||
                defs.TryGetBlueprintDefinitionByResultId(toolId) != null ||
                !physical.Model.EndsWith("SYMeter.mwm") || !physical.Icons[0].EndsWith("SYMeter.dds"))
            {
                yield return "authoring item missing, hidden at load, craftable or active";
                yield break;
            }
            foreach (var key in new[] { "Section0_Position2_CharacterTools", "Section0_Position1_CharacterItems" })
            {
                MyGuiBlockCategoryDefinition category;
                if (!defs.GetCategories().TryGetValue(key, out category) ||
                    !category.HasItem(toolId.ToString()) ||
                    !category.ItemIds.Contains("PhysicalGunObject/WelderItem"))
                {
                    yield return "authoring tool category missing or replaced: " + key;
                    yield break;
                }
            }
            var grant = new CommandServer(null, null, null, null, id => id == 7);
            var bag = new Bag();
            grant.Inventory = id => id == 7 ? bag : null;
            var replies = new List<string>();
            var packet = CommandWire.Pack("tool", "/sy tool");
            Action<string, string> collect = (ticket, body) => replies.Add(ticket + "/" + body);
            grant.Receive(packet, 8, collect);
            grant.Receive(packet, 7, collect);
            grant.Receive(packet, 7, collect);
            if (replies.Count != 3 || replies[0] != "/" + CommandServer.AdminsOnly ||
                replies[1] != "tool/" + ToolGrant.Granted || !replies[2].StartsWith("tool/ERROR  You already") || bag.Count != 1)
            {
                yield return "tool permission, ticket or duplicate failed: " + string.Join(", ", replies);
                yield break;
            }
            MyLog.Default.WriteLineAndConsole(LogPrefix + "inert authoring item, categories, admin grant route and duplicate verified");
            var catalogue = CommandCatalogue.Default;
            string help = catalogue.HelpTopic + "\n" + string.Join("\n", catalogue.HelpLines());
            string[] helpRows = help.Split('\n');
            if (helpRows.Length != 34 || helpRows[0] != "Commands (/sy [help])"
                || helpRows[1] != "/sy spawn"
                || helpRows[2] != "/sy theme <id> [seed <n>] [here | at <place>]"
                || helpRows[3] != "/sy structure <id> [seed <n>] [here | at <place>]"
                || helpRows[4] != "/sy repeat <cluster id> [here | at <place>]"
                || helpRows[5] != "/sy clusters [within <metres>] (default 10000 m)"
                || helpRows[6] != "/sy director [on | off] (until restart)"
                || helpRows[7] != "/sy settings [group] (clipboard)"
                || helpRows[8] != "/sy settings <key> [value]"
                || helpRows[9] != "/sy settings reset <key>"
                || helpRows[10] != "/sy diagnostics (clipboard, or /sy diag)"
                || helpRows[11] != "/sy content (clipboard)"
                || helpRows[12] != "/sy errors (clipboard)"
                || helpRows[13] != "/sy debug (on | off) (more detail in the log, saved)"
                || helpRows[14] != "For authors of content:"
                || helpRows[15] != "/sy show (theme | structure | pool) <id> (clipboard)"
                || helpRows[16] != "/sy show slot theme <id> (anchor | <number>) (clipboard)"
                || helpRows[17] != "/sy show slot structure <id> <number> (clipboard)"
                || helpRows[18] != "/sy tool (then G > Character Tools. Reload changes the tool, and the screen shows its buttons)"
                || helpRows[19] != "/sy measure parent [as <structure>]"
                || helpRows[20] != "/sy measure [ground | fixed] [as <structure>] (clipboard, if it gives a pin)"
                || helpRows[21] != "/sy measure clear"
                || helpRows[22] != "/sy ground [metres]"
                || helpRows[23] != "/sy ground copy (clipboard)"
                || helpRows[24] != "/sy ground clear"
                || helpRows[25] != "/sy loot inspect (clipboard)"
                || helpRows[26] != "/sy loot preview [rules]"
                || helpRows[27] != "/sy loot overlaps [rules]"
                || helpRows[28] != "/sy loot clear"
                || helpRows[29] != "How to write it:"
                || helpRows[30] != "<id> is in the list of /sy content. Write Mod/Id if two mods have the same one."
                || helpRows[31] != "Put it in \"quotes\" if it has a space or is a word such as here, seed or at."
                || helpRows[32] != "<place> is x y z, or a GPS that you copied in the game."
                || helpRows[33] != "Without a place: ahead of you, like here. /sy repeat uses the old place, even if the cluster still stands there.")
            {
                yield return "unexpected command reference: " + help;
                yield break;
            }
            foreach (string request in new[] { "/sy", "/sy help" })
            {
                _replies.Clear();
                ScrapyardSession.Commands.Run(request, 0, _replies.Add);
                if (_replies.Count != 1 || _replies[0] != help)
                {
                    yield return "the session's server gave for " + request + " " + Replies();
                    yield break;
                }
            }
            MyLog.Default.WriteLineAndConsole(LogPrefix + "help verified, " + Encoding.UTF8.GetByteCount(help) + " bytes\n" + help);

            // The session's server has the session's director, which is on: the run starts
            // it on, and no case switches it.
            _replies.Clear();
            ScrapyardSession.Commands.Run("/sy director", 0, _replies.Add);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy director of the session answered " + Replies());
            // The test server has no player and its director so no job and no theme.
            if (_replies.Count != 1 || _replies[0] != "Director on, 0 active jobs")
            {
                yield return "the session's server gave for /sy director " + Replies() + "; expected one message with the idle director and no players or theme attempts";
                yield break;
            }

            _replies.Clear();
            ScrapyardSession.Commands.Run("/sy clusters", 0, _replies.Add);
            var listed = Rows();
            if (listed.Count == 0 || !IsTotals(listed[0]) || !listed.GetRange(1, listed.Count - 1).TrueForAll(line => line == "Clusters" || line.StartsWith("#", StringComparison.Ordinal)))
            {
                yield return "the session's server gave for /sy clusters " + Replies() + "; expected '<n> live, <m> ended' then cluster rows";
                yield break;
            }

            if (Mine().Count > 0)
            {
                yield return "help and the list of the session's server brought " + Mine().Count + " grids into the world";
                yield break;
            }

            CommandServer server = Own();

            // Job 1 of the recorded plans.
            Vector3D centre = _planet.PositionComp.GetPosition();
            Vector3D farm = centre + Vector3D.Normalize(TestSites.Farm) * _planet.AverageRadius;
            string at = " at " + Text(farm);

            // --- help ---
            _replies.Clear();
            server.Run("/sy help", 0, _replies.Add);
            if (_replies.Count != 1 || _replies[0] != help)
            {
                yield return "help gave " + Replies();
                yield break;
            }

            // --- the director ---
            string wrongDirector = DirectorForms(server);
            if (wrongDirector != null)
            {
                yield return wrongDirector;
                yield break;
            }

            // --- a theme, the same again, and a repeat of its record ---
            var terrain = new PlanetTerrain(_planet);
            ContentRegistry content = ScrapyardSession.Content;
            var planning = new PlanJob(ClusterRoll.Roll(content, content.Themes["ScrapyardExample/Farm"], terrain.Info, 110), terrain, farm);
            while (planning.Step(int.MaxValue) == PlanState.Running)
            {
            }

            if (planning.State != PlanState.Planned)
            {
                yield return "the case could not plan the Farm itself: " + planning.Rejection;
                yield break;
            }

            ClusterPlan plan = planning.Plan;
            string[] expected =
            {
                "Farm (ScrapyardExample), seed 110, at " + Text(farm),
                null,
            };

            var firstPlaces = new List<MatrixD>();
            for (int round = 0; round < 3; round++)
            {
                // The record that is repeated has no grids, so nothing stands in the way.
                ClusterRecord repeated = round == 2 ? _table.Open(_table.TakeId(), plan) : null;
                string line = repeated != null ? "/sy repeat " + repeated.Id : "/sy theme Farm seed 110" + at;
                HashSet<long> before = LiveIds();
                foreach (string step in Command(server, line))
                    yield return step;

                // The id is the record's the command made, in each round its own.
                ClusterRecord made = MadeSince(before);
                if (made == null)
                {
                    yield return "'" + line + "', round " + round + ": the case's table has " + _table.Live.Count + " live records, and not one new one; the answer was " + Replies();
                    yield break;
                }

                if (repeated != null)
                    _table.Discard(repeated.Id);
                if (made.Theme != "ScrapyardExample/Farm" || made.Seed != 110 || made.Site != farm)
                {
                    yield return "'" + line + "', round " + round + ": the record names " + made.Theme + ", seed " + made.Seed + ", at " + Text(made.Site);
                    yield break;
                }

                expected[1] = (plan.Dropped.Count > 0 ? "WARNING  " : "") + Spawned(plan.Pieces.Count, made) + (plan.Dropped.Count > 0 ? "\n" + plan.Dropped.Count + " left out" : "");
                if (_replies.Count != expected.Length)
                {
                    yield return "Expected progress and completion. Got " + Replies();
                    yield break;
                }
                for (int i = 0; i < expected.Length; i++)
                {
                    if (_replies[i] != expected[i])
                    {
                        yield return "'" + line + "', round " + round + ": line " + i + " of the answer is '" + _replies[i] + "', expected '" + expected[i] + "'";
                        yield break;
                    }
                }

                // Every piece's first grid is where the case's own plan has it.
                List<IMyCubeGrid> grids = Mine();
                var places = new List<MatrixD>();
                foreach (PlannedPiece piece in plan.Pieces)
                {
                    if (!piece.Structure.Piece.HasStatic)
                        continue;

                    Vector3D planned = (piece.Structure.Piece.Grids[0].ToPiece * piece.World).Translation;
                    IMyCubeGrid nearest = null;
                    foreach (IMyCubeGrid grid in grids)
                    {
                        if (nearest == null || Vector3D.Distance(grid.WorldMatrix.Translation, planned) < Vector3D.Distance(nearest.WorldMatrix.Translation, planned))
                            nearest = grid;
                    }

                    if (nearest == null || Vector3D.Distance(nearest.WorldMatrix.Translation, planned) > 0.01)
                    {
                        yield return "round " + round + ": no grid stands where the plan has " + piece.Structure.Key + ", among " + grids.Count + " grids";
                        yield break;
                    }

                    places.Add(nearest.WorldMatrix);
                }

                if (grids.Count < plan.Pieces.Count)
                {
                    yield return "round " + round + ": " + grids.Count + " grids for " + plan.Pieces.Count + " pieces";
                    yield break;
                }

                if (round == 0)
                    firstPlaces = places;
                for (int i = 0; i < places.Count && round > 0; i++)
                {
                    if (places[i] != firstPlaces[i])
                    {
                        yield return "'" + line + "', round " + round + ", put static piece " + i + " " + Vector3D.Distance(places[i].Translation, firstPlaces[i].Translation).ToString("G17", Invariant) + " m from where it was the first time, or turned it";
                        yield break;
                    }
                }

                foreach (string step in Clear())
                    yield return step;
            }

            // --- with no seed given, one is drawn and named ---
            foreach (string step in Command(server, "/sy theme \"ScrapyardExample/Farm\"" + at))
                yield return step;
            string drawn = _replies[0];
            int seed;
            if (!drawn.StartsWith("Farm (ScrapyardExample), seed ", StringComparison.Ordinal) || !drawn.EndsWith(", at " + Text(farm), StringComparison.Ordinal)
                || !int.TryParse(drawn.Substring(30, drawn.IndexOf(',', 30) - 30), NumberStyles.AllowLeadingSign, Invariant, out seed))
            {
                yield return "a theme without a seed answered '" + drawn + "'";
                yield break;
            }

            foreach (string step in Clear())
                yield return step;

            // --- a structure alone: the truck brings its wheelbarrow ---
            // On a table of its own: the Farms above have left ended entries in the last one.
            server = Own();

            // The site is tried at a few places: a truck does not stand on every ground.
            bool stood = false;
            double angle = 0;
            for (int i = 0; i < MostSites && !stood; i++)
            {
                angle = 0.4 + 0.01 * i;
                Vector3D site = OnPlanet(angle);
                foreach (string step in Command(server, "/sy structure \"(NPC-SY) KCLang Truck #03\" seed 5 at " + Text(site)))
                    yield return step;

                if (_replies[0] != "(NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, at " + Text(site))
                {
                    yield return "the truck's command answered '" + _replies[0] + "'";
                    yield break;
                }

                if (_replies[1].StartsWith("ERROR  not placed: ", StringComparison.Ordinal))
                    continue;

                List<IMyCubeGrid> grids = Mine();
                ClusterRecord made = _table.Live.Count == 1 ? _table.Live[0] : null;
                if (_replies.Count != 2 || made == null || _replies[1] != Spawned(2, made) || grids.Count != 2)
                {
                    yield return "the truck alone gave " + Replies() + " and " + grids.Count + " grids";
                    yield break;
                }

                // The truck has blocks that can be owned; the wheelbarrow need not.
                long founder = new GameFactions().FounderOf("SCRAP") ?? 0;
                int owned = 0;
                foreach (IMyCubeGrid grid in grids)
                {
                    if (grid.BigOwners.Count == 1 && grid.BigOwners[0] == founder)
                        owned++;
                    else if (grid.BigOwners.Count > 0)
                        owned = -100;
                }

                if (owned < 1)
                {
                    yield return "the truck spawned alone is not owned by the founder of SCRAP, the faction its mod's Defaults name";
                    yield break;
                }

                stood = true;
                _firstOnMap = _table.Live.Count == 1 ? OnMap(_table.Live[0]) : null;
            }

            if (!stood)
            {
                yield return "the truck alone found no ground at " + MostSites + " sites; the last answer was " + Replies();
                yield break;
            }

            foreach (string step in ListAndRepeat(server, angle))
                yield return step;

            foreach (string step in Clear())
                yield return step;

            // --- what can't be run: one line that says why, and no grid ---
            ContentRegistry twoFarms = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            OwnerCheck.Apply(twoFarms, new GameFactions());
            ThemeDef farmDef = twoFarms.Themes["ScrapyardExample/Farm"];
            twoFarms.Themes.Add("ScrapyardExampleAddOn/Farm", new ThemeDef { Mod = "ScrapyardExampleAddOn", Id = "Farm", Owner = farmDef.Owner, Anchor = farmDef.Anchor });

            ContentRegistry noWorks = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            noWorks.Themes["ScrapyardExample/Works"].Owner = "NOPE";
            OwnerCheck.Apply(noWorks, new GameFactions());

            // A mod that states no Owner, a faction that went after the check, and a theme for another planet.
            ContentRegistry noOwner = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            noOwner.Known["ScrapyardExample"].Defaults.Owner = null;
            ContentRegistry changed = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            OwnerCheck.Apply(changed, new GameFactions());
            changed.Themes["ScrapyardExample/Works"].Owner = "NOPE";
            changed.Themes["ScrapyardExample/Farm"].Conditions = new ConditionSet { AllowedPlanets = { "Moon" } };

            Func<ContentRegistry, CommandServer> with = registry => new CommandServer(registry, new GameFactions(), _runner, _tracker, id => true);
            Vector3D far = centre + Vector3D.Normalize(farm - centre) * (_planet.AverageRadius + 100000);
            var refused = new[]
            {
                new Refusal(server, "/sy theme Nope" + at, "there is no theme 'Nope'"),
                new Refusal(server, "/sy theme farm" + at, "Ids are told apart by case: there is ScrapyardExample/Farm"),
                new Refusal(server, "/sy structure Nope" + at, "there is no structure 'Nope'"),
                new Refusal(with(twoFarms), "/sy theme Farm" + at, "2 mods have a theme 'Farm': write ScrapyardExample/Farm or ScrapyardExampleAddOn/Farm"),
                new Refusal(server, "/sy theme Farm seed 110 at " + Text(far), "on no planet"),
                new Refusal(with(noWorks), "/sy theme Works" + at, "the theme 'Works' of mod 'ScrapyardExample' is written but not used: its Owner faction 'NOPE' does not exist"),
                new Refusal(with(noOwner), "/sy structure \"" + Truck + "\" seed 5" + at, "mod 'ScrapyardExample' states no Owner in its Defaults"),
                new Refusal(with(changed), "/sy theme Works" + at, "the faction 'NOPE' that would own it does not exist in this world"),
                new Refusal(with(changed), "/sy theme Farm" + at, "the theme 'ScrapyardExample/Farm' is not for this planet (EarthLike)"),
                new Refusal(server, "/sy theme Farm", NoPlace),
                new Refusal(server, "/sy theme Farm here", NoPlace),
                new Refusal(server, "/sy structure \"" + Truck + "\" seed 5 here", NoPlace),
                new Refusal(server, "/sy theme Farm seed 1.5" + at, "seed needs a whole number"),
                new Refusal(server, "hello", "that is no Scrapyard command"),
            };

            foreach (Refusal refusal in refused)
            {
                _replies.Clear();
                refusal.Server.Run(refusal.Line, 0, _replies.Add);
                for (int i = 0; i < QuietTicks; i++)
                    yield return null;

                if (_replies.Count != 1 || CommandWire.Severity(_replies[0]) != ReplySeverity.Error || _replies[0].IndexOf(refusal.Says, StringComparison.Ordinal) < 0)
                {
                    yield return "'" + refusal.Line + "' should give one line with '" + refusal.Says + "' and gave " + Replies();
                    yield break;
                }

                if (Mine().Count > 0)
                {
                    yield return "'" + refusal.Line + "' brought " + Mine().Count + " grids into the world";
                    yield break;
                }
            }

            // --- an id of content is repeated whole, and a line too long for the wire is cut
            // at its end to what the wire has room for beside the client's ticket of 16
            // characters; unfitted, the client would drop it without a word. Each line here
            // is checked to come back whole through the wire ---
            const string LongTicket = "0123456789abcdef";
            Func<List<string>, Action<string, string>> wire = answers => (ticket, line) =>
            {
                string back, text;
                byte[] data = CommandWire.Pack(ticket, line);
                answers.Add(data.Length <= CommandWire.MostBytes && CommandWire.TryUnpack(data, out back, out text) && back == LongTicket && text == line
                    ? line : NotSent + " (" + data.Length + " bytes): " + line);
                MyLog.Default.WriteLineAndConsole(LogPrefix + "a line of " + data.Length + " bytes with the ticket");
            };
            Func<List<string>, bool> allSent = answers => answers.TrueForAll(line => !line.StartsWith(NotSent, StringComparison.Ordinal));

            // Make a missing theme's error exactly fill the body. Run must leave it intact.
            var exact = new List<string>();
            server.Run("/sy theme MissingTheme" + at, 0, exact.Add);
            string missing = "MissingTheme" + new string('w', CommandWire.MostLineBytes - Encoding.UTF8.GetByteCount(exact[0]));
            string whole = exact[0].Replace("MissingTheme", missing);
            exact.Clear();
            server.Run("/sy theme " + missing + at, 0, exact.Add);
            if (exact.Count != 1 || exact[0] != whole || CommandWire.Pack(LongTicket, whole).Length != CommandWire.MostBytes)
            {
                yield return "the exact-fit answer through Run changed";
                yield break;
            }

            // The two long errors with listed keys are cut. The multibyte case fits.
            var longIds = new[]
            {
                new { Kind = "theme", Id = new string('w', 1900), Name = "<1900 w>", Cut = true },
                new { Kind = "structure", Id = new string('w', 1900), Name = "<1900 w>", Cut = true },
                new { Kind = "structure", Id = new string('\u20ac', 200), Name = "<200 \u20ac>", Cut = false },
            };
            foreach (var longId in longIds)
            {
                var answers = new List<string>();
                server.Receive(CommandWire.Pack(LongTicket, "/sy " + longId.Kind + " " + longId.Id + at), 0, wire(answers));

                // Up to ten keys follow: "There are: ..." or "There are 17, among them: ...".
                string says = "ERROR  there is no " + longId.Kind + " '" + longId.Id + "'. There are";
                if (answers.Count != 1 || !allSent(answers) || !answers[0].StartsWith(says, StringComparison.Ordinal)
                    || answers[0].EndsWith("\u2026", StringComparison.Ordinal) != longId.Cut
                    || longId.Cut && Encoding.UTF8.GetByteCount(answers[0]) != CommandWire.MostLineBytes)
                {
                    yield return "'/sy " + longId.Kind + " " + longId.Name + "' should give one line that starts with '" + says + "'" + (longId.Cut ? ", cut to " + CommandWire.MostLineBytes + " bytes," : " and is whole")
                        + " and gave ['" + string.Join("', '", answers) + "']";
                    yield break;
                }
            }

            // How long an answer for content written but not used is: it repeats the content's
            // own id and its message whole.
            var why = new List<string>();
            with(noWorks).Receive(CommandWire.Pack(LongTicket, "/sy theme Works" + at), 0, wire(why));
            if (why.Count != 1 || !allSent(why))
            {
                yield return "'/sy theme Works' with an unknown owner should give one line that comes back whole through the wire and gave ['" + string.Join("', '", why) + "']";
                yield break;
            }
            MyLog.Default.WriteLineAndConsole(LogPrefix + "'/sy theme Works' with an unknown owner answered " + CommandWire.Pack(LongTicket, why[0]).Length + " bytes with the ticket");

            // --- per path a line that would not fit: from the server itself and from an admin
            // who plays, of a theme and of a structure, and a line that comes ticks later ---

            // Two mods of 73 bytes with the same id of 201 units. Include the
            // error tag in the exact truncation check. The theme comes from
            // the server itself, the structure from an admin who plays.
            string longKeyId = new string('\u20ac', 200) + "x";
            string firstMod = "A" + new string('m', 72), secondMod = "B" + new string('m', 72);
            ContentRegistry longKeys = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            OwnerCheck.Apply(longKeys, new GameFactions());
            foreach (string mod in new[] { firstMod, secondMod })
            {
                longKeys.Themes.Add(mod + "/" + longKeyId, new ThemeDef { Mod = mod, Id = longKeyId, Owner = farmDef.Owner, Anchor = farmDef.Anchor });
                longKeys.Structures.Add(mod + "/" + longKeyId, new StructureDef { Mod = mod, Id = longKeyId });
            }

            var twoLongMods = new[]
            {
                new { Kind = "theme", Sender = 0UL, Kept = 196 },
                new { Kind = "structure", Sender = 5UL, Kept = 195 },
            };
            foreach (var both in twoLongMods)
            {
                string fitted = "ERROR  2 mods have a " + both.Kind + " '" + longKeyId + "': write " + firstMod + "/" + longKeyId + " or " + secondMod + "/"
                    + new string('\u20ac', both.Kept) + "\u2026";
                var answers = new List<string>();
                with(longKeys).Receive(CommandWire.Pack(LongTicket, "/sy " + both.Kind + " " + longKeyId + at), both.Sender, wire(answers));
                if (answers.Count != 1 || answers[0] != fitted)
                {
                    yield return "'/sy " + both.Kind + " <200 \u20ac and x>' from " + both.Sender + " with two mods of long names should give the one line '" + fitted + "' and gave ['"
                        + string.Join("', '", answers) + "']";
                    yield break;
                }
            }

            // A line ticks later: the truck under the longest id a request holds, with a
            // limit no ground meets, is not placed, and the line that says so names its key.
            // The first line, its seed and place, would be 2007 bytes with the ticket and is cut
            // too.
            ContentRegistry cannotStand = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            OwnerCheck.Apply(cannotStand, new GameFactions());
            StructureDef standing = cannotStand.Structures[TruckKey];
            cannotStand.Structures.Remove(TruckKey);
            standing.Id = new string('w', CommandWire.MostLineBytes - Encoding.UTF8.GetByteCount("/sy structure  seed 5" + at));
            standing.MaxHeightVariation = -1;
            cannotStand.Structures.Add(standing.Key, standing);
            var late = new List<string>();
            int gridsBefore = Mine().Count;
            var delayed = with(cannotStand);
            delayed.Receive(CommandWire.Pack(LongTicket, "/sy structure " + standing.Id + " seed 5" + at), 0, wire(late));
            var other = new List<string>();
            delayed.Receive(CommandWire.Pack("second", "/sy"), 0, (ticket, body) => other.Add(ticket + "|" + body));
            if (late.Count != 1 || other.Count != 1 || other[0] != "second|" + help)
            {
                yield return "expected just progress and an independent ticketed help reply before the first update";
                yield break;
            }
            for (int i = 0; i < MostTicks && late.Count < 2; i++)
                yield return null;

            string notPlaced = "ERROR  not placed: the anchor " + standing.Key + " can't stand here: ";
            // The key and the words around it are some 1950 bytes: the cut is in the reason.
            if (other.Count != 1 || late.Count != 2 || !allSent(late) || !late[0].StartsWith(standing.Id + " (ScrapyardExample), seed 5, at ", StringComparison.Ordinal)
                || !late[0].EndsWith("\u2026", StringComparison.Ordinal) || !late[1].StartsWith(notPlaced, StringComparison.Ordinal) || !late[1].EndsWith("\u2026", StringComparison.Ordinal) || Mine().Count != gridsBefore)
            {
                yield return "the truck that can't stand under an id of " + standing.Id.Length + " units should give its seed and place and then a line that starts with '" + notPlaced
                    + "', both cut, and gave ['" + string.Join("', '", late) + "'] and " + (Mine().Count - gridsBefore) + " grids";
                yield break;
            }

            // --- who is no admin is refused before anything is read, and told so once ---
            Director guardedDirector = OwnDirector();
            bool promoted = false;
            ScrapyardSession session;
            if (!MyAPIGateway.Session.TryGetComponentByInterfaceType(out session) || session.SettingsService == null)
            {
                yield return "missing shared settings service";
                yield break;
            }
            var accepted = session.Settings;
            var guarded = new CommandServer(content, new GameFactions(), _runner, _tracker, id => id == 7 || id == 8 && promoted, guardedDirector, _world, settings: session.SettingsService);
            var revocations = new List<ulong>();
            var cleanup = new AuthoringRevocation(id => false, id => { throw new Exception("Loot failure"); },
                null, revocations.Add, ex => { });
            guarded.AccessLost = cleanup.Revoke;
            Action<string, string> ticketed = (ticket, line) => _replies.Add((ticket ?? "none") + "|" + line);
            _replies.Clear();
            foreach (string line in new[] { "/sy settings Signals.Enabled true", "/sy settings Director.Enabled false", "/sy settings", "/sy theme Farm seed 110" + at, "/sy help", "no command at all", "/sy director off" })
            {
                guarded.Receive(CommandWire.Pack("t8", line), 8, ticketed);
                if (revocations.Count != 1 || revocations[0] != 8)
                {
                    yield return "command refusal skipped authoring cleanup";
                    yield break;
                }
                revocations.Clear();
                for (int i = 0; i < QuietTicks; i++)
                    yield return null;

                if (_replies.Count != 1 || _replies[0] != "none|" + CommandServer.AdminsOnly || Mine().Count > 0 || !guardedDirector.Enabled)
                {
                    yield return "'" + line + "' from someone who is no admin gave " + Replies() + " and " + Mine().Count + " grids, and left the director " + (guardedDirector.Enabled ? "on" : "off");
                    yield break;
                }
            }

            // Another one who is no admin is told as well.
            guarded.Receive(CommandWire.Pack("t9", "/sy help"), 9, ticketed);
            if (_replies.Count != 2)
            {
                yield return "a second sender who is no admin left " + Replies();
                yield break;
            }

            _replies.Clear();
            guarded.Receive(CommandWire.Pack("t7", "/sy settings Spawn.SamplesPerTick"), 7, ticketed);
            guarded.Receive(CommandWire.Pack("t7", "/sy settings Logging.Debug"), 7, ticketed);
            if (_replies.Count != 2 || !_replies[0].StartsWith("t7|Spawn.SamplesPerTick = 500 samples")
                || !_replies[0].Contains("pending 497") || !_replies[1].Contains("applies immediately")
                || session.Settings != accepted || session.SignalsEnabled || !ScrapyardSession.Director.Enabled)
            {
                yield return "guarded settings changed state or lost ticket: " + Replies();
                yield break;
            }
            // A real write here would replace the backup verified after restart.
            var isolated = new Scrapyard.Engine.Settings.SettingsService(
                Scrapyard.Game.Settings.GameSettingsFile.Load(line => { }, "CommandsTest.xml"), () => null, null);
            var editor = new CommandServer(content, new GameFactions(), _runner, _tracker, id => id == 7, settings: isolated);
            _replies.Clear();
            editor.Receive(CommandWire.Pack(LongTicket, "/sy debug on"), 7, ticketed);
            if (_replies.Count != 1 || !_replies[0].StartsWith(LongTicket + "|") || !_replies[0].Contains("active now")
                || !isolated.Active.Debug || session.SettingsService.Active.Debug)
            {
                yield return "isolated debug edit failed or lost its ticket: " + Replies();
                yield break;
            }
            promoted = true;
            _replies.Clear();
            guarded.Receive(CommandWire.Pack(LongTicket, "/sy help"), 8, ticketed);
            if (_replies.Count != 1 || _replies[0] != LongTicket + "|" + help)
            {
                yield return "help immediately after promotion gave " + Replies();
                yield break;
            }
            _replies.Clear();
            guarded.Receive(CommandWire.Pack("t7", "/sy help"), 7, ticketed);
            if (_replies.Count != 1 || _replies[0] != "t7|" + help)
            {
                yield return "help from an admin through Receive gave " + Replies();
                yield break;
            }

            // The director's status from an admin, through the wire as the session sends it:
            // every message with its ticket, and each message comes back as it went.
            var wired = new List<string>();
            guarded.Receive(CommandWire.Pack("t7", "/sy director"), 7, (ticket, line) =>
            {
                string back, text;
                byte[] data = CommandWire.Pack(ticket, line);
                wired.Add(data.Length <= CommandWire.MostBytes && CommandWire.TryUnpack(data, out back, out text) ? back + "|" + text : "not unpacked: " + line);
            });
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy director through the wire answered ['" + string.Join("', '", wired) + "']");
            if (wired.Count != 1 || wired[0] != "t7|Director on, 0 active jobs")
            {
                yield return "/sy director from an admin through the wire gave ['" + string.Join("', '", wired) + "']";
                yield break;
            }

            UnloadDirector();

            // What is no message of the engine's gets no answer.
            _replies.Clear();
            guarded.Receive(new byte[5000], 7, ticketed);
            guarded.Receive(Encoding.UTF8.GetBytes("/sy help"), 7, ticketed);
            guarded.Receive(null, 7, ticketed);
            if (_replies.Count != 0)
            {
                yield return "data that is no message gave " + Replies();
                yield break;
            }

            foreach (string step in SpawnAround())
                yield return step;
        }

        // /sy spawn with a director of the case's own that is off, on a table of its own and far
        // from the other cases' places. The seed is fixed and the job may look at 200 places, so
        // that every run finds the same site.
        private IEnumerable<string> SpawnAround()
        {
            CommandServer without = Own();
            _replies.Clear();
            without.Run("/sy spawn", 0, _replies.Add);
            if (_replies.Count != 1 || _replies[0] != "ERROR  " + CommandServer.NoDirector)
            {
                yield return "'/sy spawn' without a director gave " + Replies();
                yield break;
            }

            var settings = new DirectorSettings { MaxCandidatesPerJob = 200, MaxSpawnDistance = 10000 };
            var counting = new CountingWorld();
            Director director = OwnDirector(counting, settings);
            director.Enabled = false;
            var server = new CommandServer(ScrapyardSession.Content, new GameFactions(), _runner, _tracker, id => true, director, counting);
            _driven = true;

            // A player who is dead gets none.
            Vector3D centre = _planet.PositionComp.GetPosition();
            Vector3D place = centre + Vector3D.Normalize(new Vector3D(0.52, 0.61, -0.44)) * _planet.AverageRadius;
            counting.Extra.Add(new PlayerState { Id = 990000004, Name = "Probe" });
            _replies.Clear();
            server.Run("/sy spawn", 0, _replies.Add);
            if (_replies.Count != 1 || _replies[0] != "ERROR  no player is alive on a planet and outside a safe zone" || director.Jobs.Count != 0)
            {
                yield return "'/sy spawn' with nobody alive gave " + Replies();
                yield break;
            }

            // One whose job ends without a cluster is told why: here by the switch, at once.
            counting.Extra[0] = new PlayerState { Id = 990000004, Name = "Probe", Alive = true, Position = place, Planet = _planet.EntityId };
            _replies.Clear();
            director.Enabled = true;
            server.Run("/sy spawn", 0, _replies.Add);
            int early = _replies.Count;
            director.Enabled = false;
            if (early != 0 || _replies.Count != 1 || _replies[0] != "ERROR  not placed: the director was switched off" || director.Jobs.Count != 0)
            {
                yield return "'/sy spawn' that was switched off gave " + early + " answers before and then " + Replies() + ", with " + director.Jobs.Count + " jobs left";
                yield break;
            }

            server.Seeds = new Random(7001);
            _replies.Clear();
            server.Run("/sy spawn", 0, _replies.Add);
            if (_replies.Count != 0 || director.Jobs.Count != 1)
            {
                yield return "'/sy spawn' gave " + Replies() + " and " + director.Jobs.Count + " jobs; expected no answer and one job";
                yield break;
            }

            PlacementJob job = director.Jobs[0];
            server.Run("/sy spawn", 0, _replies.Add);
            if (_replies.Count != 1 || _replies[0] != "ERROR  a cluster is still being placed. Try again when it stands" || director.Jobs.Count != 1)
            {
                yield return "a second '/sy spawn' gave " + Replies() + " and " + director.Jobs.Count + " jobs; expected the one that runs";
                yield break;
            }

            _replies.Clear();
            for (int i = 0; i < MostTicks && director.Jobs.Count > 0; i++)
                yield return null;
            for (int i = 0; i < QuietTicks; i++)
                yield return null;

            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy spawn: the job is " + job.State + (job.Failure == null ? "" : " (" + job.Failure + ")") + ", theme " + (job.Theme == null ? "none" : job.Theme.Key)
                + ", " + job.Candidates + " candidates, answers " + Replies());
            ClusterRecord record = _table.Live.Count == 1 ? _table.Live[0] : null;
            if (job.State != PlacementState.Spawned || record == null || _replies.Count != 0 || director.Enabled || director.JobsStarted != 2)
            {
                yield return "'/sy spawn' ended " + job.State + (job.Failure == null ? "" : ": " + job.Failure) + ", with " + _table.Live.Count + " live records, " + director.JobsStarted + " jobs and the answers " + Replies()
                    + "; expected one cluster without a word";
                yield break;
            }

            double distance = Travel.AlongSurface(place, record.Centre, centre, _planet.AverageRadius);
            if (distance < settings.MinSpawnDistance || distance > settings.MaxSpawnDistance || Mine().Count == 0)
            {
                yield return "the cluster of '/sy spawn' is " + distance.ToString("0", Invariant) + " m from the player with " + Mine().Count + " grids in the world";
                yield break;
            }

            _driven = false;
            UnloadDirector();
        }

        // The three forms of /sy director on the case's server with a director of its own, each
        // twice, the director's switch looked at after each; and a server without one. Null
        // when all is well.
        private string DirectorForms(CommandServer without)
        {
            // Runs every tick, so that the one update below makes a record.
            var counting = new CountingWorld();
            Director director = OwnDirector(counting, new DirectorSettings { RunIntervalTicks = 1 });
            var server = new CommandServer(ScrapyardSession.Content, new GameFactions(), _runner, _tracker, id => true, director, counting);

            // The world's players: none on a dedicated server with nobody connected.
            var players = new List<PlayerState>();
            _world.Players(players);
            const string On = "Director on, 0 active jobs", Off = "Director off";
            // The line, the first line of its answer, the director's state after it, and whether
            // it is the status, which has more lines, or a switch, whose answer is that line alone.
            var steps = new[]
            {
                new[] { "/sy director", On, "on", "status" },
                new[] { "/sy director off", Off, "off", "switch" },
                new[] { "/sy director off", Off, "off", "switch" },
                new[] { "/sy DIRECTOR", "Director off, 0 active jobs", "off", "status" },
                new[] { "/sy director on", "Director on", "on", "switch" },
                new[] { "/sy director On", "Director on", "on", "switch" },
                new[] { "/sy director", On, "on", "status" },
            };

            foreach (string[] step in steps)
            {
                _replies.Clear();
                int read = counting.PlayersRead;
                server.Run(step[0], 0, _replies.Add);
                MyLog.Default.WriteLineAndConsole(LogPrefix + "'" + step[0] + "' answered " + Replies());
                string state = director.Enabled ? "on" : "off";
                bool status = step[3] == "status";

                // Sender zero never asks for any player's position.
                bool right = state == step[2] && counting.PlayersRead == read &&
                    _replies.Count == 1 && _replies[0] == step[1];
                if (!right)
                {
                    return "'" + step[0] + "' on a server with a director gave " + Replies() + " and left it " + state + "; expected '" + step[1] + "'" + (status ? " and the rest of the status" : " alone")
                        + " and the director " + step[2] + " (" + players.Count + " players in the world)";
                }
            }

            if (director.Jobs.Count != 0 || director.Players.Count != 0 || counting.PlanetsAsked.Count != 0)
            {
                return "the case's director, not updated, has " + director.Jobs.Count + " jobs and " + director.Players.Count + " records after its status, and "
                    + counting.PlanetsAsked.Count + " planets were asked for";
            }

            // A player of the case's own on the planet, with a travel point where they stand:
            // the status asks the world for their planet, once, and measures from it. The
            // record comes from one update with the player listed dead, so that nothing of
            // theirs is evaluated; the director is not updated again.
            Vector3D ground = _planet.PositionComp.GetPosition() + Vector3D.Normalize(new Vector3D(0.3, 0.9, 0.2)) * _planet.AverageRadius;
            counting.Extra.Add(new PlayerState { Id = 1, Name = "Probe" });
            director.Update(0);
            if (director.Players.Count != 1 || director.Players[0].Id != 1 || director.Jobs.Count != 0)
                return "one update of the case's director with a dead player gave " + director.Players.Count + " records and " + director.Jobs.Count + " jobs; expected 1 record of identity 1";

            PlayerTravel record = director.Players[0];
            record.HasPoint = true;
            record.Point = ground;
            record.Planet = _planet.EntityId;
            record.FirstUsed = true;
            counting.Extra[0] = new PlayerState { Id = 1, Name = "Probe", Alive = true, Position = ground, Planet = _planet.EntityId };
            counting.PlanetsAsked.Clear();
            int before = counting.PlayersRead;
            _replies.Clear();
            server.Run("/sy director", 0, _replies.Add);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "'/sy director' with a player of the case's own answered " + Replies());
            if (_replies.Count != 1 || _replies[0] != On || counting.PlayersRead != before || counting.PlanetsAsked.Count != 0)
                return "server status included another player or read the world: " + Replies();

            var roster = new List<PlayerState>();
            counting.Players(roster);
            string personal = DirectorStatus.Summary(director, _tracker.Table.Now, roster, counting.Planet, 1);
            if (personal != On + "\nYou: 0/1500 m" || counting.PlanetsAsked.Count != 1 || counting.PlanetsAsked[0] != _planet.EntityId)
                return "wrong private travel status: " + personal;

            foreach (string line in new[] { "/sy director", "/sy director on", "/sy director off" })
            {
                _replies.Clear();
                without.Run(line, 0, _replies.Add);
                if (_replies.Count != 1 || _replies[0] != "ERROR  the director is not running in this session")
                    return "'" + line + "' on a server without a director gave " + Replies() + "; expected 'the director is not running in this session'";
            }

            _replies.Clear();
            server.Run("/sy director now", 0, _replies.Add);
            const string Forms = "ERROR  'now' is invalid. Use /sy director [on | off]. /sy help";
            if (_replies.Count != 1 || _replies[0] != Forms || !director.Enabled)
                return "'/sy director now' gave " + Replies() + "; expected '" + Forms + "'";

            UnloadDirector();
            return null;
        }

        // The truck that stands at the angle given is the one cluster of the case's table: the
        // list names it, a repeat at another place brings the same truck there, and an id no
        // live cluster has, or a structure the content no longer has, gives one line.
        private IEnumerable<string> ListAndRepeat(CommandServer server, double angle)
        {
            ClusterRecord first = _table.Live.Count == 1 ? _table.Live[0] : null;
            if (first == null)
            {
                yield return "the case's table has " + _table.Live.Count + " live records after the truck, expected 1";
                yield break;
            }

            if (first.Theme != null || first.Structure != TruckKey || first.Seed != 5 || first.Site != OnPlanet(angle) || first.Placing)
            {
                yield return "the truck's record has theme " + (first.Theme ?? "none") + ", structure " + first.Structure + ", seed " + first.Seed + ", site " + Text(first.Site)
                    + (first.Placing ? " and is being placed" : "") + "; expected no theme, " + TruckKey + ", seed 5 and " + Text(OnPlanet(angle));
                yield break;
            }

            int counting = 0;
            foreach (TrackedGrid grid in first.Grids)
            {
                if (_table.Counts(first, grid))
                    counting++;
            }

            // The case has no place: every live cluster, without distance and bearing.
            string[] expected = { "1 live, 0 ended", "#" + first.Id + ": " + Truck + " (ScrapyardExample), seed 5, 2 grids with subgrids, " + counting + " counting" };
            _replies.Clear();
            server.Run("/sy clusters", 0, _replies.Add);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy clusters answered " + Replies());
            if (_replies.Count != 1 || _replies[0] != string.Join("\n", expected) || counting < 1)
            {
                yield return "/sy clusters gave " + Replies() + "; expected ['" + string.Join("', '", expected) + "'] with at least 1 counting";
                yield break;
            }

            // The repeat, at a few places near the first: a truck does not stand on every ground.
            ClusterRecord second = null;
            Dictionary<string, Pose> secondOnMap = null;
            Vector3D site = Vector3D.Zero;
            for (int i = 1; i <= MostSites && second == null; i++)
            {
                site = OnPlanet(angle + 0.003 * i);
                string line = "/sy repeat " + first.Id + " at " + Text(site);
                HashSet<long> liveBefore = LiveIds();
                foreach (string step in Command(server, line))
                    yield return step;

                if (_replies[0] != Truck + " (ScrapyardExample), seed 5, at " + Text(site))
                {
                    yield return "'" + line + "' answered " + Replies();
                    yield break;
                }

                if (_replies[1].StartsWith("ERROR  not placed: ", StringComparison.Ordinal))
                    continue;

                ClusterRecord made = MadeSince(liveBefore);
                if (_replies.Count != 2 || made == null || _replies[1] != Spawned(2, made) || _table.Live.Count != 2)
                {
                    yield return "'" + line + "' gave " + Replies() + " and the table has " + _table.Live.Count + " live records, expected 2";
                    yield break;
                }

                second = _table.Live[0] == first ? _table.Live[1] : _table.Live[0];
                secondOnMap = OnMap(second);
            }

            if (second == null)
            {
                yield return "the repeat found no ground at " + MostSites + " sites; the last answer was " + Replies();
                yield break;
            }

            if (second.Id == first.Id || second.Theme != null || second.Structure != first.Structure || second.Seed != first.Seed || second.Site != site)
            {
                yield return "the repeat's record is cluster " + second.Id + " with theme " + (second.Theme ?? "none") + ", structure " + second.Structure + ", seed " + second.Seed
                    + ", site " + Text(second.Site) + "; expected a new id, no theme, " + first.Structure + ", seed " + first.Seed + " and " + Text(site);
                yield break;
            }

            // Every grid of the repeat stood on the map of its own site where the first's stood
            // on its own, each in the update after its job ended: the heading is the seed's,
            // and so is where the wheelbarrow lies.
            string log;
            string wrong = SameOnMap(_firstOnMap, secondOnMap, out log);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "the repeated truck, cluster " + second.Id + ", against the first, " + log + "; the repeat answered " + Replies());
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // A repeat at a GPS entry as the game copies it to the clipboard
            // (MyGps.ConvertToString): a name with a space, the coordinates as double.ToString
            // in the invariant culture, and the colour. Pasted without quotes; on the other
            // side of the first truck from the second.
            ClusterRecord fromGps = null;
            Vector3D point = Vector3D.Zero;
            for (int i = 1; i <= MostSites && fromGps == null; i++)
            {
                Vector3D written = OnPlanet(angle - 0.003 * i);
                string[] coordinates = { written.X.ToString(Invariant), written.Y.ToString(Invariant), written.Z.ToString(Invariant) };
                point = new Vector3D(double.Parse(coordinates[0], Invariant), double.Parse(coordinates[1], Invariant), double.Parse(coordinates[2], Invariant));
                string line = "/sy repeat " + first.Id + " at GPS:Repeat site " + i + ":" + string.Join(":", coordinates) + ":#FF75C9F1:";
                HashSet<long> liveBefore = LiveIds();
                foreach (string step in Command(server, line))
                    yield return step;

                if (_replies[0] != Truck + " (ScrapyardExample), seed 5, at " + Text(point))
                {
                    yield return "'" + line + "' answered " + Replies() + "; expected the place " + Text(point);
                    yield break;
                }

                if (_replies[1].StartsWith("ERROR  not placed: ", StringComparison.Ordinal))
                    continue;

                ClusterRecord made = MadeSince(liveBefore);
                if (_replies.Count != 2 || made == null || _replies[1] != Spawned(2, made) || _table.Live.Count != 3)
                {
                    yield return "'" + line + "' gave " + Replies() + " and the table has " + _table.Live.Count + " live records, expected 3";
                    yield break;
                }

                fromGps = _table.Live[_table.Live.Count - 1];
                MyLog.Default.WriteLineAndConsole(LogPrefix + "'" + line + "' answered " + Replies());
            }

            if (fromGps == null)
            {
                yield return "the repeat at a GPS entry found no ground at " + MostSites + " sites; the last answer was " + Replies();
                yield break;
            }

            if (fromGps == first || fromGps == second || fromGps.Structure != first.Structure || fromGps.Seed != first.Seed || fromGps.Site != point)
            {
                yield return "the repeat at a GPS entry has the record of cluster " + fromGps.Id + " with structure " + fromGps.Structure + ", seed " + fromGps.Seed + ", site " + Text(fromGps.Site)
                    + "; expected a new one with " + first.Structure + ", seed " + first.Seed + " and the entry's point " + Text(point);
                yield break;
            }

            // Both a never-issued ID and an ended record have no live repeat inputs.
            List<IMyCubeGrid> before = Mine();
            var ended = _table.Open(_table.TakeId(), new ClusterPlan());
            _table.Placed(ended.Id);
            if (_table.Cluster(ended.Id) != null)
            {
                yield return "the empty cluster did not end";
                yield break;
            }
            foreach (long id in new[] { 999999L, ended.Id })
            {
                string command = "/sy repeat " + id;
                string noLive = "ERROR  No live cluster has ID " + id + ". See /sy clusters for live IDs. "
                    + "If debug logging was on at spawn, the world log may still have the seed and site. "
                    + "Use /sy debug on for future spawns.";
                _replies.Clear();
                server.Run(command, 0, _replies.Add);
                for (int i = 0; i < QuietTicks; i++)
                    yield return null;
                MyLog.Default.WriteLineAndConsole(LogPrefix + command + " answered " + Replies());
                if (_replies.Count != 1 || _replies[0] != noLive || Encoding.UTF8.GetByteCount(noLive) > CommandWire.MostLineBytes
                    || Mine().Count != before.Count)
                {
                    yield return command + " gave " + Replies() + " and " + (Mine().Count - before.Count) + " grids";
                    yield break;
                }
            }

            // A record whose structure the content no longer has: the lookup's own error.
            ContentRegistry noTruck = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            OwnerCheck.Apply(noTruck, new GameFactions());
            noTruck.Structures.Remove(TruckKey);
            _replies.Clear();
            new CommandServer(noTruck, new GameFactions(), _runner, _tracker, id => true).Run("/sy repeat " + first.Id, 0, _replies.Add);
            for (int i = 0; i < QuietTicks; i++)
                yield return null;
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy repeat " + first.Id + " without its structure answered " + Replies());
            if (_replies.Count != 1 || !_replies[0].StartsWith("ERROR  there is no structure '" + TruckKey + "'. There are ", StringComparison.Ordinal) || Mine().Count != before.Count)
            {
                yield return "a repeat of a structure the content no longer has gave " + Replies() + " and " + (Mine().Count - before.Count) + " grids";
                yield break;
            }

            // A record that names neither theme nor structure, as only a damaged or edited
            // save gives one: a plan without theme and pieces opens one. The answer is a line
            // of its own, not the error of a command that failed.
            ClusterRecord empty = _table.Open(_table.TakeId(), new ClusterPlan());
            string noKeys = "ERROR  the record of cluster " + empty.Id + " names no theme and no structure, so it can't be repeated";
            _replies.Clear();
            server.Run("/sy repeat " + empty.Id, 0, _replies.Add);
            for (int i = 0; i < QuietTicks; i++)
                yield return null;
            _table.Discard(empty.Id);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy repeat " + empty.Id + " of a record without keys answered " + Replies());
            if (_replies.Count != 1 || _replies[0] != noKeys || Mine().Count != before.Count)
            {
                yield return "a repeat of a record without theme and structure gave " + Replies() + " and " + (Mine().Count - before.Count) + " grids; expected '" + noKeys + "'";
                yield break;
            }

            // A record whose site and centre are no numbers, as only a damaged save gives one
            // (the table's text reads NaN): refused with a line of its own, not planned at.
            var nowherePlan = new ClusterPlan { Site = new Vector3D(double.NaN, 0, 0), Centre = new Vector3D(0, double.PositiveInfinity, 0) };
            nowherePlan.Pieces.Add(new PlannedPiece { Structure = ScrapyardSession.Content.Structures[TruckKey] });
            ClusterRecord nowhere = _table.Open(_table.TakeId(), nowherePlan);
            string noSite = "ERROR  the record of cluster " + nowhere.Id + " has a site or a centre that is not a finite number, so it can't be repeated";
            _replies.Clear();
            server.Run("/sy repeat " + nowhere.Id, 0, _replies.Add);
            for (int i = 0; i < QuietTicks; i++)
                yield return null;
            _table.Discard(nowhere.Id);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "/sy repeat " + nowhere.Id + " of a record whose site is no number answered " + Replies());
            if (_replies.Count != 1 || _replies[0] != noSite || Mine().Count != before.Count)
            {
                yield return "a repeat of a record whose site is no number gave " + Replies() + " and " + (Mine().Count - before.Count) + " grids; expected '" + noSite + "'";
                yield break;
            }

            // Here from the server itself, which has no place: a line that says the repeat
            // needs none.
            string here = "/sy repeat " + first.Id + " here";
            _replies.Clear();
            server.Run(here, 0, _replies.Add);
            for (int i = 0; i < QuietTicks; i++)
                yield return null;
            MyLog.Default.WriteLineAndConsole(LogPrefix + "'" + here + "' answered " + Replies());
            if (_replies.Count != 1 || _replies[0] != NoPlaceHere || Mine().Count != before.Count)
            {
                yield return "'" + here + "' gave " + Replies() + " and " + (Mine().Count - before.Count) + " grids; expected '" + NoPlaceHere + "'";
                yield break;
            }

            // Last, since the new truck comes into the first and may throw it about: without
            // a place the repeat is at the record's own site.
            string again = "/sy repeat " + first.Id;
            HashSet<long> beforeAgain = LiveIds();
            foreach (string step in Command(server, again))
                yield return step;

            ClusterRecord third = _table.Live[_table.Live.Count - 1];
            ClusterRecord madeAgain = MadeSince(beforeAgain);
            MyLog.Default.WriteLineAndConsole(LogPrefix + "'" + again + "' answered " + Replies());
            if (_replies.Count != 2 || _replies[0] != Truck + " (ScrapyardExample), seed 5, at " + Text(first.Site)
                || madeAgain == null || _replies[1] != Spawned(2, madeAgain))
            {
                yield return "'" + again + "' gave " + Replies() + "; expected it at the first truck's site " + Text(first.Site) + ", planned and spawned as the cluster it made";
                yield break;
            }

            if (third == first || third == second || third == fromGps || third.Theme != null || third.Structure != first.Structure || third.Seed != first.Seed || third.Site != first.Site)
            {
                yield return "after '" + again + "' the newest record is cluster " + third.Id + " with theme " + (third.Theme ?? "none") + ", structure " + third.Structure + ", seed " + third.Seed
                    + ", site " + Text(third.Site) + "; expected a new one with no theme, " + first.Structure + ", seed " + first.Seed + " and the first's site " + Text(first.Site);
            }
        }

        // How a grid stood: on the map of its record's site, and in the world.
        private sealed class Pose
        {
            public Vector2D Spot, Facing;
            public MatrixD World;
        }

        private const string Anchor = "piece 0 grid 0";

        // How each grid of a record stands, by "piece <n> grid <n>". A grid not in the world is left out.
        private Dictionary<string, Pose> OnMap(ClusterRecord record)
        {
            var frame = new MapFrame(new PlanetTerrain(_planet), record.Site);
            var poses = new Dictionary<string, Pose>();
            foreach (TrackedGrid grid in record.Grids)
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                if (entity == null || entity.MarkedForClose)
                    continue;

                MatrixD world = entity.WorldMatrix;
                Vector3D offset = world.Translation - frame.Origin;
                poses["piece " + grid.Piece + " grid " + grid.Grid] = new Pose
                {
                    Spot = new Vector2D(Vector3D.Dot(offset, frame.Right), -Vector3D.Dot(offset, frame.Forward)),
                    Facing = new Vector2D(Vector3D.Dot(world.Forward, frame.Right), -Vector3D.Dot(world.Forward, frame.Forward)),
                    World = world,
                };
            }

            return poses;
        }

        // The repeat's grids against the first's of the same piece and prefab index. The
        // truck, the anchor, by its spot and heading on the map of its own site: what the
        // seed gives. Every other grid by where it stands and how it is turned against the
        // truck: on a map a grid high on the truck moves with the slope of the ground under
        // it, which is the site's and not the seed's. Null when all are within the allowance.
        private static string SameOnMap(Dictionary<string, Pose> first, Dictionary<string, Pose> second, out string log)
        {
            log = "";
            if (first == null || second == null || first.Count != second.Count || !first.ContainsKey(Anchor) || !second.ContainsKey(Anchor))
            {
                return "the first truck's grids in the world were " + (first == null ? "not seen" : first.Count + "") + " and the repeat's " + (second == null ? "not seen" : second.Count + "")
                    + "; expected the same number, the anchor's among them";
            }

            var measured = new List<string>();
            string wrong = null;
            foreach (KeyValuePair<string, Pose> pose in first)
            {
                Pose other;
                if (!second.TryGetValue(pose.Key, out other))
                    return "the repeat has no " + pose.Key + " in the world";

                double moved, turned, mostMoved, mostTurned;
                if (pose.Key == Anchor)
                {
                    moved = Vector2D.Distance(pose.Value.Spot, other.Spot);
                    turned = Math.Abs(Math.IEEERemainder(Math.Atan2(other.Facing.X, -other.Facing.Y) - Math.Atan2(pose.Value.Facing.X, -pose.Value.Facing.Y), 2 * Math.PI)) * 180 / Math.PI;
                    mostMoved = AnchorMoved;
                    mostTurned = AnchorTurned;
                }
                else
                {
                    MatrixD on1 = pose.Value.World * MatrixD.Invert(first[Anchor].World), on2 = other.World * MatrixD.Invert(second[Anchor].World);
                    moved = Vector3D.Distance(on1.Translation, on2.Translation);
                    turned = Math.Max(Angle(on1.Forward, on2.Forward), Angle(on1.Up, on2.Up));
                    mostMoved = OnTruckMoved;
                    mostTurned = OnTruckTurned;
                }

                measured.Add(pose.Key + " " + moved.ToString("0.0000", Invariant) + " m " + turned.ToString("0.000", Invariant) + " degrees");
                if (wrong == null && (moved > mostMoved || turned > mostTurned))
                {
                    wrong = "the repeat's " + pose.Key + " stood " + moved.ToString("0.000", Invariant) + " m from where the first's stood and was turned by " + turned.ToString("0.00", Invariant)
                        + " degrees (" + (pose.Key == Anchor ? "on the map of its site" : "against its truck") + "); allowed are " + mostMoved.ToString(Invariant) + " m and "
                        + mostTurned.ToString(Invariant) + " degrees";
                }
            }

            log = "the truck on the map of its site, the rest against its truck: " + string.Join(", ", measured);
            return wrong;
        }

        private static double Angle(Vector3D a, Vector3D b)
        {
            return Math.Acos(Math.Max(-1, Math.Min(1, Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b))))) * 180 / Math.PI;
        }

        // A place on the ground's average height, at an angle around the planet's axis.
        private Vector3D OnPlanet(double angle)
        {
            return _planet.PositionComp.GetPosition() + Vector3D.Normalize(new Vector3D(Math.Cos(angle), 0.2, Math.Sin(angle))) * _planet.AverageRadius;
        }

        private struct Refusal
        {
            public readonly CommandServer Server;
            public readonly string Line, Says;

            public Refusal(CommandServer server, string line, string says)
            {
                Server = server;
                Line = line;
                Says = says;
            }
        }

        private List<string> Rows()
        {
            var rows = new List<string>();
            foreach (string body in _replies)
                rows.AddRange(body.Split('\n'));
            return rows;
        }

        // A spawn must give progress immediately and a separate completion later.
        private IEnumerable<string> Command(CommandServer server, string line)
        {
            _replies.Clear();
            server.Run(line, 0, _replies.Add);
            int start = _tick;
            if (_replies.Count != 1 || !_replies[0].Contains(", seed "))
            {
                yield return "expected immediate spawn progress, got " + Replies();
                yield break;
            }
            while (_replies.Count < 2)
            {
                if (_tick - start > MostTicks)
                {
                    yield return "'" + line + "' had answered " + Replies() + " after " + MostTicks + " ticks";
                    yield break;
                }

                yield return null;
            }
        }

        // Removes what was spawned and lets the game take it out.
        private IEnumerable<string> Clear()
        {
            Sweep();
            for (int i = 0; i < 5; i++)
                yield return null;
        }

        // "<n> live, <m> ended", the totals for the server itself.
        private static bool IsTotals(string line)
        {
            int number;
            string[] words = line.Split(' ');
            return words.Length == 4 && int.TryParse(words[0], NumberStyles.None, Invariant, out number) && words[1] == "live,"
                && int.TryParse(words[2], NumberStyles.None, Invariant, out number) && words[3] == "ended";
        }

        // The ids of the case's live clusters, to tell the one a command makes.
        private HashSet<long> LiveIds()
        {
            var ids = new HashSet<long>();
            foreach (ClusterRecord record in _table.Live)
                ids.Add(record.Id);
            return ids;
        }

        // The one live cluster whose id is not among those given; null when there is none or more.
        private ClusterRecord MadeSince(HashSet<long> before)
        {
            ClusterRecord made = null;
            foreach (ClusterRecord record in _table.Live)
            {
                if (before.Contains(record.Id))
                    continue;
                if (made != null)
                    return null;
                made = record;
            }

            return made;
        }

        // The summary of a spawn that added every piece of its plan.
        private static string Spawned(int pieces, ClusterRecord made)
        {
            return "Cluster #" + made.Id.ToString(Invariant) + " spawned (" + pieces + (pieces == 1 ? " grid)" : " grids)");
        }

        private string Replies()
        {
            return _replies.Count + " messages: ['" + string.Join("', '", _replies) + "']";
        }

        private static string Text(Vector3D place)
        {
            return place.X.ToString("G17", Invariant) + " " + place.Y.ToString("G17", Invariant) + " " + place.Z.ToString("G17", Invariant);
        }

        private List<IMyCubeGrid> Mine()
        {
            var mine = new List<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (!_before.Contains(entity.EntityId) && !entity.MarkedForClose)
                    mine.Add((IMyCubeGrid)entity);
            }

            return mine;
        }

        private void Sweep()
        {
            foreach (IMyCubeGrid grid in Mine())
                grid.Close();
        }
    }
}
