using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Commands
{
    /// <summary>Runs the engine's chat commands on the server. Game thread only.</summary>
    public sealed class CommandServer
    {
        /// <summary>The one message id of the engine, for commands to the server and for their replies.</summary>
        public const ushort Channel = 21337;

        /// <summary>What someone gets who is no admin.</summary>
        public const string AdminsOnly = "Scrapyard commands are for the admins of this server";

        /// <summary>A place this far over a planet's highest ground is not on it, in metres.</summary>
        private const double MostOverPlanet = 1000;

        /// <summary>
        /// The two forms of a place given with at, as the errors name them to one who has no
        /// place of their own; the third form, here, is that place.
        /// </summary>
        private const string PlaceForms = "at <x> <y> <z> or at <GPS entry>";

        /// <summary>What /sy director gets in a session without a director.</summary>
        public const string NoDirector = "the director is not running in this session";

        private const string HereHasNone = "here has no place for you: give at <x> <y> <z> or at <GPS entry>, or no place for the cluster's own site";

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly ContentRegistry _content;
        private readonly IFactions _factions;
        private readonly SpawnRunner _spawns;
        private readonly ClusterTracker _tracker;
        private readonly Func<ulong, bool> _isAdmin;
        private readonly Director _director;
        private readonly IDirectorWorld _world;
        private readonly Func<long, bool> _lootDue;
        private readonly Random _seeds = new Random();

        // Who was told once that they are no admin: neither the log nor the network is filled by asking again.
        private readonly HashSet<ulong> _refused = new HashSet<ulong>();

        /// <param name="tracker">Whose table /sy clusters lists and /sy repeat looks in: the one that hears of what <paramref name="spawns"/> spawns.</param>
        /// <param name="isAdmin">Whether the user with this Steam id may give commands.</param>
        /// <param name="director">What /sy director tells of and switches; its clock is the tracker's table. Null: the session has none.</param>
        /// <param name="world">The director's players and planets, for its status. Null: none are known.</param>
        /// <param name="lootDue">Whether a cluster's loot is still due, for /sy clusters. Null: the list says nothing of loot.</param>
        public CommandServer(ContentRegistry content, IFactions factions, SpawnRunner spawns, ClusterTracker tracker, Func<ulong, bool> isAdmin,
            Director director = null, IDirectorWorld world = null, Func<long, bool> lootDue = null)
        {
            _content = content;
            _factions = factions;
            _spawns = spawns;
            _tracker = tracker;
            _isAdmin = isAdmin;
            _director = director;
            _world = world;
            _lootDue = lootDue;
        }

        /// <summary>
        /// A message from a client (see <see cref="CommandWire"/>). Whoever is no admin is
        /// told so, once in a session, and nothing of the message is read.
        /// <paramref name="reply"/> gets the message's ticket and a line of answer, for
        /// every line, some of them ticks later.
        /// </summary>
        public void Receive(byte[] data, ulong sender, Action<string, string> reply)
        {
            if (!_isAdmin(sender))
            {
                if (!_refused.Add(sender))
                    return;

                MyLog.Default.WriteLineAndConsole("Scrapyard: refused a command from " + sender + ", who is no admin. Further ones are refused without a word");

                // No ticket was read: the line goes out with none, and the client shows this one line as it is.
                reply(null, AdminsOnly);
                return;
            }

            string ticket, text;
            if (CommandWire.TryUnpack(data, out ticket, out text))
                Run(text, sender, line => reply(ticket, line));
            else
                MyLog.Default.WriteLineAndConsole("Scrapyard: a message from " + sender + " is no command as the engine's client sends it (" + (data == null ? 0 : data.Length) + " bytes); dropped");
        }

        /// <summary>
        /// Runs a typed line without asking who may. <paramref name="sender"/> 0: the server
        /// itself or a test, which has no place of its own. Every line of the answer, also one
        /// ticks later, is fitted to <see cref="CommandWire.MostLineBytes"/>: what it repeats
        /// of content, records and errors has no bound of its own, and a client drops a
        /// message that is too long without a word. One who plays on the server gets the same
        /// lines as an admin far away.
        /// </summary>
        public void Run(string text, ulong sender, Action<string> reply)
        {
            Answer(text, sender, line => reply(CommandWire.Fit(line, CommandWire.MostLineBytes)));
        }

        private void Answer(string text, ulong sender, Action<string> reply)
        {
            AdminCommand command;
            string error;
            if (!AdminCommands.TryParse(text, out command, out error))
            {
                reply(error ?? "that is no Scrapyard command. /sy help shows them");
                return;
            }

            MyLog.Default.WriteLineAndConsole("Scrapyard: command from " + sender + ": " + text.Trim());
            if (command.Kind == CommandKind.Help)
            {
                foreach (string line in AdminCommands.Help.Split('\n'))
                    reply(line);
                return;
            }

            try
            {
                if (command.Kind == CommandKind.Clusters)
                    error = Clusters(command, sender, reply);
                else if (command.Kind == CommandKind.Repeat)
                    error = Repeat(command, sender, reply);
                else if (command.Kind == CommandKind.Director)
                    error = DirectorCommand(command, sender, reply);
                else
                    error = Spawn(command, sender, reply);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: a command failed: " + e);
                error = "that failed with an error, which is in the server's log: " + e.Message;
            }

            if (error != null)
                reply(error);
        }

        // The live clusters near the one who typed. The server itself or a test gets every
        // one; a player with no place in the world, dead or controlling nothing, the first
        // few, since each line is a message of the chat.
        private string Clusters(AdminCommand command, ulong sender, Action<string> reply)
        {
            List<string> lines;
            Vector3D place, facing;
            string error;
            if (sender == 0)
            {
                lines = ClusterList.Lines(_tracker.Table, null, Vector3D.Zero, command.Within ?? ClusterList.DefaultWithin, _lootDue);
            }
            else if (!PlaceOf(sender, false, out place, out facing, out error))
            {
                lines = ClusterList.Unplaced(_tracker.Table, command.Within != null, _lootDue);
            }
            else
            {
                MyPlanet planet = MyGamePruningStructure.GetClosestPlanet(place);
                Vector3D up = planet == null ? Vector3D.Zero : Vector3D.Normalize(place - planet.PositionComp.GetPosition());
                lines = ClusterList.Lines(_tracker.Table, place, up, command.Within ?? ClusterList.DefaultWithin, _lootDue);
            }

            foreach (string line in lines)
                reply(line);
            return null;
        }

        // The director's status, or its switch, whose answer is the status's first line alone.
        // The status only reads: of the director, the world's players, read once here, and
        // its planets.
        private string DirectorCommand(AdminCommand command, ulong sender, Action<string> reply)
        {
            if (_director == null)
                return NoDirector;

            if (command.Switch != null)
            {
                _director.Enabled = command.Switch.Value;
                reply(DirectorStatus.Header(_director));
                return null;
            }

            var places = new List<PlayerState>();
            Func<long, PlanetGround> planet = id => null;
            if (_world != null)
            {
                _world.Players(places);
                planet = _world.Planet;
            }

            // 0 for the server itself, and for a Steam id the game knows no identity of.
            long requester = sender == 0 ? 0 : MyAPIGateway.Players.TryGetIdentityId(sender);
            foreach (string line in DirectorStatus.Lines(_director, _tracker.Table, places, planet, requester))
                reply(line);
            return null;
        }

        // Plans a live cluster's theme or structure again with its seed, as /sy theme or
        // /sy structure would with both given. At its own site, with the cluster still
        // there, the new one comes into the old: that is what was asked for. With here it
        // has no place, and comes ahead of the one who typed as a theme without one does.
        private string Repeat(AdminCommand command, ulong sender, Action<string> reply)
        {
            long id = command.Cluster.Value;
            ClusterRecord record = _tracker.Table.Cluster(id);
            if (record == null)
                return "no live cluster has the id " + id.ToString(Invariant) + ". /sy clusters lists them; a cluster that has ended can only be repeated from the seed and place in the server's log";

            // Only a damaged or edited save gives such a record: the table's text takes a
            // cluster line with both keys empty.
            if (record.Theme == null && record.Structure == null)
                return "the record of cluster " + id.ToString(Invariant) + " names no theme and no structure, so it can't be repeated";

            // The same: the table's text reads NaN and infinities, so that it reads back
            // whatever it wrote. Such a site is no place to plan at, and the repeat does not
            // use the centre; but a record with either is damaged, so it is refused also
            // with here or at, rather than repeated from what is left of it. The admin learns
            // that the record is damaged and can give the theme or structure and the seed.
            if (!record.Site.IsValid() || !record.Centre.IsValid())
                return "the record of cluster " + id.ToString(Invariant) + " has a site or a centre that is not a finite number, so it can't be repeated";

            // The record's keys are full keys, which the lookup takes as they are, or says
            // why the content no longer has them.
            var again = new AdminCommand
            {
                Kind = record.Theme != null ? CommandKind.Theme : CommandKind.Structure,
                Id = record.Theme ?? record.Structure,
                Seed = record.Seed,
                At = command.Here ? (Vector3D?)null : command.At ?? record.Site,
            };
            return Spawn(again, sender, reply, command.Here);
        }

        // Returns what is in the way, or null when the cluster is on its way. repeatHere: see PlaceOf.
        private string Spawn(AdminCommand command, ulong sender, Action<string> reply, bool repeatHere = false)
        {
            string error;
            ThemeDef theme = null;
            StructureDef structure = null;
            string owner;
            if (command.Kind == CommandKind.Theme)
            {
                string key = ContentLookup.Key(_content.Themes, command.Id, "theme", out error, _content.Log, Kinds.Theme);
                if (key == null)
                    return error;

                theme = _content.Themes[key];
                owner = theme.Owner;
            }
            else
            {
                string key = ContentLookup.Key(_content.Structures, command.Id, "structure", out error, _content.Log, Kinds.Structure);
                if (key == null)
                    return error;

                // With no theme around it, a structure belongs to the faction its mod states for all its themes.
                structure = _content.Structures[key];
                ModContent mod;
                owner = _content.Known.TryGetValue(structure.Mod, out mod) && mod != null ? mod.Defaults.Owner : null;
                if (owner == null)
                    return "mod '" + structure.Mod + "' states no Owner in its Defaults, so a structure of it spawned alone would have no faction";
            }

            long? founder = _factions.FounderOf(owner);
            if (founder == null)
                return "the faction '" + owner + "' that would own it does not exist in this world";
            if (founder == 0)
                return "the faction '" + owner + "' that would own it has no founder, so its grids would belong to nobody";

            // With no place given: ahead of the one who typed, once the anchor is known.
            Vector3D site, facing = Vector3D.Zero;
            if (command.At != null)
                site = command.At.Value;
            else if (!PlaceOf(sender, repeatHere, out site, out facing, out error))
                return error;

            MyPlanet planet = MyGamePruningStructure.GetClosestPlanet(site);
            double over = planet == null ? 0 : Vector3D.Distance(site, planet.PositionComp.GetPosition()) - planet.MaximumRadius;
            if (planet == null || over > MostOverPlanet)
            {
                return "the place is on no planet" + (planet == null ? "" : ": it is " + (over / 1000).ToString("0.#", Invariant) + " km over the highest ground of the nearest")
                    + ". Clusters stand on planets";
            }

            int seed = command.Seed ?? _seeds.Next();
            var terrain = new PlanetTerrain(planet);
            RolledCluster rolled = theme != null
                ? ClusterRoll.Roll(_content, theme, terrain.Info, seed)
                : ClusterRoll.RollStructure(_content, structure, terrain.Info, seed);
            if (rolled == null)
                return "the theme '" + theme.Key + "' is not for this planet (" + terrain.Info.Generator + "), or its anchor has nothing to give here";

            if (command.At == null)
            {
                Vector3D up = Vector3D.Normalize(site - planet.PositionComp.GetPosition());
                site = SpawnPlace.Ahead(site, facing, up, rolled.Anchor.Pieces[0].Structure.Piece.Box);
            }

            Definition what = theme ?? (Definition)structure;
            // 17 digits: with fewer a number does not always come back as it was.
            reply(what.Id + " (" + what.Mod + "), seed " + seed.ToString(Invariant) + ", at " + site.X.ToString("G17", Invariant) + " " + site.Y.ToString("G17", Invariant) + " "
                + site.Z.ToString("G17", Invariant));
            try
            {
                _spawns.PlanAndSpawn(rolled, planet, site, founder.Value, (plan, job, rejection) => Ended(plan, job, rejection, reply));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: a command could not be started: " + e);
                return "that failed with an error, which is in the server's log: " + e.Message;
            }

            return null;
        }

        // The runner's callback. Whatever goes wrong in a reply must not reach the runner.
        private static void Ended(ClusterPlan plan, SpawnJob job, string rejection, Action<string> reply)
        {
            try
            {
                if (plan == null)
                {
                    reply("not placed: " + rejection);
                    return;
                }

                reply("planned " + Pieces(plan.Pieces.Count) + (plan.Dropped.Count > 0 ? ", " + plan.Dropped.Count + " left out" : ""));

                int added = 0;
                foreach (PieceOutcome outcome in job.Outcomes)
                {
                    if (outcome == PieceOutcome.Added)
                        added++;
                }

                reply(added == plan.Pieces.Count
                    ? "spawned " + Pieces(added)
                    : "spawned " + added + " of " + Pieces(plan.Pieces.Count) + (job.Failures.Count > 0 ? ": " + job.Failures[0] : ""));
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: a command's reply failed: " + e);
            }
        }

        private static string Pieces(int count)
        {
            return count + (count == 1 ? " piece" : " pieces");
        }

        // Where the one who typed is and which way they face: what they control (their
        // character, or the cockpit they sit in). Not their spectator camera. repeatHere: the
        // place is for /sy repeat <id> here, which needs none, since without one it is at the
        // cluster's own site; the error says so in place of asking for one.
        private static bool PlaceOf(ulong sender, bool repeatHere, out Vector3D place, out Vector3D facing, out string error)
        {
            place = Vector3D.Zero;
            facing = Vector3D.Zero;
            error = null;
            var players = new List<IMyPlayer>();
            if (sender != 0)
                MyAPIGateway.Players.GetPlayers(players, player => player.SteamUserId == sender && !player.IsBot);

            if (players.Count == 0)
            {
                error = "you have no place in the world, so " + (repeatHere ? HereHasNone : "the command needs one: " + PlaceForms);
                return false;
            }

            // The game gives zero for a player who controls nothing.
            place = players[0].GetPosition();
            if (place == Vector3D.Zero)
            {
                error = "you control nothing in the world, so " + (repeatHere ? HereHasNone : "the command needs a place: " + PlaceForms);
                return false;
            }

            IMyPlayer typed = players[0];
            IMyEntity body = typed.Controller != null && typed.Controller.ControlledEntity != null ? typed.Controller.ControlledEntity.Entity : null;
            body = body ?? typed.Character;
            if (body != null)
                facing = body.WorldMatrix.Forward;
            return true;
        }
    }
}
