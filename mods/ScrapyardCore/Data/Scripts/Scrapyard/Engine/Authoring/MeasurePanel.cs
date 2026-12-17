using System;
using System.Globalization;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public static class MeasurePanel
    {
        internal static readonly Color Cyan = new Color(100, 243, 255);
        internal static readonly Color Amber = new Color(255, 207, 100);
        internal static readonly Color White = new Color(240, 246, 250);

        // A visible panel is not permission to handle clicks. Chat owns input while typing.
        public static bool Visible(int hud, bool chat, bool cursor, string screen) =>
            (hud == 1 || hud == 2) && (string.IsNullOrEmpty(screen) || chat && screen == "MyGuiScreenChat") &&
            (chat || !cursor);

        public static void Strip(PanelLayout rows, bool child, bool selected, MeasureAction placement, ToolPending pending)
        {
            rows.Clear();
            const string parent = "From \u00b7 Select Parent Grid";
            const string measure = "Measure Child Grid";
            const string pick = "[LMB] Pick child";
            if (child && selected && pending == ToolPending.None)
            {
                bool ground = placement == MeasureAction.Ground;
                string mode = ground ? "GROUND" : placement == MeasureAction.Fixed ? "FIXED" : "AUTO";
                var colour = ground ? new Color(138, 241, 161) : placement == MeasureAction.Fixed ? Cyan : White;
                rows.Add(measure, White, mode, colour, .82f, right: true);
            }
            else rows.Add(null, Cyan, child ? measure : parent, White, .82f);

            // Reserve the same two button columns in both modes.
            if (pending == ToolPending.Chat || pending == ToolPending.From)
                rows.Add(null, Cyan, pending == ToolPending.Chat ? "Waiting..." : "Selecting...", Cyan, .68f);
            else if (pending == ToolPending.Child)
                rows.Add("Measuring...", Cyan, "[RMB] Cancel", White, .64f, columnSample: pick);
            else if (!child)
                rows.Add("[LMB] Set From", Cyan, "[RMB] Measure", White, .64f, columnSample: pick);
            else if (selected)
                rows.Add(pick, Cyan, "[RMB] From   [Shift + RMB] Placement", White, .64f);
            else rows.Add("No parent", Amber, "[RMB] From", White, .64f, columnSample: pick);
        }

        private static void Role(PanelLayout rows, string label, Color colour, MeasureRole role, string name, string reference)
        {
            bool groups = role.Notice == FrameNotice.OtherGroupsRespawn || role.Check?.Groups > 1;
            var advice = role.Check?.Advice();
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
            rows.Add(label, colour, name, White, .85f, suffix: Math.Min(suffix, name.Length - 1));
            // Each role needs at most three required lines. Reserve the last two
            // for the shared export restriction and the Ground warning.
            if (reference != null)
                rows.Add("Reference", colour, reference, White, .72f, optional: true, suffix: Math.Min(5, reference.Length - 1));
            if (role.Part)
                rows.Add("Owner", Amber, role.Owner, White, .7f, suffix: Math.Min(8, role.Owner.Length - 1));
            if (groups && role.FrameIssue && advice != null)
                rows.Add(null, Amber, "Groups respawn. " + advice, Amber, .52f);
            else
            {
                if (groups) rows.Add(null, Amber, "Other groups respawn. Avoid duplicate slots.", Amber, .68f);
                if (advice != null) rows.Add(null, Amber, advice, Amber, .68f);
            }
            if (role.FrameIssue) rows.Add(null, Amber, role.FrameAdvice, Amber, .68f);
            if (named && !compact)
                rows.Add("As", colour, LivePiece.Label(role.Key), White, .7f, suffix: 0);
        }

        private static string Metres(double n) =>
            (Math.Abs(n) < .005 ? 0 : n).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);

        public static void Populate(PanelLayout rows, MeasureRole from, MeasureResult last,
            bool sent = false, bool uncertain = false, bool needsParent = false)
        {
            rows.Clear();
            if (from == null)
            {
                if (uncertain) rows.Add(null, Amber, "Select From or use /sy measure clear", Amber, .68f);
                else if (needsParent) rows.Add(null, Cyan, "Select From first.", White, .72f);
            }
            else
            {
                var names = MeasureText.Names(from, last?.Measured);
                Role(rows, "From", Cyan, from, names[0], names[1]);
                if (last != null) Role(rows, "Measured", Amber, last.Measured, names[2], names[3]);
                if (from.Part || last?.Measured.Part == true)
                    rows.Add(null, Amber, "Measure only. Split the prefab and remeasure.", Amber, .68f);
                if (last != null)
                {
                    bool ground = last.Values.Mode == PinMode.Ground;
                    if (ground && !last.Measured.RequiresGround)
                        rows.Add(null, Amber, "Pitch and roll reset. Use Fixed to keep them.", Amber, .68f);
                    if (sent && last.Outcome == SelectionOutcome.Exportable)
                        rows.Add(null, Cyan, "Sent to clipboard", Cyan, .68f, right: true);
                    var p = last.Values.OffsetMetres;
                    string xyz = "X " + Metres(p.X) + (ground ? "" : "    Y " + Metres(p.Y)) + "    Z " + Metres(p.Z) + " m";
                    rows.Add(ground ? "Ground" : "Fixed", White, xyz, White, .7f, optional: true);
                }
            }
        }
    }
}
