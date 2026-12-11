using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game;
using Scrapyard.Game.Commands;
using Scrapyard.Game.Content;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The two spawn commands, given to the session's command server as the server itself
    /// would give them: a theme with its seed and place spawns the recorded cluster and
    /// spawns it the same again, a structure comes with what its own slots bring, and a
    /// command that can't be run gives one line that says why and brings no grid.
    /// </summary>
    public sealed class CommandsTest : IGameTest
    {
        private const int MostTicks = 3000;
        private const int QuietTicks = 30;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly HashSet<long> _before = new HashSet<long>();
        private readonly List<string> _replies = new List<string>();
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private int _tick;

        public string Name
        {
            get { return "commands-spawn"; }
        }

        public int TimeoutTicks
        {
            get { return 14 * MostTicks; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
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

            Sweep();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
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

            CommandServer server = ScrapyardSession.Commands;
            if (server == null)
            {
                yield return "the session has no command server";
                yield break;
            }

            // Job 1 of the recorded plans.
            Vector3D centre = _planet.PositionComp.GetPosition();
            Vector3D farm = centre + Vector3D.Normalize(new Vector3D(-0.752, 0.245, -0.036)) * _planet.AverageRadius;
            string at = " at " + Text(farm);

            // --- help ---
            server.Run("/sy help", 0, _replies.Add);
            if (_replies.Count != 3 || !_replies[0].StartsWith("/sy theme <id>", StringComparison.Ordinal))
            {
                yield return "help gave " + Replies();
                yield break;
            }

            // --- a theme, and the same again ---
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
                "planned " + plan.Pieces.Count + " pieces" + (plan.Dropped.Count > 0 ? ", " + plan.Dropped.Count + " left out" : ""),
                "spawned " + plan.Pieces.Count + " pieces",
            };

            var firstPlaces = new List<MatrixD>();
            for (int round = 0; round < 2; round++)
            {
                string line = "/sy theme Farm seed 110" + at;
                foreach (string step in Command(server, line, 3))
                    yield return step;

                for (int i = 0; i < 3; i++)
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
                for (int i = 0; i < places.Count && round == 1; i++)
                {
                    if (places[i] != firstPlaces[i])
                    {
                        yield return "the same command put static piece " + i + " " + Vector3D.Distance(places[i].Translation, firstPlaces[i].Translation).ToString("G17", Invariant) + " m from where it was the first time, or turned it";
                        yield break;
                    }
                }

                foreach (string step in Clear())
                    yield return step;
            }

            // --- with no seed given, one is drawn and named ---
            foreach (string step in Command(server, "/sy theme \"ScrapyardExample/Farm\"" + at, 2))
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
            // The site is tried at a few places: a truck does not stand on every ground.
            bool stood = false;
            for (int i = 0; i < 12 && !stood; i++)
            {
                Vector3D site = centre + Vector3D.Normalize(new Vector3D(Math.Cos(0.4 + 0.01 * i), 0.2, Math.Sin(0.4 + 0.01 * i))) * _planet.AverageRadius;
                foreach (string step in Command(server, "/sy structure \"(NPC-SY) KCLang Truck #03\" seed 5 at " + Text(site), 2))
                    yield return step;

                if (_replies[0] != "(NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, at " + Text(site))
                {
                    yield return "the truck's command answered '" + _replies[0] + "'";
                    yield break;
                }

                if (_replies[1].StartsWith("not placed: ", StringComparison.Ordinal))
                    continue;

                List<IMyCubeGrid> grids = Mine();
                if (_replies.Count != 3 || _replies[1] != "planned 2 pieces" || _replies[2] != "spawned 2 pieces" || grids.Count != 2)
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
            }

            if (!stood)
            {
                yield return "the truck alone found no ground at 12 sites; the last answer was " + Replies();
                yield break;
            }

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

            Func<ContentRegistry, CommandServer> with = registry => new CommandServer(registry, new GameFactions(), ScrapyardSession.Spawns, id => true);
            Vector3D far = centre + Vector3D.Normalize(farm - centre) * (_planet.AverageRadius + 100000);
            var refused = new[]
            {
                new Refusal(server, "/sy theme Nope" + at, "there is no theme 'Nope'"),
                new Refusal(server, "/sy theme farm" + at, "Ids are told apart by case: there is ScrapyardExample/Farm"),
                new Refusal(server, "/sy structure Nope" + at, "there is no structure 'Nope'"),
                new Refusal(with(twoFarms), "/sy theme Farm" + at, "2 mods have a theme 'Farm': write ScrapyardExample/Farm or ScrapyardExampleAddOn/Farm"),
                new Refusal(server, "/sy theme Farm seed 110 at " + Text(far), "on no planet"),
                new Refusal(with(noWorks), "/sy theme Works" + at, "the theme 'Works' of mod 'ScrapyardExample' is written but not used: its Owner faction 'NOPE' does not exist"),
                new Refusal(server, "/sy theme Farm", "the command needs one: at <x> <y> <z>"),
                new Refusal(server, "/sy theme Farm seed 1.5" + at, "seed needs a whole number"),
                new Refusal(server, "hello", "that is no Scrapyard command"),
            };

            foreach (Refusal refusal in refused)
            {
                _replies.Clear();
                refusal.Server.Run(refusal.Line, 0, _replies.Add);
                for (int i = 0; i < QuietTicks; i++)
                    yield return null;

                if (_replies.Count != 1 || _replies[0].IndexOf(refusal.Says, StringComparison.Ordinal) < 0)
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

            // --- who is no admin is refused before anything is read, and told so once ---
            var guarded = new CommandServer(content, new GameFactions(), ScrapyardSession.Spawns, id => id == 7);
            Action<string, string> ticketed = (ticket, line) => _replies.Add((ticket ?? "none") + "|" + line);
            _replies.Clear();
            foreach (string line in new[] { "/sy theme Farm seed 110" + at, "/sy help", "no command at all" })
            {
                guarded.Receive(CommandWire.Pack("t8", line), 8, ticketed);
                for (int i = 0; i < QuietTicks; i++)
                    yield return null;

                if (_replies.Count != 1 || _replies[0] != "none|" + CommandServer.AdminsOnly || Mine().Count > 0)
                {
                    yield return "'" + line + "' from someone who is no admin gave " + Replies() + " and " + Mine().Count + " grids";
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

            // The same message from an admin is run, and every line of the answer has its ticket.
            _replies.Clear();
            guarded.Receive(CommandWire.Pack("t7", "/sy help"), 7, ticketed);
            if (_replies.Count != 3 || !_replies.TrueForAll(reply => reply.StartsWith("t7|/sy ", StringComparison.Ordinal) || reply.StartsWith("t7|An id", StringComparison.Ordinal)))
            {
                yield return "help from an admin through Receive gave " + Replies();
                yield break;
            }

            // What is no message of the engine's gets no answer.
            _replies.Clear();
            guarded.Receive(new byte[5000], 7, ticketed);
            guarded.Receive(Encoding.UTF8.GetBytes("/sy help"), 7, ticketed);
            guarded.Receive(null, 7, ticketed);
            if (_replies.Count != 0)
                yield return "data that is no message gave " + Replies();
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

        // Gives the line to the server and waits until the answer has this many lines and,
        // when it has a second line that is not a refusal, a third.
        private IEnumerable<string> Command(CommandServer server, string line, int atLeast)
        {
            _replies.Clear();
            server.Run(line, 0, _replies.Add);
            int start = _tick;
            while (_replies.Count < atLeast || _replies.Count == 2 && _replies[1].StartsWith("planned ", StringComparison.Ordinal))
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

        private string Replies()
        {
            return _replies.Count + " lines: ['" + string.Join("', '", _replies) + "']";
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
