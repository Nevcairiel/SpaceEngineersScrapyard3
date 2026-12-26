using System;
using System.Globalization;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public static class MeasurePanel
    {
        // Eight required rows, then the outline and reference of each role and the offset.
        public const int Rows = 13;

        // A visible panel is not permission to handle clicks. Chat owns input while typing.
        public static bool Visible(int hud, bool chat, bool cursor, string screen) =>
            (hud == 1 || hud == 2) && (string.IsNullOrEmpty(screen) || chat && screen == "MyGuiScreenChat") &&
            (chat || !cursor);

        public static void Strip(PanelLayout rows, bool child, bool selected, MeasureAction placement, ToolPending pending)
        {
            rows.Clear();
            Actions(rows, child, selected, placement, pending);
        }

        internal static void Actions(PanelLayout rows, bool child, bool selected, MeasureAction placement, ToolPending pending)
        {
            const string parent = "Select Parent Grid";
            const string measure = "Measure Child Grid";
            const string set = "[LMB] Set parent";
            const string pick = "[LMB] Pick child";
            if (child && selected && pending == ToolPending.None)
            {
                string mode = placement == MeasureAction.Ground ? "GROUND" : placement == MeasureAction.Fixed ? "FIXED" : "AUTO";
                rows.Add(measure, MeterColours.Text, mode, MeterColours.Text, ToolStrip.ModeScale, right: true);
            }
            else rows.Add(null, MeterColours.Text, child ? measure : parent, MeterColours.Text, ToolStrip.ModeScale);

            // Reserve the same two button columns in both modes.
            if (pending == ToolPending.Chat || pending == ToolPending.From)
                rows.Add(null, MeterColours.Control, pending == ToolPending.Chat ? "Waiting..." : "Selecting...", MeterColours.Control, .68f);
            else if (pending == ToolPending.Child)
                rows.Add("Measuring...", MeterColours.Control, "[RMB] Cancel", MeterColours.Text, .64f, columnSample: set);
            else if (!child)
                rows.Add(set, MeterColours.Control, "[RMB] Measure", MeterColours.Text, .64f, columnSample: pick);
            else if (selected)
                rows.Add(pick, MeterColours.Control, "[RMB] Parent [Shift + RMB] Placement", MeterColours.Text, .64f, columnSample: set);
            else rows.Add("No parent", MeterColours.Warning, "[RMB] Parent", MeterColours.Text, .64f, columnSample: set);
        }

        private static void Role(PanelLayout rows, string label, Color colour, MeasureRole role, string name, string reference,
            bool? child, OutlineState outline, MeasureResult pair = null)
        {
            bool groups = role.Notice == FrameNotice.OtherGroupsRespawn || role.Check?.Groups > 1;
            var advice = role.Check?.Advice(pair, child);
            // Only the name of a definition may be shortened.
            int tail = role.Check?.Suggestion == true && child == (pair != null) ? 5 : -1;
            bool named = role.Source == FrameSource.LiveOverride;
            // Keep the frame key beside the name when both warning lines are needed.
            bool compact = named && (groups && (advice != null || role.FrameIssue) || role.FrameIssue && advice != null);
            int suffix = 5;
            if (compact)
            {
                // Insert before any distinguishing marker added by MeasureText.Names.
                int marker = MeasureText.Name(role.HitName).Length;
                suffix += name.Length - marker;
                name = name.Insert(marker, " as " + LivePiece.Label(role.Key));
            }
            rows.Add(label, colour, name, MeterColours.Text, .85f, suffix: Math.Min(suffix, name.Length - 1), bar: colour);
            string note = Outline(role, outline);
            if (note != null)
                rows.Add(null, MeterColours.Warning, note, MeterColours.Warning, .68f, optional: true, bar: MeterColours.Warning);
            // Each role needs at most three required lines. Reserve the last two
            // for the shared export restriction and the Ground warning.
            if (reference != null)
                rows.Add("Reference", colour, reference, MeterColours.Text, .72f, optional: true, suffix: Math.Min(5, reference.Length - 1));
            if (role.Part)
                rows.Add("Owner", MeterColours.Warning, role.Owner, MeterColours.Text, .7f,
                    suffix: Math.Min(8, role.Owner.Length - 1), bar: MeterColours.Warning);
            if (groups && role.FrameIssue && advice != null)
                rows.Message("Groups respawn. " + advice, MeterColours.Warning, .52f, suffix: tail);
            else
            {
                if (groups) rows.Message("Other groups respawn. Avoid duplicate slots.", MeterColours.Warning);
                if (advice != null) rows.Message(advice, MeterColours.Warning, suffix: tail);
            }
            if (role.FrameIssue) rows.Message(role.FrameAdvice, MeterColours.Warning);
            if (role.HasPoses) rows.Message(MeasureText.Poses, MeterColours.Warning);
            if (named && !compact)
                rows.Add("As", colour, LivePiece.Label(role.Key), MeterColours.Text, .7f, suffix: 0);
        }

        // The server does not watch the child, so a deleted one looks like one out of range.
        private static string Outline(MeasureRole role, OutlineState state)
        {
            if (state == OutlineState.Hidden) return "Outline hidden \u00b7 out of range or gone";
            if (state == OutlineState.Missing || role.Drawing == null) return "Outline unavailable";
            bool footprint = role.Drawing.Box != role.Drawing.MeasuredBox;
            return !footprint ? role.Moving ? "Moving snapshot" : null :
                role.Moving ? "Footprint override \u00b7 Moving snapshot" : "Footprint override";
        }

        private static string Metres(double n) =>
            (Math.Abs(n) < .005 ? 0 : n).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);

        // child is the mode of the tool in hand, or null without it.
        public static void Populate(PanelLayout rows, MeasureRole from, MeasureResult last,
            bool uncertain = false, bool? child = null, Outlines outlines = default(Outlines))
        {
            rows.Clear();
            if (from == null)
            {
                if (uncertain) rows.Message("Select a parent or use /sy measure clear", MeterColours.Warning);
                else if (child == true) rows.Add(null, MeterColours.Text, "Select a parent first.", MeterColours.Text, .72f);
            }
            else
            {
                var names = MeasureText.Names(from, last?.Measured);
                Role(rows, "Parent", MeterColours.Parent, from, names[0], names[1], child, outlines.From);
                if (last != null)
                    Role(rows, "Measured", MeterColours.Measured, last.Measured, names[2], names[3], child, outlines.Child, last);
                if (from.Part || last?.Measured.Part == true)
                    rows.Message("Measure only. Split the prefab and remeasure.", MeterColours.Warning);
                if (last != null)
                {
                    bool ground = last.Values.Mode == PinMode.Ground;
                    if (ground && !last.Measured.RequiresGround)
                        rows.Message("Pitch and roll reset. Fixed keeps over 1\u00b0.", MeterColours.Warning);
                    string levelled = MeasureText.Levelled(last);
                    if (levelled != null) rows.Message(levelled, MeterColours.Text);
                    var p = last.Values.OffsetMetres;
                    string xyz = "X " + Metres(p.X) + (ground ? "" : "    Y " + Metres(p.Y)) + "    Z " + Metres(p.Z) + " m";
                    rows.Add(ground ? "Ground" : "Fixed", MeterColours.Text, xyz, MeterColours.Text, .7f, optional: true);
                }
            }
        }
    }
}
