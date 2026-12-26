using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Directing;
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
        public const string AdminsOnly = CommandChat.AdminsOnly;

        /// <summary>A place this far over a planet's highest ground is not on it, in metres.</summary>
        private const double MostOverPlanet = 1000;

        /// <summary>
        /// The two forms of a place given with at, as the errors name them to one who has no
        /// place of their own; the third form, here, is that place.
        /// </summary>
        private const string PlaceForms = "at <x> <y> <z> or at <GPS entry>";

        /// <summary>What /sy director gets in a session without a director.</summary>
        public const string NoDirector = Director.NotRunning;

        private const string HereHasNone = "here has no place for you: give at <x> <y> <z> or at <GPS entry>, or no place for the cluster's own site";

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal Action<string> Write = line => MyLog.Default.WriteLineAndConsole(line);

        private readonly ContentRegistry _content;
        private readonly IFactions _factions;
        private readonly SpawnRunner _spawns;
        private readonly ClusterTracker _tracker;
        private readonly Func<ulong, bool> _isAdmin;
        private readonly Director _director;
        private readonly IDirectorWorld _world;
        private readonly Func<long, bool> _lootDue;
        private readonly SettingsService _settings;

        // Who was told once that they are no admin: neither the log nor the network is filled by asking again.
        private readonly HashSet<ulong> _refused = new HashSet<ulong>();

        /// <param name="tracker">Whose table /sy clusters lists and /sy repeat looks in: the one that hears of what <paramref name="spawns"/> spawns.</param>
        /// <param name="isAdmin">Whether the user with this Steam id may give commands.</param>
        /// <param name="director">What /sy director tells of and switches, and what /sy spawn asks for a cluster; its clock is the tracker's table. Null: the session has none.</param>
        /// <param name="world">The director's players and planets, for its status. Null: none are known.</param>
        /// <param name="lootDue">Whether a cluster's loot is still due, for /sy clusters. Null: the list says nothing of loot.</param>
        public CommandServer(ContentRegistry content, IFactions factions, SpawnRunner spawns, ClusterTracker tracker, Func<ulong, bool> isAdmin,
            Director director = null, IDirectorWorld world = null, Func<long, bool> lootDue = null, SettingsService settings = null)
        {
            _content = content;
            _factions = factions;
            _spawns = spawns;
            _tracker = tracker;
            _isAdmin = isAdmin;
            _director = director;
            _world = world;
            _lootDue = lootDue;
            _settings = settings;
        }

        internal Action<ulong> AccessLost;

        // Draws the seeds of what is spawned, and the player of /sy spawn. A test gives one of its own.
        internal Random Seeds = new Random();
        internal Func<ulong, IToolInventory> Inventory = id => new ToolInventory(ScrapyardSession.LivePlayer(id));

        internal bool FirstRefusal(ulong sender)
        {
            AccessLost?.Invoke(sender);
            if (!_refused.Add(sender)) return false;
            Write("Scrapyard: refused a command from " + sender + ", who is no admin. Further ones are refused without a word");
            return true;
        }

        /// <summary>
        /// A message from a client (see <see cref="CommandWire"/>). Whoever is no admin is
        /// told so, once in a session, and nothing of the message is read.
        /// <paramref name="reply"/> gets the message's ticket and a message body, for
        /// every line, some of them ticks later.
        /// </summary>
        public void Receive(byte[] data, ulong sender, Action<string, string> reply)
        {
            if (!_isAdmin(sender))
            {
                if (!FirstRefusal(sender))
                    return;

                // No ticket was read: the line goes out with none, and the client shows this one line as it is.
                reply(null, AdminsOnly);
                return;
            }

            string ticket, text;
            if (CommandWire.TryUnpack(data, out ticket, out text))
                Run(text, sender, line => reply(ticket, line));
            else
                Write("Scrapyard: a message from " + sender + " is no command as the engine's client sends it (" + (data == null ? 0 : data.Length) + " bytes); dropped");
        }

        /// <summary>
        /// Runs a typed line without asking who may. <paramref name="sender"/> 0: the server
        /// itself or a test, which has no place of its own. Every message of the answer, also one
        /// ticks later, is fitted to <see cref="CommandWire.MostLineBytes"/>: what it repeats
        /// of content, records and errors has no bound of its own, and a client drops a
        /// message that is too long without a word. One who plays on the server gets the same
        /// lines as an admin far away.
        /// </summary>
        public void Run(string text, ulong sender, Action<string> reply)
        {
            AdminCommand command;
            string error;
            if (!AdminCommands.TryParse(text, out command, out error))
            {
                reply(CommandWire.Error(error ?? "that is no Scrapyard command. /sy help shows them"));
                return;
            }

            Write("Scrapyard: command from " + sender + ": " + text.Trim());
            if (command.Kind == CommandKind.Help)
            {
                var catalogue = CommandCatalogue.Default;
                CommandWire.SendLines(catalogue.HelpLines(), catalogue.HelpTopic, reply, true);
                return;
            }

            try
            {
                if (command.Kind == CommandKind.Tool)
                {
                    error = ToolGrant.Try(sender, _isAdmin, Inventory);
                    Write("Scrapyard: /sy tool: " + (error ?? ToolGrant.Granted));
                    if (error == null) reply(ToolGrant.Granted);
                }
                else if (command.Kind == CommandKind.Loot)
                    error = "Loot authoring needs a current client.";
                else if (command.Kind == CommandKind.Ground)
                    error = "Ground needs a current client.";
                else if (command.Kind == CommandKind.Measure)
                    error = "Measure needs the active camera. Retry on a current client.";
                else if (command.Copy)
                    error = "Clipboard service unavailable. Retry the command on a current client.";
                else if (command.Kind == CommandKind.Settings || command.Kind == CommandKind.Debug)
                {
                    if (_settings == null) error = "Settings unavailable this session.";
                    else
                    {
                        ReplySeverity severity;
                        var rows = _settings.Execute(command, out severity);
                        CommandWire.SendLines(rows, "Settings", reply, severity: severity);
                    }
                }
                else if (command.Kind == CommandKind.Clusters)
                    error = Clusters(command, sender, reply);
                else if (command.Kind == CommandKind.Repeat)
                    error = Repeat(command, sender, reply);
                else if (command.Kind == CommandKind.Director)
                    error = DirectorCommand(command, sender, reply);
                else if (command.Kind == CommandKind.Spawn)
                    error = _director == null ? NoDirector : _director.Request(Seeds, job => Requested(job, reply));
                else if (command.Kind == CommandKind.Theme || command.Kind == CommandKind.Structure)
                    error = Spawn(command, sender, reply);
                else error = "Unsupported command.";
            }
            catch (Exception e)
            {
                Write("Scrapyard: error: a command failed: " + e);
                error = "Command failed. Check the server log.";
            }

            if (error != null)
                reply(CommandWire.Error(error));
        }

        // The live clusters near the one who typed. The server itself or a test gets every
        // one; a player with no place in the world, dead or controlling nothing, the first
        // few to limit chat volume.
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

            CommandWire.SendLines(lines, "Clusters", reply);
            return null;
        }

        // The director's status, or its switch, which reports just the state.
        // The status only reads: of the director, the world's players, read once here, and
        // its planets.
        private string DirectorCommand(AdminCommand command, ulong sender, Action<string> reply)
        {
            if (_director == null)
                return NoDirector;

            if (command.Switch != null)
            {
                _director.Enabled = command.Switch.Value;
                _settings?.NoteTemporarySwitch();
                reply(_director.Enabled ? "Director on" : "Director off");
                return null;
            }

            var places = new List<PlayerState>();
            var game = _world as GameDirectorWorld;
            Func<long, PlanetGround> planet = id => game == null ? _world?.Planet(id) : game.ReadPlanet(id, false);
            long requester = sender == 0 ? 0 : MyAPIGateway.Players.TryGetIdentityId(sender);
            if (requester != 0)
            {
                if (game != null) game.ReadPlayers(places, false);
                else _world?.Players(places);
            }
            reply(CommandWire.FirstRow(DirectorStatus.Summary(_director, _tracker.Table.Now, places, planet, requester)));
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
                return "No live cluster has ID " + id.ToString(Invariant) + ". See /sy clusters for live IDs. "
                    + "If debug logging was on at spawn, the world log may still have the seed and site. "
                    + "Use /sy debug on for future spawns.";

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
            if (_factions.IsPlayer(founder.Value))
                return "the faction '" + owner + "' that would own it has a player as its founder, so its grids would belong to that player";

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

            int seed = command.Seed ?? Seeds.Next();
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

            string pose = theme != null ? "" : rolled.Anchor.Pieces[0].Structure.PoseText;
            reply(CommandWire.FirstRow(SpawnReply.Start(theme ?? (Definition)structure, pose, seed, site)));
            try
            {
                _spawns.PlanAndSpawn(rolled, planet, site, founder.Value, (plan, job, rejection) => Ended(plan, job, rejection, reply));
            }
            catch (Exception e)
            {
                Write("Scrapyard: error: a command could not be started: " + e);
                return "Could not start the spawn. Check the server log.";
            }

            return null;
        }

        // The runner's callback. Whatever goes wrong in a reply must not reach the runner.
        private void Ended(ClusterPlan plan, SpawnJob job, string rejection, Action<string> reply)
        {
            try
            {
                ReplySeverity severity;
                var rows = SpawnReply.Lines(plan, job, rejection, out severity);
                CommandWire.SendLines(rows, "Spawn", reply, severity: severity);
            }
            catch (Exception e)
            {
                Write("Scrapyard: error: a command's reply failed: " + e);
            }
        }

        // The end of a job of /sy spawn: only a failure is worth a word. A cluster that stands says
        // nothing, also one that lost some of its grids, which are in the log. Whatever goes
        // wrong here is caught by the director, which goes on.
        private static void Requested(PlacementJob job, Action<string> reply)
        {
            if (job.State == PlacementState.Spawned)
                return;

            ReplySeverity severity;
            var rows = SpawnReply.Lines(null, null, job.ReportFailure, out severity);
            CommandWire.SendLines(rows, "Spawn", reply, severity: severity);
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
