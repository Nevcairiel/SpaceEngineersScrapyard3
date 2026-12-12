using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// The answer to /sy director: what the director is doing, in lines of the chat. It only
    /// reads: it makes no record, draws nothing, logs nothing and calls nothing of the
    /// director but its properties.
    /// </summary>
    public static class DirectorStatus
    {
        /// <summary>Players listed at most; one line says how many more there are.</summary>
        public const int MostPlayers = 8;

        /// <summary>Lines of themes at most; one line says how many more there are.</summary>
        public const int MostThemeLines = 20;

        /// <summary>
        /// The most bytes of UTF-8 in a line. A message on the wire carries
        /// <see cref="CommandWire.MostBytes"/> with its ticket, and a client drops a longer
        /// one without a word; this leaves room for the ticket.
        /// </summary>
        public const int MostLineBytes = 1900;

        private const string Cut = "…";
        private const string ThemesStart = "themes, landed of picked: ";

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>The first line: "the director is on, 2 in flight" or "the director is off".</summary>
        public static string Header(Director director)
        {
            return director.Enabled ? "the director is on, " + Whole(director.Jobs.Count) + " in flight" : "the director is off";
        }

        /// <summary>
        /// The lines of /sy director: the header, a line for each job in flight, a line for
        /// each player, at most <see cref="MostPlayers"/>, and the themes of this session.
        /// </summary>
        /// <param name="table">Whose clock the director's ticks are on.</param>
        /// <param name="places">The world's players as of now. Of an identity listed twice the first counts.</param>
        /// <param name="planet">The world's planet of an entity id, null for none: asked only for the planet of a player who is alive on it and has a travel point there.</param>
        /// <param name="requester">The identity id of the one who asked, whose line comes first. 0: none or not known.</param>
        public static List<string> Lines(Director director, ClusterTable table, IList<PlayerState> places, Func<long, PlanetGround> planet, long requester = 0)
        {
            var lines = new List<string> { Header(director) };
            long now = table.Now;

            // Each identity once, the first the world lists, as the director's run takes it.
            var connected = new Dictionary<long, PlayerState>();
            var connectedIds = new List<long>();
            foreach (PlayerState state in places)
            {
                if (connected.ContainsKey(state.Id))
                    continue;
                connected[state.Id] = state;
                connectedIds.Add(state.Id);
            }

            var records = new Dictionary<long, PlayerTravel>();
            var offlineIds = new List<long>();
            foreach (PlayerTravel record in director.Players)
            {
                records[record.Id] = record;
                if (!connected.ContainsKey(record.Id))
                    offlineIds.Add(record.Id);
            }

            foreach (PlacementJob job in director.Jobs)
                lines.Add(Fit(JobLine(job, connected, director.Settings)));

            // The one who asked first, when they have a line at all; then the connected
            // players by id, then the records of those not connected by id.
            connectedIds.Sort();
            offlineIds.Sort();
            bool requesterFirst = requester != 0 && (connected.ContainsKey(requester) || records.ContainsKey(requester));
            var order = new List<long>();
            if (requesterFirst)
                order.Add(requester);
            foreach (long id in connectedIds)
            {
                if (!requesterFirst || id != requester)
                    order.Add(id);
            }

            foreach (long id in offlineIds)
            {
                if (!requesterFirst || id != requester)
                    order.Add(id);
            }

            if (order.Count == 0)
                lines.Add("no players");
            for (int i = 0; i < order.Count && i < MostPlayers; i++)
            {
                long id = order[i];
                PlayerState state;
                bool isConnected = connected.TryGetValue(id, out state);
                PlayerTravel record;
                records.TryGetValue(id, out record);
                lines.Add(Fit(PlayerLine(director, now, id, isConnected, state, record, planet)));
            }

            if (order.Count > MostPlayers)
                lines.Add("and " + Whole(order.Count - MostPlayers) + " more");

            Themes(director, lines);
            return lines;
        }

        // "job 3 for Sam, Farm (ScrapyardExample), seed 123, 7 of 24 candidates tried"
        private static string JobLine(PlacementJob job, Dictionary<long, PlayerState> connected, DirectorSettings settings)
        {
            var text = new StringBuilder("job ").Append(Whole(job.Id)).Append(" for ").Append(Who(job.Player, connected)).Append(", ");
            if (job.Theme != null)
                text.Append(Clean(ClusterList.Named(job.Theme.Key))).Append(", ");
            text.Append("seed ").Append(job.Seed.ToString(Invariant)).Append(", ");

            // By the placement's state first: the runner's callback can end a spawn a tick
            // before the director takes the job out.
            if (job.State == PlacementState.Spawned)
                text.Append("spawned, finishing");
            else if (job.State == PlacementState.Failed)
                text.Append("failed, finishing");
            else if (job.Spawning)
                text.Append("spawning");
            else if (job.Theme == null)
                text.Append("queued");
            else
                text.Append(Whole(job.Candidates)).Append(" of ").Append(Whole(settings.MaxCandidatesPerJob)).Append(" candidates tried");
            return text.ToString();
        }

        // A job's player by name when connected, by identity id when not.
        private static string Who(long id, Dictionary<long, PlayerState> connected)
        {
            PlayerState state;
            return connected.TryGetValue(id, out state) ? Name(state) : Whole(id);
        }

        // As the game shows them; by identity id when the game gives no name.
        private static string Name(PlayerState state)
        {
            return string.IsNullOrEmpty(state.Name) ? Whole(state.Id) : Clean(state.Name);
        }

        // "Sam: in a safe zone, 4210 of 6000 m from the travel point, attempt open, retry not before 42 s"
        private static string PlayerLine(Director director, long now, long id, bool isConnected, PlayerState state, PlayerTravel record, Func<long, PlanetGround> planet)
        {
            var facts = new List<string>();
            string who = isConnected ? Name(state) : Whole(id) + ", offline";

            // Where they are.
            if (isConnected && !state.Alive)
            {
                facts.Add("dead");
            }
            else if (isConnected)
            {
                if (state.Planet == 0)
                    facts.Add("not on a planet");
                if (state.InSafeZone)
                    facts.Add("in a safe zone");
            }

            if (record == null)
            {
                facts.Add("new to the director, first attempt free");
                return who + ": " + string.Join(", ", facts);
            }

            // The way, from where they are now; never from a dead player's position.
            if (!record.HasPoint)
                facts.Add("no travel point");
            else if (isConnected && state.Alive && state.Planet != 0)
                facts.Add(Way(record, state, planet, director.Settings.TravelDistanceTrigger));

            if (!record.FirstUsed)
                facts.Add("first attempt free");
            if (record.Open)
                facts.Add("attempt open");
            foreach (PlacementJob job in director.Jobs)
            {
                if (job.Player == id)
                {
                    facts.Add("job " + Whole(job.Id) + " in flight");
                    break;
                }
            }

            if (record.WaitingSince != 0)
                facts.Add("waiting for a placement slot");
            if (record.RetryAt > now)
                facts.Add("retry not before " + Seconds(record.RetryAt - now) + " s");
            if (record.CooldownUntil > now)
                facts.Add("cooldown " + Seconds(record.CooldownUntil - now) + " s");
            if (record.Outcome != null)
                facts.Add("last: " + Clean(record.Outcome));

            return facts.Count == 0 ? who : who + ": " + string.Join(", ", facts);
        }

        // How far the player is from their travel point now, along the surface, as the
        // director measures it (Travel.FarEnough); rounded down, so that it does not read as
        // the trigger before it is.
        private static string Way(PlayerTravel record, PlayerState state, Func<long, PlanetGround> planet, double trigger)
        {
            if (record.Planet != state.Planet)
                return "travel point on another planet";

            // Within a metre of the centre the angle the distance is measured by means nothing
            // much, so there the distance is not known.
            PlanetGround ground = planet(state.Planet);
            const string NotKnown = "distance not known";
            if (ground == null || !(ground.Radius > 0) || !ground.Centre.IsValid() || !record.Point.IsValid() || !state.Position.IsValid()
                || (record.Point - ground.Centre).LengthSquared() < 1 || (state.Position - ground.Centre).LengthSquared() < 1)
            {
                return NotKnown;
            }

            double distance = Travel.AlongSurface(record.Point, state.Position, ground.Centre, ground.Radius);
            if (double.IsNaN(distance) || double.IsInfinity(distance))
                return NotKnown;
            return Math.Floor(distance).ToString("0", Invariant) + " of " + trigger.ToString("0.##", Invariant) + " m from the travel point";
        }

        // "themes, landed of picked: Camp (T) 1 of 2, Farm (ScrapyardExample) 0 of 1", over as
        // many lines as they need. Picked counts the jobs in the list that have picked the
        // theme: the director counts the attempt only when it takes a job out, and the landing
        // before.
        private static void Themes(Director director, List<string> lines)
        {
            var landed = new Dictionary<string, int>();
            var picked = new Dictionary<string, int>();
            foreach (KeyValuePair<string, ThemeCount> pair in director.Themes)
            {
                landed[pair.Key] = pair.Value.Spawned;
                picked[pair.Key] = pair.Value.Attempts;
            }

            foreach (PlacementJob job in director.Jobs)
            {
                if (job.Theme == null)
                    continue;
                int count;
                picked.TryGetValue(job.Theme.Key, out count);
                picked[job.Theme.Key] = count + 1;
                if (!landed.ContainsKey(job.Theme.Key))
                    landed[job.Theme.Key] = 0;
            }

            if (picked.Count == 0)
            {
                lines.Add("no themes tried in this session");
                return;
            }

            var keys = new List<string>(picked.Keys);
            keys.Sort(string.CompareOrdinal);

            var line = new StringBuilder();
            int lineBytes = 0;
            int themeLines = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                string item = Clean(ClusterList.Named(keys[i])) + " " + Whole(landed[keys[i]]) + " of " + Whole(picked[keys[i]]);
                int itemBytes = Encoding.UTF8.GetByteCount(item);
                if (line.Length > 0 && lineBytes + 2 + itemBytes > MostLineBytes)
                {
                    lines.Add(Fit(line.ToString()));
                    line.Clear();
                    themeLines++;
                }

                if (themeLines == MostThemeLines)
                {
                    lines.Add("and " + Whole(keys.Count - i) + " more themes");
                    return;
                }

                if (line.Length == 0)
                {
                    line.Append(ThemesStart).Append(item);
                    lineBytes = Encoding.UTF8.GetByteCount(ThemesStart) + itemBytes;
                }
                else
                {
                    line.Append(", ").Append(item);
                    lineBytes += 2 + itemBytes;
                }
            }

            lines.Add(Fit(line.ToString()));
        }

        // Line breaks and other control characters, which a name may hold, become spaces: the
        // chat shows a line as one line. The line and paragraph separators are breaks too.
        private static string Clean(string text)
        {
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (char.IsControl(chars[i]) || chars[i] == '\u2028' || chars[i] == '\u2029')
                    chars[i] = ' ';
            }

            return new string(chars);
        }

        // A line of at most MostLineBytes of UTF-8: a longer one is cut at a character, never
        // within a surrogate pair, and ends in an ellipsis.
        private static string Fit(string line)
        {
            if (Encoding.UTF8.GetByteCount(line) <= MostLineBytes)
                return line;

            int room = MostLineBytes - Encoding.UTF8.GetByteCount(Cut);
            int bytes = 0;
            int end = 0;
            while (end < line.Length)
            {
                int units = char.IsSurrogatePair(line, end) ? 2 : 1;
                int size = Encoding.UTF8.GetByteCount(line.ToCharArray(end, units));
                if (bytes + size > room)
                    break;
                bytes += size;
                end += units;
            }

            return line.Substring(0, end) + Cut;
        }

        // Ticks over 60, rounded up: one tick left is a second.
        private static string Seconds(long ticks)
        {
            return Whole((ticks + 59) / 60);
        }

        private static string Whole(long value)
        {
            return value.ToString(Invariant);
        }
    }
}
