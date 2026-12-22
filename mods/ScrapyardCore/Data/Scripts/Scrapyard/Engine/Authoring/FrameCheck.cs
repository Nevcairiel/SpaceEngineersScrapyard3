using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Comparison with the definition is advisory. Never substitute a prefab pose for a live one.
    public sealed class FrameCheck
    {
        // Normal suspension movement accounted for up to 16.5 mm in the parked rover trials.
        private const double Distance = 0.020, Direction = 0.00001;
        public bool Suggestion;
        public string Hint;
        public int Excluded, Groups;
        public bool Unknown;
        public double Metres, Turn, Lift;
        public bool Different => Unknown || HasDelta;
        internal bool HasDelta => Metres > Distance || Turn > Direction || Lift > Distance;
        public bool Warn => Different || Groups > 1 || Suggestion;

        internal bool Valid()
        {
            return (Suggestion == (Hint != null)) &&
                Excluded >= 0 && Excluded <= LivePiece.MaxBlocks && Groups >= 0 &&
                Metres >= 0 && Metres < 1e10 && Turn >= 0 && Turn <= 2.001 && Lift >= 0 && Lift < 1e10 &&
                (Hint == null || MeasureRequest.Text(Hint, 1024));
        }

        // The child of a measurement is named as such. Everything else speaks of the parent.
        public string Summary(bool child = false)
        {
            if (Unknown && !Suggestion) return "Cannot verify saved frame";
            if (Turn > Direction)
                return (Suggestion ? (child ? "Child" : "Parent") + " axes differ by " : "Saved axes differ by ") + TurnDegrees().ToString("0.###", CultureInfo.InvariantCulture) + " deg";
            if (Metres > Distance) return (Suggestion ? (child ? "Child" : "Parent") + " pivot differs by " : "Saved pivot differs by ") + Metres.ToString("0.####", CultureInfo.InvariantCulture) + " m";
            if (Lift > Distance) return "Saved ground lift differs by " + Lift.ToString("0.####", CultureInfo.InvariantCulture) + " m";
            if (Groups > 1) return "Other groups respawn at prefab positions";
            if (Excluded > 0) return "Excluded " + Excluded + " helper block" + (Excluded == 1 ? "" : "s");
            return null;
        }

        // The angle between the saved and the measured axes, from the chord Turn.
        private double TurnDegrees()
        {
            return 360 * Math.Asin(Math.Min(1, Turn / 2)) / Math.PI;
        }

        // Compact HUD advice. The full command, including a quoted ID when
        // possible, still goes through MeasureText for a typed request.
        // The pair is given for its child, which can be measured again right away.
        // With the tool in hand, child is its mode and the advice names the control to use.
        internal string Advice(MeasureResult pair = null, bool? child = null)
        {
            string difference = null;
            if (Turn > Direction)
                difference = "Axes " + TurnDegrees().ToString("0.##", CultureInfo.InvariantCulture) + " deg";
            else if (Metres > Distance) difference = "Pivot " + Metres.ToString("G4", CultureInfo.InvariantCulture) + " m";
            else if (Lift > Distance) difference = "Lift " + Lift.ToString("G4", CultureInfo.InvariantCulture) + " m";
            if (Suggestion)
            {
                string role = pair == null ? "parent" : "child";
                if (child.HasValue && child != (pair != null))
                    return (difference == null ? "" : difference + ". ") + "[RMB] Correct the " + role;
                return (difference ?? "Check the " + role) + ". " + (child.HasValue ?
                    "[Shift + LMB] Use " + LivePiece.Label(ContentIds.IdOf(Hint)) : "Try " + MeasureText.Retry(pair));
            }
            if (difference != null) return difference + " off. Check a tracked copy.";
            if (Unknown) return "Frame unknown. Check a tracked copy.";
            return Groups > 1 ? null : Summary();
        }

        internal static string Match(ContentRegistry content, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string first = null;
            foreach (var pair in content.Structures)
            {
                if (pair.Key != name && ContentIds.IdOf(pair.Key) != name && pair.Value.Prefab != name) continue;
                if (first != null) return null;
                first = pair.Key;
            }
            return first;
        }

        private void CompareFile(PieceMeasure current, int main, PieceMeasure file, int basis)
        {
            if (file == null || basis < 0 || basis >= file.Grids.Count) { Unknown = true; return; }
            var a = current.Grids[main];
            var b = file.Grids[basis];
            if (a.Blocks == 0 || a.Blocks != b.Blocks || a.Large != b.Large || a.LocalBox != b.LocalBox)
            {
                Unknown = true;
                return;
            }
            Delta(current, main, file, basis);
        }

        // Both views use the same snapshot and block axes. Removing helpers can
        // change its counts and bounds without changing which grid we compared.
        internal void CompareOverride(PieceMeasure original, PieceMeasure corrected, int main)
        {
            if (corrected == null) { Unknown = true; return; }
            // Suggest selecting the parent with an explicit frame. Keep a separate
            // warning if that corrected frame cannot reproduce the saved pose.
            // Keep a lift-only difference separate so a fixed pin can ignore it.
            Unknown = Unknown || Metres > Distance || Turn > Direction;
            double savedLift = Lift;
            Delta(original, main, corrected, main);
            if (Lift <= Distance) Lift = savedLift;
        }

        private void Delta(PieceMeasure current, int main, PieceMeasure other, int basis)
        {
            var a = current.Grids[main].ToPiece;
            var b = other.Grids[basis].ToPiece;
            Metres = Vector3D.Distance(a.Translation, b.Translation);
            Turn = Math.Max(Vector3D.Distance(a.Forward, b.Forward), Vector3D.Distance(a.Up, b.Up));
            Lift = Math.Abs((double)current.Box.Min.Y - other.Box.Min.Y);
        }

        internal static PieceMeasure Process(PrefabData data, int main, StructureDef frame, ContentRegistry content,
            List<PieceProblem> problems, FrameCheck check)
        {
            var rules = BlockRemoval.RulesOf(content, frame, set => set.RemoveBlocks);
            var excluded = rules.Count == 0 ? null : BlockRemoval.For(data, rules);
            if (excluded != null) foreach (var removed in excluded) check.Excluded += removed.Count;
            var live = PieceMeasurer.Live(data, frame, problems, excluded);
            if (live == null || live.Grids[main].Blocks == 0) return null;
            check.Groups = frame.Piece.FileGroups;
            check.Unknown = check.Groups == 0;
            check.CompareFile(live, main, frame.Piece, frame.Piece.FileMain);
            return live;
        }
    }
}
