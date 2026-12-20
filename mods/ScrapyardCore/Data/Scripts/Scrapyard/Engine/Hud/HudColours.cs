using VRageMath;

namespace Scrapyard.Engine.Hud
{
    // Text drawn over the world has no panel behind it.
    public static class OverlayColours
    {
        public static readonly Color Cyan = new Color(100, 243, 255);
        public static readonly Color Amber = new Color(255, 207, 100);
        public static readonly Color Red = new Color(227, 65, 65);
    }

    public static class MeterColours
    {
        public static readonly Color Background = new Color(34, 41, 45, 232);
        public static readonly Color Ruler = new Color(152, 166, 173);
        public static readonly Color Control = new Color(195, 205, 209);
        public static readonly Color Disabled = new Color(137, 152, 158);
        public static readonly Color Text = new Color(236, 240, 241);
        public static readonly Color Parent = new Color(187, 233, 246);
        public static readonly Color Measured = new Color(224, 195, 150);
        public static readonly Color Warning = new Color(255, 203, 106);
        public static readonly Color Copy = new Color(204, 230, 206);
        public static readonly Color Error = new Color(255, 137, 130);
    }
}
