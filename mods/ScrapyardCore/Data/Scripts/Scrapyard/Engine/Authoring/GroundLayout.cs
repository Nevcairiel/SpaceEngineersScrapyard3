using System;
using System.Globalization;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One captured trial per frame. Never turn a truncated or failed
    // presentation into permission to copy a different prediction.
    public sealed class GroundLayout : ToolLayout
    {
        private GroundPrediction _view;
        private int _markers;
        private string _error;
        private bool _refresh, _away, _stripAway, _sent, _review, _local, _copying;
        private float? _requested;
        private float _width;
        private Vector2 _sample;
        private string _status, _hint;
        private bool _adjust, _stripRefresh, _pending, _wheelPending, _stripCopy, _shift, _blocked, _busy, _switching, _rebind;
        private float _stripWidth;

        public GroundLayout(Func<string, float, Vector2> measure) : base(measure, 28)
        { }

        public void Prepare(Vector2 size, RectangleF alert, GroundClient client, ToolControls tool,
            ToolButtons buttons, bool equipped)
        {
            ShowStrip = ShowDetails = false;
            var draft = client.Draft;
            float width = ToolStrip.Width(size);
            var sample = _measure("Mg012", .68f);
            string status = ToolStrip.Status(tool);
            bool copying = draft.CopyPending && !client.TypedPending && status == null;
            bool away = client.OutOfRange;
            bool blocked = buttons.WheelBlocked || buttons.UnitsPerNotch <= 0;
            if (_stripWidth != width || _sample != sample || _status != status || _hint != buttons.ReloadHint ||
                _adjust != (draft.View != null) || _stripRefresh != draft.NeedsRefresh || _stripAway != away ||
                _pending != draft.Pending || _wheelPending != draft.WheelPending || _stripCopy != copying ||
                _shift != buttons.Shift || _blocked != blocked || _busy != (tool?.Busy == true) ||
                _switching != (tool?.Switching == true) || _rebind != buttons.Rebind)
            {
                _stripWidth = 0;
                Strip.Clear();
                if (ToolStrip.Header(Strip, AuthorTool.Ground, tool, buttons, _measure, width, copying))
                    Actions(draft, buttons, copying, away);
                _status = status;
                _hint = buttons.ReloadHint;
                _adjust = draft.View != null;
                _stripRefresh = draft.NeedsRefresh;
                _stripAway = away;
                _pending = draft.Pending;
                _wheelPending = draft.WheelPending;
                _stripCopy = copying;
                _shift = buttons.Shift;
                _blocked = blocked;
                _busy = tool?.Busy == true;
                _switching = tool?.Switching == true;
                _rebind = buttons.Rebind;
                _stripWidth = width;
            }
            if (!PlaceStrip(size, width, alert, equipped)) return;

            var error = equipped ? client.ErrorCaption : null;
            bool sent = equipped && client.Sent;
            bool progress = equipped && copying;
            // Copy rechecks Draft. Showing its offset again would shift all
            // the readings below it until the reply arrives.
            float? requested = draft.CopyPending ? null : draft.Requested;
            if (_view != draft.View || _markers != draft.VisibleMarkers || _error != error ||
                _refresh != draft.NeedsRefresh || _away != away ||
                _review != draft.Review || _local != draft.Local || _sent != sent ||
                _copying != progress || _requested != requested || width != _width || _sample != sample)
            {
                _width = 0;
                Details.Clear();
                if (draft.View != null) Describe(draft, width, requested, away);
                if (error != null) Wrap(error, MeterColours.Error, width, 3);
                else if (progress) Details.Add(null, MeterColours.Control, "Copying…", MeterColours.Control, .68f);
                else if (sent) Details.Message("Sent to clipboard", MeterColours.Copy);
                _view = draft.View;
                _markers = draft.VisibleMarkers;
                _error = error;
                _refresh = draft.NeedsRefresh;
                _away = away;
                _review = draft.Review;
                _local = draft.Local;
                _sent = sent;
                _copying = progress;
                _requested = requested;
                _sample = sample;
                _width = width;
            }
            PlaceDetails(size, alert);
            if (Details.Count > 0 && !ShowDetails) ShowStrip = false;
        }

        private void Actions(GroundDraft draft, ToolButtons b, bool copying, bool away)
        {
            var ready = away ? MeterColours.Disabled : MeterColours.Control;
            bool adjust = draft.View != null;
            string state = adjust ? "Adjust" : "Select";
            string primary = null;
            string action;
            var colour = MeterColours.Control;
            if (draft.Pending)
            {
                if (copying) primary = "[LMB] Copy";
                else if (!draft.WheelPending) state = "Working...";
                action = b.Shift ? "Release Shift for [RMB] Cancel" : "[RMB] Cancel";
            }
            else if (!adjust) action = b.Shift ? "Release Shift to inspect" : "[LMB] Inspect aimed grid";
            else if (b.Shift)
            {
                action = "[LMB] Raise 0.25 m     [RMB] Lower 0.25 m";
                colour = ready;
            }
            else
            {
                primary = draft.NeedsRefresh ? "[LMB] Refresh" : "[LMB] Copy";
                action = "[RMB] Clear";
            }
            if (adjust && (!draft.Pending || draft.WheelPending || copying))
            {
                string step = b.WheelBlocked || b.UnitsPerNotch <= 0 ? "Shift-click ±0.25 m" :
                    b.Shift && !copying ? "Wheel ±0.01 m" : "Wheel ±0.25 m   Shift ±0.01 m";
                Strip.Add(state, MeterColours.Text, step, copying ? MeterColours.Disabled : ready,
                    ToolStrip.ModeScale, right: true);
            }
            else Strip.Add(null, MeterColours.Text, state, MeterColours.Text, ToolStrip.ModeScale);
            Strip.Add(primary, copying ? MeterColours.Disabled : ready, action, colour, .68f);
        }

        private static string M(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Offset(float n) => GroundOffset.Number(n) + " m";

        // A paste has no definition, so the trial takes the defaults for its limits.
        internal static readonly string DefaultLimits = M(ContentDefaults.MaxSlope) + "\u00b0 / " +
            M(ContentDefaults.MaxHeightVariation) + " m";

        private void Value(string label, string value)
            => Details.Add(label, MeterColours.Parent, value, MeterColours.Text, .68f);

        // One row for all of it: the fullest panel has no room for another.
        private void Frame(LivePiece piece)
        {
            string limit = piece.Source == FrameSource.Live ? " \u00b7 default limits " + DefaultLimits :
                piece.Notice == FrameNotice.OtherGroupsRespawn ? " \u00b7 other groups respawn" : null;
            Details.Add("Frame", MeterColours.Parent, piece.Source + limit, limit == null ? MeterColours.Text : MeterColours.Warning, .68f);
            // But for this one: beside the groups it would be too wide for the panel.
            if (piece.HasPoses) Details.Message(MeasureText.Poses, MeterColours.Warning);
        }

        private void Wrap(string text, Color colour, float width, int lines = 4)
        {
            float room = width - 2 * PanelLayout.Pad;
            int start = 0;
            while (start < text.Length)
            {
                int end = text.Length;
                while (end > start && _measure(text.Substring(start, end - start), .68f).X > room)
                {
                    int split = text.LastIndexOf(' ', end - 1, end - start);
                    if (split <= start || lines == 1)
                    {
                        // A server error may contain a very long unbroken name.
                        // Leave the actions and terrain restriction intact.
                        Details.Message(text.Substring(start), colour, continued: start > 0, suffix: 0);
                        return;
                    }
                    end = split;
                }
                Details.Message(text.Substring(start, end - start), colour, continued: start > 0);
                lines--;
                start = end + 1;
            }
        }

        private void DescribeOutlines(GroundDraft draft)
        {
            var envelope = draft.Envelope;
            var up = draft.Snapshot.Trace.Up;
            if (envelope == null || !PiecePose.Unit(up)) return;
            var anchor = draft.Snapshot.Anchor;
            var result = draft.View.Standing;
            bool different = envelope.Different(anchor.Box);
            if (different || !envelope.Correspond(anchor.Box, result.World, up))
                Details.Add(null, MeterColours.Parent, "Grey selected group · Amber planner", MeterColours.Parent,
                    .68f, optional: true);
            if (result.Code != StandingFailure.None) return;
            double shift = GroundEnvelope.Shift(anchor, result, up);
            if (double.IsNaN(shift) || double.IsInfinity(shift)) return;
            string label = different ? "Effective bottom shift" : "Bottom shift";
            string value = shift.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " m";
            if (Vector3D.DistanceSquared(result.World.Up, up) > 1e-10 ||
                Vector3D.DistanceSquared(anchor.World.Up, up) > 1e-10) value += " at centre";
            Details.Add(null, MeterColours.Parent, label + "  " + value, MeterColours.Text, .68f, optional: true);
        }

        private void Describe(GroundDraft draft, float width, float? requested, bool away)
        {
            var reply = draft.Snapshot;
            var view = draft.View;
            var s = view.Standing;
            string name = string.IsNullOrEmpty(reply.Identity.Name) ? "Unnamed grid" : reply.Identity.Name;
            Details.Add("Ground", MeterColours.Parent, name, MeterColours.Text, .82f,
                suffix: Math.Min(5, name.Length - 1), bar: OverlayColours.Cyan);
            Frame(reply.Identity);
            Wrap("Hypothetical terrain placement · ignores decks", MeterColours.Warning, width);
            Value("Effective", Offset(view.Effective));
            Value("Draft", Offset(view.Offset));
            if (requested.HasValue) Value("Requested", Offset(requested.Value));
            if (!draft.SurveyAvailable) Details.Message("Support survey unavailable", MeterColours.Warning);
            if (draft.NeedsRefresh)
            {
                Details.Message(away ? "Out of range · return to refresh" : "Moved or stale · refresh", MeterColours.Warning);
                return;
            }
            if (!draft.Local) Details.Add(null, MeterColours.Control, "Server adjustments", MeterColours.Control, .68f);
            if (draft.Review) Details.Message("Changed · review before copying", MeterColours.Warning);
            if (!string.IsNullOrEmpty(s.Failure)) Wrap(s.Failure, MeterColours.Error, width);
            if (s.Samples > 0)
            {
                Value("Slope", M(s.Slope) + "° · " + s.Samples + " samples");
                if (reply.Trace.Thinned)
                    Value("Terrain dots", reply.Trace.Count + " of " + reply.Trace.Total + " retained");
                if (s.Code == StandingFailure.SmallGrid) DescribeOutlines(draft);
                Value("Low / high", M(s.Low) + " / " + M(s.High) + " m");
                if (s.Code == StandingFailure.None)
                {
                    Value("Bottom", M(s.Bottom) + " m");
                    DescribeOutlines(draft);
                    if (s.Bottom <= s.Low) Value("Burial", M(s.Low - s.Bottom) + " to " + M(s.High - s.Bottom) + " m");
                    else Value("Clearance", M(s.Bottom - s.High) + " to " + M(s.Bottom - s.Low) + " m");
                }
            }
            if (s.Limit == StandingLimit.StaticLift) Details.Message("Static grid · positive offset ignored", MeterColours.Warning);
            else if (s.Limit == StandingLimit.DynamicSink) Details.Message("Dynamic grid · negative offset ignored", MeterColours.Warning);
            else if (s.Limit == StandingLimit.Burial) Details.Message("Minimum burial limits the bottom", MeterColours.Warning);
            var wheels = reply.Wheels;
            if (!draft.SurveyAvailable || wheels.Total == 0) return;
            int grid = 0, terrain = 0, gaps = 0;
            double gap = double.PositiveInfinity;
            for (int i = 0; i < wheels.Readings.Count; i++)
            {
                var wheel = draft.Marker(i);
                if (wheel?.Hit?.Kind == SurfaceKind.Grid) grid++;
                else if (wheel?.Hit?.Kind == SurfaceKind.Terrain) terrain++;
                else if (wheel?.Gap != null)
                {
                    gap = Math.Min(gap, wheel.Gap.Value);
                    gaps++;
                }
            }
            Value("Wheel hits", (grid + terrain) + "/" + wheels.Total + " · grid " + grid + " · terrain " + terrain);
            if (wheels.Readings.Count < wheels.Total)
                Value("Wheels checked", wheels.Readings.Count + " of " + wheels.Total);
            if (gaps > 0) Value("Gap at probes", M(gap) + " m min · " + gaps + " confirmed");
            if (wheels.Incomplete || grid + terrain + gaps < wheels.Total)
                Details.Message("Partial or unresolved wheel support", MeterColours.Warning);
        }
    }
}
