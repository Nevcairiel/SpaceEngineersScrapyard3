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

        private static void Role(PanelLayout rows, string label, Color colour, MeasureRole role, string name, string reference)
        {
            rows.Add(label, colour, name, White, .85f, suffix: Math.Min(5, name.Length - 1));
            // Each role needs at most three required lines. Reserve the last two
            // for the shared export restriction and the Ground warning.
            if (reference != null)
                rows.Add("Reference", colour, reference, White, .72f, optional: true, suffix: Math.Min(5, reference.Length - 1));
            if (role.Part)
                rows.Add("Owner", Amber, role.Owner, White, .7f, suffix: Math.Min(8, role.Owner.Length - 1));
            if (role.Notice == FrameNotice.OtherGroupsRespawn)
                rows.Add(null, Amber, "Other groups respawn at prefab positions.", Amber, .68f);
            if (role.FrameIssue) rows.Add(null, Amber, "Check live frame warning in chat.", Amber, .68f);
            else
            {
                string summary = role.Check?.Summary();
                if (!string.IsNullOrEmpty(summary)) rows.Add(null, Amber, summary, Amber, .68f);
            }
            if (role.Source == FrameSource.LiveOverride)
                rows.Add("As", colour, LivePiece.Label(role.Key), White, .7f, suffix: 0);
        }

        private static string Metres(double n) =>
            (Math.Abs(n) < .005 ? 0 : n).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);

        public static void Populate(PanelLayout rows, MeasureRole from, MeasureResult last)
        {
            rows.Clear();
            if (from != null)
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
                    var p = last.Values.OffsetMetres;
                    string xyz = "X " + Metres(p.X) + (ground ? "" : "    Y " + Metres(p.Y)) + "    Z " + Metres(p.Z) + " m";
                    rows.Add(ground ? "Ground" : "Fixed", White, xyz, White, .7f, optional: true);
                }
            }
        }
    }
}
