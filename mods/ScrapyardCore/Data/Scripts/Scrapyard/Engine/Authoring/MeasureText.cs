using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    internal static class MeasureText
    {
        private static string Number(double n) => n.ToString("0.######", CultureInfo.InvariantCulture);
        private static string Vector(Vector3D v) => Number(v.X) + ", " + Number(v.Y) + ", " + Number(v.Z);

        // For a tracked piece that can lie in several poses: in a panel or label, and in the chat.
        internal const string Poses = "Several poses. Use one as built.";
        internal static string PosesOf(string id) => id +
            " can lie in several poses, and which one this is isn't recorded. The measure is for the grid as built: check that this one is.";

        // Leave room for the chat timestamp and sender on the first row.
        private static void Detail(List<string> lines, string text, string detail)
        {
            string combined = text + " \u00b7 " + detail;
            if (combined.Length <= (lines.Count == 0 ? 28 : 42)) lines.Add(combined);
            else
            {
                lines.Add(text);
                lines.Add(detail);
            }
        }

        internal static string Name(string name) => CommandWire.Fit(ReportText.Safe(name), 30);

        internal static string[] Names(MeasureRole from, MeasureRole child)
        {
            var names = new[] { Name(from.HitName), from.Hit == from.Reference ? null : Name(from.ReferenceName),
                child == null ? null : Name(child.HitName),
                child == null || child.Hit == child.Reference ? null : Name(child.ReferenceName) };
            // Distinguish only names that actually collide in this reply, including clipped names.
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == null) continue;
                int count = 1;
                for (int j = i + 1; j < names.Length; j++)
                    if (names[i] == names[j]) names[j] += " (" + (++count) + ")";
                if (count > 1) names[i] += " (1)";
            }
            return names;
        }

        private static void Role(List<string> lines, string title, MeasureRole role, string hit, string frame)
        {
            string source = role.Part ? "prefab group" : role.Source == FrameSource.Tracked ? "tracked" : "live";
            string grids = role.Count + (role.Count == 1 ? " grid" : " grids");
            if (role.Grids > role.Count) grids += " of " + role.Grids;
            if (role.Groups > 1) grids += ", " + role.Groups + " groups";
            Detail(lines, title + "  " + hit, source + ", " + grids + (role.Moving ? ", moving" : ""));
            if (frame != null) lines.Add("Reference  " + frame);
            if (role.Source == FrameSource.LiveOverride) lines.Add("Live as  " + LivePiece.Label(role.Key));
            if (role.Source == FrameSource.Tracked) lines.Add("Definition  " + LivePiece.Label(role.Owner));
        }

        internal static string Reason(MeasureReason reason)
        {
            return reason == MeasureReason.Explicit ? "manual" : reason == MeasureReason.Floor ? "grid support" :
                reason == MeasureReason.Static ? "static child" : "terrain support";
        }

        // The command that takes a role again with a structure's own frame: the parent, or
        // the child of this measurement. A mode is named only if the author chose it. Auto
        // decides again, as the definition can be static where the build is not.
        internal static string Retry(MeasureResult pair)
        {
            return "/sy measure " + (pair == null ? "parent " : pair.Reason != MeasureReason.Explicit ? "" :
                pair.Values.Mode == PinMode.Fixed ? "fixed " : "ground ") + "as";
        }

        // The command grammar has no escape for a quote inside a quoted ID.
        // Show a command only when the exact displayed text selects the same key.
        private static string Suggest(string key, MeasureResult pair, bool measured)
        {
            string argument = key.Contains("\"") ? key : "\"" + key + "\"";
            string command = Retry(pair) + " " + ReportText.Safe(argument);
            AdminCommand parsed;
            string error;
            if (AdminCommands.TryParse(command, out parsed, out error) && error == null && parsed != null && parsed.Id == key)
                return (pair != null ? "Check the child. Try " : measured ? "Check the parent, then measure again. Try " :
                    "Check the parent before measuring. Try ") + command;
            return "Check the " + (pair != null ? "child" : "parent") + ". Use a tracked copy to verify the saved frame.";
        }

        // The pair is given for its child only.
        private static bool Advice(List<string> lines, MeasureRole role, MeasureResult pair, bool measured)
        {
            var check = role?.Check;
            if (check == null) return false;
            if (check.Suggestion)
            {
                if (check.HasDelta) lines.Add(check.Summary(pair != null));
                if (check.Unknown) lines.Add("Verify the saved frame on a tracked copy.");
                lines.Add(Suggest(check.Hint, pair, measured));
            }
            else if (check.Different)
                lines.Add((pair == null ? "Parent: " : "Measured: ") + check.Summary() + ". Check a tracked copy.");
            if (check.Groups > 1)
                lines.Add("Other groups respawn at prefab positions. Avoid duplicate slots.");
            return check.Warn;
        }

        // That the copied pin has no tilt, where there was one to speak of. Null: nothing to say.
        internal static string Levelled(MeasureResult result)
        {
            var m = result.Values;
            return result.Outcome == SelectionOutcome.Exportable && m.Levelled && m.TiltDegrees >= 0.05
                ? "Levelled. " + m.TiltDegrees.ToString("0.0", CultureInfo.InvariantCulture) + "\u00b0 of tilt left out." : null;
        }

        public static void Show(MeasureResult result, Action<string> display)
        {
            var lines = new List<string>();
            var child = result.Measured;
            if (child != null)
            {
                if (result.Outcome == SelectionOutcome.MeasuredOnly)
                    lines.Add("Measure only (" + (result.From.Part ? child.Part ? "both parts" : "Parent part" : "Measured part") + ")");
                var m = result.Values;
                string reason = Reason(result.Reason);
                lines.Add(m.Mode + " \u00b7 " + reason);
            }
            var names = Names(result.From, child);
            Role(lines, "Parent", result.From, names[0], names[1]);
            if (child != null)
            {
                Role(lines, "Measured", child, names[2], names[3]);
                var m = result.Values;
                if (m.Mode == PinMode.Fixed)
                {
                    lines.Add("XYZ  " + Vector(m.OffsetMetres) + " m");
                    lines.Add("Forward  " + Vector(m.Forward));
                    lines.Add("Up  " + Vector(m.Up));
                    string levelled = Levelled(result);
                    if (levelled != null) lines.Add(levelled);
                }
                else
                {
                    lines.Add("XZ  " + Number(m.OffsetMetres.X) + ", " + Number(m.OffsetMetres.Z) + " m");
                    lines.Add("Yaw  " + Number(m.YawRadians * 180 / Math.PI) + "\u00b0");
                    lines.Add(m.Note);
                    if (!child.RequiresGround)
                    {
                        lines.Add("Ground resets pitch and roll.");
                        lines.Add("/sy measure fixed keeps a tilt over 1\u00b0.");
                    }
                }
            }
            if (result.From.Warning != null) lines.Add(ReportText.Safe(result.From.Warning));
            if (child?.Warning != null && child.Warning != result.From.Warning) lines.Add(ReportText.Safe(child.Warning));
            if (result.From.HasPoses) lines.Add(PosesOf(LivePiece.Label(result.From.Owner)));
            if (child?.HasPoses == true && !(result.From.HasPoses && child.Owner == result.From.Owner))
                lines.Add(PosesOf(LivePiece.Label(child.Owner)));
            bool missing = result.From.Drawing == null;
            if (missing) lines.Add("Preview unavailable for this measurement.");
            bool warning = Advice(lines, result.From, null, child != null) | Advice(lines, child, result, true);
            bool limited = result.From.FrameIssue || child?.FrameIssue == true || result.From.HasPoses || child?.HasPoses == true || warning || missing || result.From.Part || result.Outcome == SelectionOutcome.MeasuredOnly;
            CommandWire.SendLines(lines, "Measurement", display,
                severity: limited ? ReplySeverity.Warning : ReplySeverity.Normal);
        }
    }
}
