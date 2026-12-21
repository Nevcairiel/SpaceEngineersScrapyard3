using System;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    internal static class ToolStrip
    {
        public const float ModeScale = .82f;

        public static float Width(Vector2 size) =>
            (float)Math.Min(size.X - 32, Math.Max(520, Math.Ceiling(size.Y * 520 / 1080)));

        public static string Status(ToolControls tool)
        {
            if (tool == null) return null;
            if (tool.TrackingFailed) return "Cannot track paste. Use chat.";
            if (tool.PasteActive) return "Finish paste or dismiss with Esc or 0";
            if (tool.PasteBlocked) return "Release controls after paste";
            if (tool.Active == AuthorTool.Loot && tool.Loot?.HandheldPending == true)
                return tool.Loot.InspectPending ? "Inspecting..." : "Scanning...";
            if (tool.Waiting) return "Waiting for command...";
            return null;
        }

        // All three rows use the same scales across tools. The first
        // alternative is also a complete binding if all three won't fit.
        public static bool Header(PanelLayout rows, AuthorTool current, ToolControls tool, ToolButtons b,
            Func<string, float, Vector2> measure, float width, bool copying = false)
        {
            string status = Status(tool);
            string title = current.ToString();
            if (tool?.Switching == true)
            {
                string next = tool.Next.ToString();
                string hint = b.ReloadHint;
                string text = null;
                if (!string.IsNullOrEmpty(hint) && !b.Rebind)
                {
                    float room = width - 2 * PanelLayout.Pad - 36 - 14 - measure(title, .68f).X;
                    text = "[" + hint + "] " + next;
                    if (measure(text, .68f).X > room)
                    {
                        int cut = hint.IndexOf(" / ", StringComparison.Ordinal);
                        if (cut > 0) text = "[" + hint.Substring(0, cut) + "] " + next;
                        if (measure(text, .68f).X > room) text = null;
                    }
                }
                bool warn = text == null;
                if (warn) text = b.Rebind ? "Conflict: rebind Reload" : "Bind Reload in Controls";
                if (status != null || tool.Busy && !copying) text = "Switch unavailable";
                var colour = warn ? MeterColours.Warning : copying ? MeterColours.Disabled : MeterColours.Control;
                rows.Add(title, MeterColours.Text, text, colour,
                    .68f, right: true, bar: OverlayColours.Cyan);
            }
            if (status == null) return true;
            rows.Add(null, MeterColours.Warning, status, MeterColours.Warning, ModeScale);
            rows.Add(null, MeterColours.Control, "Tool input paused", MeterColours.Control, .68f);
            return false;
        }
    }
}
