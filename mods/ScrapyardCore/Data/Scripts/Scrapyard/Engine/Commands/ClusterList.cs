using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Commands
{
    /// <summary>The answer to /sy clusters: the live clusters near the one who asked, with their ids.</summary>
    public static class ClusterList
    {
        /// <summary>How far from the one who asked clusters are listed when no distance is given, in metres.</summary>
        public const double DefaultWithin = 10000;

        /// <summary>How many clusters one answer lists at most, when it is for someone with a place.</summary>
        public const int MostListed = 10;

        /// <summary>
        /// The axis of every planet, towards the pole the list calls north. The game does not
        /// turn planets: from the world to a planet's own frame is a shift alone (read,
        /// MyPlanet), so every planet's axis is the world's Y. The game names neither pole.
        /// North is the pole at -Y by choice, because the mod HUD Compass (Steam workshop
        /// 1469072169) puts its N there, and players read their bearings off it: its code
        /// names +Y north in a comment, but its two cross products give a ground direction
        /// away from +Y, which it shows as N, with E to the right of one who faces it (read,
        /// its Client.Draw; seen by Hendrik on 2026-12-11, when the list said SE for a cluster
        /// the compass put to the NW).
        /// </summary>
        public static readonly Vector3D North = new Vector3D(0, -1, 0);

        /// <summary>Closer than this along the ground, a cluster lies in no direction, in metres.</summary>
        private const double NoDirection = 1;

        /// <summary>
        /// Nearer a pole than this, north points nowhere. It is the sine of the angle between
        /// up and the axis, which has no unit: 1e-6 is about 6 cm from the pole of a planet of
        /// 60 km.
        /// </summary>
        private const double AtPole = 1e-6;

        private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // The shortest text that reads back as the same double: a distance as it was typed,
        // 10000 or 2.25, and with an exponent only below 0.0001 or from 1e15 on, so that
        // within 1e-30 or 1e308 is echoed short, as 1E-30 or 1E+308, not as 0 or 309 digits.
        private const string AsGiven = "R";

        /// <summary>
        /// One line for each live cluster and one with the totals. From a place: the clusters
        /// whose centre is within the distance, nearest first, at most <see cref="MostListed"/>,
        /// each with its distance and bearing, and the totals within the distance, which say
        /// how many more there are when not all are listed; then, when live clusters have a
        /// centre that is not a finite number, which only a damaged save gives, one line that
        /// counts them and names their ids. For the server itself or a test: every live
        /// cluster in the order it was opened, and the totals of the table. A player without a
        /// place gets <see cref="Unplaced"/>.
        /// </summary>
        /// <param name="from">Where the one who asked is; null for the server itself or a test.</param>
        /// <param name="up">Away from the planet at <paramref name="from"/>, of length 1; zero where there is no planet.</param>
        /// <param name="lootDue">Whether a cluster's loot is still due: its line says so. Null: no line does.</param>
        public static List<string> Lines(ClusterTable table, Vector3D? from, Vector3D up, double within, Func<long, bool> lootDue = null)
        {
            // A copy: the table's own list changes when a cluster ends.
            var live = new List<ClusterRecord>(table.Live);
            var lines = new List<string>();
            if (from == null)
            {
                foreach (ClusterRecord record in live)
                    lines.Add(Line(table, record, null, lootDue));
                lines.Add(live.Count.ToString(Invariant) + " live, " + table.Ended.Count.ToString(Invariant) + " ended");
                return lines;
            }

            Vector3D place = from.Value;
            var near = new List<ClusterRecord>();
            var nowhere = new List<string>();
            foreach (ClusterRecord record in live)
            {
                // Its distance is no number, so it would be in no distance and left out unsaid.
                if (!record.Centre.IsValid())
                    nowhere.Add(record.Id.ToString(Invariant));
                else if (Vector3D.Distance(record.Centre, place) <= within)
                    near.Add(record);
            }

            near.Sort((a, b) =>
            {
                int nearer = Vector3D.Distance(a.Centre, place).CompareTo(Vector3D.Distance(b.Centre, place));
                return nearer != 0 ? nearer : a.Id.CompareTo(b.Id);
            });

            for (int i = 0; i < near.Count && i < MostListed; i++)
            {
                Vector3D offset = near[i].Centre - place;
                string bearing = Bearing(offset, up);
                lines.Add(Line(table, near[i], offset.Length().ToString("0", Invariant) + " m" + (bearing == null ? "" : " " + bearing), lootDue));
            }

            int ended = 0;
            foreach (EndedCluster entry in table.Ended)
            {
                if (Vector3D.Distance(entry.Centre, place) <= within)
                    ended++;
            }

            int left = near.Count - MostListed;
            lines.Add(near.Count.ToString(Invariant) + " live, " + ended.ToString(Invariant) + " ended within " + within.ToString(AsGiven, Invariant) + " m"
                + (left > 0 ? "; the nearest " + MostListed.ToString(Invariant) + " are listed, " + left.ToString(Invariant) + (left == 1 ? " more is not" : " more are not") : ""));

            if (nowhere.Count > 0)
            {
                lines.Add(nowhere.Count == 1
                    ? "1 live cluster has a centre that is not a finite number and is not listed: " + nowhere[0]
                    : nowhere.Count.ToString(Invariant) + " live clusters have a centre that is not a finite number and are not listed: " + string.Join(", ", nowhere));
            }

            return lines;
        }

        /// <summary>
        /// For a player who has no place in the world (dead, or controlling nothing): the
        /// first <see cref="MostListed"/> live clusters in the order they were opened, without
        /// distances, the totals of the table, and a line that says why, how many were left
        /// out, and that a distance given was not applied.
        /// </summary>
        /// <param name="withinGiven">The command gave a distance, which needs a place.</param>
        /// <param name="lootDue">As for <see cref="Lines"/>.</param>
        public static List<string> Unplaced(ClusterTable table, bool withinGiven, Func<long, bool> lootDue = null)
        {
            var live = new List<ClusterRecord>(table.Live);
            var lines = new List<string>();
            for (int i = 0; i < live.Count && i < MostListed; i++)
                lines.Add(Line(table, live[i], null, lootDue));
            lines.Add(live.Count.ToString(Invariant) + " live, " + table.Ended.Count.ToString(Invariant) + " ended");

            int left = live.Count - MostListed;
            lines.Add("you have no place in the world, so the clusters are listed as they were opened, without distances"
                + (left > 0 ? ", the first " + MostListed.ToString(Invariant) + "; " + left.ToString(Invariant) + " more are not listed" : "")
                + (withinGiven ? ". within needs a place and was not applied" : ""));
            return lines;
        }

        // "cluster 3: Farm (ScrapyardExample), seed 110, 16 grids, 12 counting, 523 m NE, being placed".
        // The word for loot that is due comes before the name: a line too long for the wire
        // is cut at its end, and the name has no bound.
        private static string Line(ClusterTable table, ClusterRecord record, string where, Func<long, bool> lootDue)
        {
            int counting = 0;
            foreach (TrackedGrid grid in record.Grids)
            {
                if (table.Counts(record, grid))
                    counting++;
            }

            return "cluster " + record.Id.ToString(Invariant) + ": " + (lootDue != null && lootDue(record.Id) ? "[loot due] " : "") + Named(record.Theme ?? record.Structure) + ", seed " + record.Seed.ToString(Invariant)
                + ", " + record.Grids.Count.ToString(Invariant) + " grids, " + counting.ToString(Invariant) + " counting"
                + (where == null ? "" : ", " + where) + (record.Placing ? ", being placed" : "");
        }

        // "Farm (ScrapyardExample)" for a key; a key without a mod, which no record of the
        // engine's has, as it is. The director's status names its themes so too.
        internal static string Named(string key)
        {
            if (key == null || key.IndexOf(ContentIds.Separator) < 0)
                return key ?? "?";
            return ContentIds.IdOf(key) + " (" + ContentIds.ModOf(key) + ")";
        }

        /// <summary>
        /// The point of the compass, of eight, that an offset points to along the ground:
        /// clockwise from north, which is towards the pole at -Y (<see cref="North"/>), as HUD
        /// Compass has it. East is the right of one who faces north, as the game has a right
        /// (Forward x Up) and as HUD Compass puts its E.
        /// Null where there is no direction: at a pole, without a planet, for an offset that
        /// is straight up or down, or for anything that is not a number.
        /// </summary>
        /// <param name="up">Away from the planet at the place the offset is from, of length 1; zero without a planet.</param>
        public static string Bearing(Vector3D offset, Vector3D up)
        {
            // A NaN fails every comparison below and would round to north.
            if (!offset.IsValid() || !up.IsValid() || up.LengthSquared() < 0.5)
                return null;

            Vector3D north = North - up * Vector3D.Dot(North, up);
            Vector3D level = offset - up * Vector3D.Dot(offset, up);
            if (north.Length() < AtPole || level.Length() < NoDirection)
                return null;

            north = Vector3D.Normalize(north);
            Vector3D east = Vector3D.Cross(north, up);
            double angle = Math.Atan2(Vector3D.Dot(level, east), Vector3D.Dot(level, north));
            int point = (int)Math.Round(angle / (Math.PI / 4));
            return Points[(point % 8 + 8) % 8];
        }
    }
}
