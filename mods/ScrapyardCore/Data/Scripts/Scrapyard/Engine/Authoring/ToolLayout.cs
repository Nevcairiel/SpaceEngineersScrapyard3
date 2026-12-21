using System;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // All three tools measure the controls even when holstered. The data panel
    // stays anchored, but the hidden strip neither takes input nor blocks markers.
    public abstract class ToolLayout
    {
        protected const int Top = 16;
        protected readonly Func<string, float, Vector2> _measure;
        public readonly PanelLayout Strip, Details;
        public bool ShowStrip { get; protected set; }
        public bool ShowDetails { get; protected set; }
        protected float DetailsTop => Strip.Bounds.Bottom + 8;

        protected ToolLayout(Func<string, float, Vector2> measure, int detailRows)
        {
            _measure = measure;
            Strip = new PanelLayout(3, 36, measure);
            Details = new PanelLayout(detailRows, 0, measure);
        }

        protected bool PlaceStrip(Vector2 size, float width, RectangleF alert, bool equipped)
        {
            bool fits = Strip.Prepare(size, Top, width, alert);
            ShowStrip = equipped && fits;
            return fits;
        }

        protected bool PlaceDetails(Vector2 size, RectangleF alert)
        {
            ShowDetails = Details.Count != 0 && Details.Prepare(size, DetailsTop, Strip.Bounds.Width, alert);
            return ShowDetails;
        }
    }
}
