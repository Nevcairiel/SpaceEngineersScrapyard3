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
    /// The lines of Places.txt and Pieces.txt, and the limits what they tell is held to. A
    /// line with something over a limit ends with " OVER: " and what it is, parted by "; ".
    /// <c>tools\Check-Content.ps1</c> reads that end and judges it against the accepted lines.
    /// </summary>
    public static class CheckLines
    {
        // Every static grid stays where it was planned. It need not be the piece's main one,
        // the largest, which the other figures are measured by.
        private const double MostStaticMoved = 0.01, MostStaticTurned = 0.1;

        // A loose piece settles. One of several grids sinks into its wheels, and its own grids
        // move against each other: a harvester's by up to 2.2 m.
        private const double MostMoved = 1, MostMovedWithParts = 2, MostTurned = 15, MostOthersMoved = 2.5;

        // By the end a piece lies still. One that creeps down a slope may not have come a metre far.
        private const double MostSpeed = 0.1;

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
            return ContentIds.Shown(structure.Key, mod) + ": stands at " + stands + " of " + of
                + (others.Count > 0 ? "; " + string.Join(", ", others) : "") + (stands == 0 ? " OVER: nowhere" : "");
        }

        /// <summary>What a spawned piece did.</summary>
        /// <param name="structure">The one under check, which the piece came with.</param>
        /// <param name="slope">Of the ground under that one, in degrees.</param>
        public static string Stood(string mod, StructureDef structure, int place, double slope, PieceStanding stand)
        {
            // One pinned to a loose piece goes along with it, and leans as that does.
            bool onLoose = !double.IsNaN(stand.OffParent);
            double moved = onLoose ? stand.OffParent : stand.Moved;

            var text = new StringBuilder();
            text.Append(ContentIds.Shown(structure.Key, mod)).Append(", place ").Append(place).Append(", slope ").Append(Number(slope, "0.0"))
                .Append("°, piece ").Append(stand.Index).Append(' ').Append(ContentIds.Shown(stand.Piece.Structure.Key, mod))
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

        /// <summary>A piece that found no room beside or on the structure at any of the places.</summary>
        public static string Dropped(string mod, StructureDef structure, DroppedPiece dropped)
        {
            return ContentIds.Shown(structure.Key, mod) + ", piece " + ContentIds.Shown(dropped.Structure.Key, mod) + ": dropped, " + dropped.Reason + " OVER: dropped";
        }

        /// <summary>A structure that no place takes, with the reason of the last one tried.</summary>
        /// <param name="candidate">What was in its slot, null for nothing.</param>
        public static string NoPlace(string mod, StructureDef structure, StructureDef candidate, string rejection)
        {
            return ContentIds.Shown(structure.Key, mod) + (candidate == null ? "" : ", piece " + ContentIds.Shown(candidate.Key, mod)) + ": no place, " + rejection + " OVER: no place";
        }

        private static string Number(double value, string format)
        {
            return double.IsNaN(value) ? "?" : value.ToString(format, CultureInfo.InvariantCulture);
        }
    }
}
