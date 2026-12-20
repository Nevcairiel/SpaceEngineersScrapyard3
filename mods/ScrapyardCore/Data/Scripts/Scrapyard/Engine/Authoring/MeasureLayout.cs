using System;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One anchor for the measurement, independent of how it was requested.
    public sealed class MeasureLayout
    {
        public readonly PanelLayout Strip, Details, Feedback;
        public bool ShowStrip { get; private set; }
        public bool ShowDetails { get; private set; }
        public bool ShowFeedback { get; private set; }
        public bool Compact => ShowFeedback && !ShowStrip;

        private readonly Func<string, float, Vector2> _measure;
        private MeasureRole _from;
        private MeasureResult _last;
        private bool _child, _uncertain, _equipped;
        private ToolPending _pending;
        private MeasureAction _placement;
        private string _caption, _status, _binding;
        private bool _switching, _busy, _rebind;
        private float _stripWidth;
        private float _width;
        private Vector2 _sample;
        private int _compactStrip, _compactDetails;

        public MeasureLayout(Func<string, float, Vector2> measure)
        {
            _measure = measure;
            Strip = new PanelLayout(3, 36, measure);
            Details = new PanelLayout(8, 0, measure);
            Feedback = new PanelLayout(2, 0, measure);
        }

        public void Prepare(Vector2 size, RectangleF alert, MeasureClient client, ToolControls tool, bool equipped, ToolButtons buttons = default(ToolButtons))
        {
            ShowStrip = ShowDetails = ShowFeedback = false;
            var from = client.From;
            var last = client.Last;
            if (!equipped && from == null) return;
            float width = ToolStrip.Width(size);
            string status = ToolStrip.Status(tool);
            if (_status != status || _binding != buttons.ReloadHint || _rebind != buttons.Rebind ||
                _switching != tool.Switching || _busy != tool.Busy || _stripWidth != width ||
                from != _from || last != _last || _equipped != equipped || _child != tool.Child ||
                _placement != tool.Placement || _pending != client.Pending || _uncertain != client.Uncertain)
            {
                Strip.Clear();
                if (ToolStrip.Header(Strip, false, tool, buttons, _measure, width))
                    MeasurePanel.Actions(Strip, tool.Child, from != null, tool.Placement, client.Pending);
                _status = status;
                _binding = buttons.ReloadHint;
                _rebind = buttons.Rebind;
                _busy = tool.Busy;
                _switching = tool.Switching;
                _stripWidth = width;
                MeasurePanel.Populate(Details, from, last, equipped && client.Uncertain, equipped && tool.Child);
                _from = from;
                _last = last;
                _child = tool.Child;
                _placement = tool.Placement;
                _pending = client.Pending;
                _uncertain = client.Uncertain;
                _equipped = equipped;
            }

            // Measure the strip even with the meter away. Only painted rectangles
            // are reserved for tag avoidance.
            if (!Strip.Prepare(size, 16, width, alert)) return;
            float top = Strip.Bounds.Bottom + 8;
            ShowDetails = Details.Count != 0 && Details.Prepare(size, top, width, alert);
            if (!equipped) return;
            ShowStrip = Details.Count == 0 || ShowDetails;
            string error = tool.ErrorCaption;
            bool sent = tool.Sent && last?.Outcome == SelectionOutcome.Exportable;
            if (error == null && !sent) return;

            SetCaption(error, width);
            float below = ShowDetails ? Details.Bounds.Bottom : top;
            bool retryCompact = _compactStrip == Strip.Revision && _compactDetails == Details.Revision;
            if (ShowStrip && !retryCompact && Feedback.Prepare(size, below, width, alert))
            {
                ShowFeedback = true;
                return;
            }
            if (error == null) return;

            // When the reason replaces the controls, the meter cannot act.
            ShowStrip = false;
            ShowFeedback = Feedback.Prepare(size, 16, width, alert) &&
                Feedback.Bounds.Bottom <= Strip.Bounds.Bottom;
            if (ShowFeedback && ShowDetails)
            {
                _compactStrip = Strip.Revision;
                _compactDetails = Details.Revision;
            }
        }

        private void SetCaption(string error, float width)
        {
            string caption = error ?? "Sent to clipboard";
            const float scale = .68f;
            var sample = _measure("Mg012", scale);
            if (_caption == caption && _width == width && _sample == sample) return;
            _caption = null;
            _compactStrip = 0;
            Feedback.Clear();
            var colour = error == null ? MeterColours.Copy : MeterColours.Error;
            float room = width - 2 * PanelLayout.Pad;
            if (_measure(caption, scale).X > room)
            {
                // Prefer a complete sentence on each line. If that does not
                // fit, find the last word boundary that fits the first line.
                int split = caption.IndexOf(". ", StringComparison.Ordinal) + 1;
                if (split == 0 || _measure(caption.Substring(0, split), scale).X > room ||
                    _measure(caption.Substring(split + 1), scale).X > room)
                {
                    split = caption.LastIndexOf(' ');
                    while (split > 0 && _measure(caption.Substring(0, split), scale).X > room)
                        split = caption.LastIndexOf(' ', split - 1);
                }
                if (split > 0)
                {
                    Feedback.Message(caption.Substring(0, split), colour, scale);
                    caption = caption.Substring(split + 1);
                }
            }
            Feedback.Message(caption, colour, scale, continued: Feedback.Count != 0);
            _caption = error ?? "Sent to clipboard";
            _width = width;
            _sample = sample;
        }
    }
}
