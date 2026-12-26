using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// The lines of Places.txt, Pieces.txt, Themes.txt and Clusters.txt, and the limits what they tell is held to. A
    /// line with something over a limit ends with " OVER: " and what it is, parted by "; ".
    /// <c>tools\Check-Content.ps1</c> reads that end and judges it against the accepted lines.
    /// </summary>
    public static class CheckLines
    {
        // Every static grid stays where it was planned. It need not be the piece's main one,
        // the largest, which the other figures are measured by.
        private const double MostStaticMoved = 0.01, MostStaticTurned = 0.1;

        // A dynamic piece settles. One of several grids sinks into its wheels, and its own grids
        // move against each other: a harvester's by up to 2.2 m.
        private const double MostMoved = 1, MostMovedWithParts = 2, MostTurned = 15, MostOthersMoved = 2.5;

        // By the end a piece lies still. One that creeps down a slope may not have come a metre far.
        private const double MostSpeed = 0.1;

        // Of a theme's jobs without a site and of a slot's pieces without room, in percent. A
        // slot that was hardly ever rolled says nothing: one of three would be 33 %.
        private const int MostWithout = 20, LeastPieces = 20;

        /// <summary>What a structure is called in the files: its id as it is shown for the mod, and its pose.</summary>
        public static string Name(StructureDef structure, string mod)
        {
            return ContentIds.Shown(structure.Key, mod) + structure.PoseText;
        }

        /// <summary>At how many of the places a structure stands, and what was wrong at the others.</summary>
        /// <param name="failures">How often each <see cref="StandingFailure"/> was the answer, by its number.</param>
        public static string Places(string mod, StructureDef structure, int[] failures)
        {
            int of = 0;
            var others = new List<string>();
            for (int i = 0; i < failures.Length; i++)
            {
                of += failures[i];
                if (i != (int)StandingFailure.None && failures[i] > 0)
                    others.Add((StandingFailure)i + " " + failures[i]);
            }

            int stands = failures[(int)StandingFailure.None];
            return Name(structure, mod) + ": stands at " + stands + " of " + of
                + (others.Count > 0 ? "; " + string.Join(", ", others) : "") + (stands == 0 ? " OVER: nowhere" : "");
        }

        /// <summary>What a spawned piece did.</summary>
        /// <param name="structure">The one under check, which the piece came with.</param>
        /// <param name="slope">Of the ground under that one, in degrees.</param>
        public static string Stood(string mod, StructureDef structure, int place, double slope, PieceStanding stand)
        {
            return Stood(mod, Name(structure, mod) + ", place " + place, stand.Index, slope, stand);
        }

        /// <summary>
        /// What a piece of a whole cluster did, in the words of <see cref="Stood"/>, so that an
        /// accepted line holds wherever the piece stands. One in a pinned slot of a structure
        /// is written for that structure, with its number there. Any other is written for
        /// itself, as piece 0.
        /// </summary>
        /// <param name="slope">Of the ground under the piece it is written for.</param>
        public static string StoodInCluster(string mod, ClusterPlan plan, int place, double slope, PieceStanding stand)
        {
            int owner = WrittenFor(plan, stand.Index), number = 0;
            for (int i = owner + 1; owner != stand.Index && i <= stand.Index; i++)
            {
                if (plan.Pieces[i].Parent == owner && WrittenFor(plan, i) == owner)
                    number++;
            }

            return Stood(mod, HeadOfCluster(mod, plan, owner, place), number, slope, stand);
        }

        /// <summary>The index of the piece that the line of this one is written for: its own, or its parent's for one in a pinned slot of that.</summary>
        public static int WrittenFor(ClusterPlan plan, int index)
        {
            return IsPinnedByOwner(plan, plan.Pieces[index].Slot) ? plan.Pieces[index].Parent : index;
        }

        /// <summary>What the lines of a cluster start with: one of its pieces, and which cluster it is.</summary>
        public static string HeadOfCluster(string mod, ClusterPlan plan, int index, int place)
        {
            return Name(plan.Pieces[index].Structure, mod) + ", theme " + ContentIds.Shown(plan.Theme.Key, mod) + " seed " + plan.Seed + ", place " + place;
        }

        // A slot of the theme can be pinned too. What it gives is no part of the anchor, and the step themes tells how often it has room.
        private static bool IsPinnedByOwner(ClusterPlan plan, SlotDef slot)
        {
            return slot.Placement is PinnedPlacement && !plan.Theme.Slots.Contains(slot);
        }

        private static string Stood(string mod, string head, int number, double slope, PieceStanding stand)
        {
            // One pinned to a dynamic piece goes along with it, and leans as that does.
            bool onLoose = !double.IsNaN(stand.OffParent);
            double moved = onLoose ? stand.OffParent : stand.Moved;

            var text = new StringBuilder();
            text.Append(head).Append(", slope ").Append(Number(slope, "0.0"))
                .Append("°").Append(stand.Piece.Yaw == null ? "" : ", yaw " + stand.Piece.Yaw.Value.ToString(CultureInfo.InvariantCulture))
                .Append(", piece ").Append(number).Append(' ').Append(Name(stand.Piece.Structure, mod))
                .Append(": moved ").Append(Number(moved, "0.00")).Append(" m, turned ").Append(Number(stand.Turned, "0.0"))
                .Append("°, blocks ").Append(stand.BlocksAtAdd).Append(" then ").Append(stand.BlocksNow)
                .Append(", parts ").Append(1 + stand.Parts);

            var over = new List<string>();
            if (moved > (stand.Expected > 1 ? MostMovedWithParts : MostMoved))
                over.Add("moved " + Number(moved, "0.00") + " m");
            if (!onLoose && stand.Turned > MostTurned)
                over.Add("turned " + Number(stand.Turned, "0.0") + "°");
            if (stand.StaticMoved > MostStaticMoved)
                over.Add("static moved " + Number(stand.StaticMoved, "0.00") + " m");
            if (stand.StaticTurned > MostStaticTurned)
                over.Add("static turned " + Number(stand.StaticTurned, "0.0") + "°");
            if (stand.OthersMoved > MostOthersMoved)
                over.Add("others moved " + Number(stand.OthersMoved, "0.0") + " m");

            if (stand.Speed > MostSpeed)
                over.Add("still moving " + Number(stand.Speed, "0.00") + " m/s");

            // Against the prefab too: a block can be gone before its grid was first seen.
            int lost = Math.Max(stand.BlocksAtAdd, stand.Piece.Structure.Piece.Blocks) - stand.BlocksNow;
            if (lost > 0)
                over.Add("blocks lost " + lost);
            if (stand.GridsNow < stand.Expected)
                over.Add("grids missing " + (stand.Expected - stand.GridsNow));
            if (stand.Unlinked > 0)
                over.Add("grids unlinked " + stand.Unlinked);
            if (stand.StaticLost > 0)
                over.Add("static lost " + stand.StaticLost);
            if (over.Count > 0)
                text.Append(" OVER: ").Append(string.Join("; ", over));
            return text.ToString();
        }

        /// <summary>How the pieces of a line join. It has no limit.</summary>
        /// <param name="head">What the line's cluster is told by.</param>
        public static string Line(string mod, string head, LineJoins line)
        {
            var text = new StringBuilder(head);
            text.Append(", line ").Append(ContentIds.IsGenerated(line.Ref) ? "entries" : ContentIds.Shown(line.Ref, mod));
            if (line.Parent >= 0)
                text.Append(" of piece ").Append(line.Parent);
            text.Append(": ").Append(line.Pieces).Append(line.Pieces == 1 ? " piece" : " pieces");
            Append(text, ", steps", line.Steps, "0.00");
            Append(text, ", holes", line.Holes, "0.0");
            return text.ToString();
        }

        private static void Append(StringBuilder text, string what, List<double> metres, string format)
        {
            if (metres.Count == 0)
                return;

            text.Append(what);
            foreach (double value in metres)
                text.Append(' ').Append(Number(value, format));
            text.Append(" m");
        }

        /// <summary>
        /// A piece that found no room beside or on the structure at any of the places. It is a
        /// limit for one in a pinned slot. How often a scattered piece or one in a line finds
        /// room is judged over many clusters, by <see cref="Theme"/>.
        /// </summary>
        public static string Dropped(string mod, StructureDef structure, DroppedPiece dropped)
        {
            return Dropped(mod, Name(structure, mod), dropped, dropped.Slot.Placement is PinnedPlacement);
        }

        /// <summary>A piece of a whole cluster that found no room. It is a limit for one in a pinned slot of a structure.</summary>
        public static string DroppedInCluster(string mod, ClusterPlan plan, int place, DroppedPiece dropped)
        {
            return Dropped(mod, HeadOfCluster(mod, plan, dropped.Parent, place), dropped, IsPinnedByOwner(plan, dropped.Slot));
        }

        private static string Dropped(string mod, string head, DroppedPiece dropped, bool over)
        {
            return head + ", piece " + Name(dropped.Structure, mod) + ": dropped, " + dropped.Reason + (over ? " OVER: dropped" : "");
        }

        /// <summary>A structure that no place takes, with the reason of the last one tried.</summary>
        /// <param name="candidate">What was in its slot, null for nothing.</param>
        public static string NoPlace(string mod, StructureDef structure, StructureDef candidate, string rejection)
        {
            return Name(structure, mod) + (candidate == null ? "" : ", piece " + Name(candidate, mod)) + ": no place, " + rejection + " OVER: no place";
        }

        /// <summary>How often a theme found a site, and for each slot how many pieces it rolls and how many had room.</summary>
        public static List<string> Theme(string mod, ThemeTally tally)
        {
            string head = "Theme " + ContentIds.Shown(tally.Theme.Key, mod);
            int jobs = tally.Sites + tally.Missed;
            var lines = new List<string>
            {
                head + ": sites at " + tally.Sites + " of " + jobs
                    + (tally.Sites > 0 ? ", " + Number((double)tally.Candidates / tally.Sites, "0") + " candidates on average" : "")
                    + Without("sites missed", tally.Missed, jobs),
            };
            foreach (SlotTally slot in tally.Slots)
            {
                int pieces = slot.Stood + slot.Dropped;
                lines.Add(head + ", piece " + slot.Name + ": rolled " + Number(tally.Rolls == 0 ? 0 : (double)slot.Rolled / tally.Rolls, "0.000") + " a cluster, "
                    + pieces + " at the sites, " + slot.Stood + " stood" + (pieces < LeastPieces ? "" : Without("no room", slot.Dropped, pieces)));
            }

            return lines;
        }

        /// <summary>A cluster that found no site around any of the places, with the reason at the last.</summary>
        public static string NoSite(string mod, ThemeDef theme, int seed, string failure)
        {
            return "Theme " + ContentIds.Shown(theme.Key, mod) + ", seed " + seed + ": no place, " + failure + " OVER: no place";
        }

        /// <summary>A structure that was in no cluster.</summary>
        public static string NeverStood(string mod, StructureDef structure)
        {
            return Name(structure, mod) + ": never stood OVER: never stood";
        }

        /// <summary>A theme that was not looked at.</summary>
        public static string NoTheme(string mod, ThemeDef theme, string why)
        {
            return "Theme " + ContentIds.Shown(theme.Key, mod) + ": " + why;
        }

        // Rounded up, so that a share over the limit is told as one over it.
        private static string Without(string limit, int without, int of)
        {
            return without * 100 <= of * MostWithout ? "" : " OVER: " + limit + " " + (without * 100 + of - 1) / of + " %";
        }

        private static string Number(double value, string format)
        {
            return double.IsNaN(value) ? "?" : value.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
