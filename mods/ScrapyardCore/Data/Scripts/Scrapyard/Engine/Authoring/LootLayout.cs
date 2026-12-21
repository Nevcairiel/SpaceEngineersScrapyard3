using System;
using System.Text;
using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One cached description per delivered snapshot. Changing the filter never changes the sample.
    public sealed class LootLayout : ToolLayout
    {
        public bool ShowingResult { get; private set; }
        public LootChoice DrawnChoice { get; private set; }
        private LootPreview _view;
        private LootChoice _choice, _label;
        private LootFeedback _feedback;
        private bool _browsing, _blocked, _loading;
        private LootOperation _mode;
        private Vector2 _sample, _size;
        private RectangleF _alert;
        private bool _missing, _equipped, _busy, _rebind;
        private string _status, _hint;
        private AuthorTool _next;
        private bool _valid;

        public LootLayout(Func<string, float, Vector2> measure) : base(measure, 28)
        { }

        public void Prepare(Vector2 size, RectangleF alert, ToolControls tool, ToolButtons buttons,
            bool equipped, LootPreview view, bool missing)
        {
            var mode = tool.LootMode;
            bool browsing = tool.Loot.PickerVisible(equipped);
            var choice = browsing ? tool.Loot.Choice : null;
            var label = browsing ? tool.Loot.PickerLabel : null;
            bool loading = browsing && tool.Loot.ShowLoading;
            var feedback = equipped ? tool.Loot.Feedback : null;
            string status = ToolStrip.Status(tool);
            var sample = _measure("Mg012", .68f);
            if (_valid && _choice == choice && _label == label && _loading == loading &&
                _feedback == feedback && _browsing == browsing &&
                _blocked == buttons.WheelBlocked && view == _view && mode == _mode && size == _size && alert.Equals(_alert) &&
                missing == _missing && equipped == _equipped && sample == _sample &&
                status == _status && _busy == tool.Busy && _next == tool.Next &&
                _hint == buttons.ReloadHint && _rebind == buttons.Rebind) return;
            _valid = ShowStrip = ShowDetails = ShowingResult = false;
            DrawnChoice = null;
            _blocked = buttons.WheelBlocked;
            _choice = choice;
            _label = label;
            _loading = loading;
            _feedback = feedback;
            _browsing = browsing;
            _view = view;
            _mode = mode;
            _missing = missing;
            _size = size;
            _alert = alert;
            _equipped = equipped;
            _sample = sample;
            _busy = tool.Busy;
            _status = status;
            _next = tool.Next;
            _hint = buttons.ReloadHint;
            _rebind = buttons.Rebind;
            float width = ToolStrip.Width(size);
            Strip.Clear();
            Details.Clear();
            if (ToolStrip.Header(Strip, AuthorTool.Loot, tool, buttons, _measure, width))
            {
                bool inspect = mode == LootOperation.Inspect;
                string next = inspect ? "Preview" : mode == LootOperation.Preview ? "Overlaps" : "Inspect";
                string purpose = inspect ? "Copy block selector XML" :
                    mode == LootOperation.Preview ? "Show inventory matches" : "Show multiple matches";
                Strip.Add(mode.ToString(), MeterColours.Text, purpose, MeterColours.Control, ToolStrip.ModeScale, right: true);
                string wheel = inspect || _blocked ? "" : "   [Wheel] Rules";
                Strip.Add(inspect ? "[LMB] Copy" : "[LMB] Scan", MeterColours.Control,
                    "[RMB] " + next + wheel, MeterColours.Text, .64f);
            }
            if (!PlaceStrip(size, width, alert, equipped)) return;
            if (browsing)
            {
                string key = label?.Key ?? (view?.Paste == true ? view.Key : null);
                if (key != null)
                {
                    string position = label == null ? null : label.Position + "/" + label.Total;
                    Details.Add("Loot rules", MeterColours.Parent, DisplayName(key), MeterColours.Text, .68f,
                        suffix: 0, trailing: loading ? "Loading..." : position);
                    if (label != null && label.Skipped > 0)
                        Details.Message(label.Skipped + " oversized keys skipped", MeterColours.Warning);
                }
                else if (loading) Field("Loot rules", "Loading...", MeterColours.Control);
                AddFeedback(width);
                PlaceDetails(size, alert);
                if (ShowDetails) DrawnChoice = choice;
            }
            else if (view != null && mode != LootOperation.Inspect)
            {
                // Keep scope and omissions truthful even if a small viewport cannot fit eight rows.
                for (int rows = view.Rows.Count; rows >= 0; rows--)
                {
                    Details.Clear();
                    Describe(view, rows, mode == LootOperation.Overlaps, missing);
                    AddFeedback(width);
                    if (PlaceDetails(size, alert)) { ShowingResult = true; break; }
                }
            }
            if (!ShowDetails && feedback != null)
            {
                Details.Clear();
                AddFeedback(width);
                PlaceDetails(size, alert);
            }
            _valid = true;
        }

        // Bound the text passed to pixel fitting, even for near-packet-sized names.
        // Selection and clipboard actions always keep the original string.
        private static string DisplayName(string value)
        {
            if (value.Length <= 80) return value;
            int end = char.IsHighSurrogate(value[78]) ? 78 : 79;
            return value.Substring(0, end) + "…";
        }

        private void AddFeedback(float width)
        {
            if (_feedback == null) return;
            if (_feedback.Definition != null) Field("Block", _feedback.Definition, MeterColours.Text, name: true);
            string text = _feedback.Message;
            if (text == LootScope.NeedsRules)
                text = !_blocked ? "Scroll to choose rules, then scan" :
                    _mode == LootOperation.Overlaps ? "Use /sy loot overlaps <rules>" : "Use /sy loot preview <rules>";
            if (text != null) Wrap(DisplayName(text), _feedback.Warning ? MeterColours.Warning : MeterColours.Copy, width);
            if (_feedback.Wildcard) Wrap("Matches every subtype of this type", MeterColours.Warning, width);
        }

        private void Wrap(string text, Color colour, float width)
        {
            for (int line = 0; line < 3; line++)
            {
                int end = text.Length;
                while (line < 2 && end > 0 && _measure(text.Substring(0, end), .68f).X > width - 2 * PanelLayout.Pad)
                    end = text.LastIndexOf(' ', end - 1);
                if (end <= 0 || end == text.Length)
                {
                    Details.Message(text, colour, continued: line > 0, suffix: 0);
                    break;
                }
                Details.Message(text.Substring(0, end), colour, continued: line > 0);
                text = text.Substring(end + 1);
            }
        }

        private void Field(string label, string value, Color colour, int? count = null, bool name = false)
        {
            Details.Add(label, MeterColours.Parent, name ? DisplayName(value) : value, colour, .61f, suffix: name ? 0 : -1,
                trailing: count?.ToString());
        }

        private void Describe(LootPreview v, int rows, bool overlaps, bool missing)
        {
            Details.Add(overlaps ? "Overlaps" : "Preview", MeterColours.Text, DisplayName(v.Key), MeterColours.Parent,
                .68f, suffix: 0, columnSample: "Inventory", bar: OverlayColours.Cyan);
            if (v.Paste)
            {
                Details.Message("Hypothetical · aimed group only", MeterColours.Warning);
                Details.Message("Unprocessed · assumed unclaimed", MeterColours.Warning, continued: true);
            }
            if (v.Pending) Details.Message("Cluster loot pending at scan", MeterColours.Warning);
            if (v.Excluded > 0) Field("Claimed", "Grids excluded", MeterColours.Warning, v.Excluded);
            if (missing) Details.Message("Markers unavailable · check replication", MeterColours.Warning);
            Field("Aim", Definition(v), MeterColours.Text, name: true);
            if (!v.Inventory) Field("Match", "No inventory on aimed block", MeterColours.Control);
            else if (!v.Eligible) Field("Match", "Excluded by claim", MeterColours.Warning);
            else if (v.Aimed.Count == 0) Field("Match", "No matching rule", MeterColours.Control);
            else
            {
                for (int i = 0; i < Math.Min(3, v.Aimed.Count); i++)
                    Field("Match #" + v.Aimed[i].Number, v.Aimed[i].Container, MeterColours.Copy, name: true);
                if (v.Aimed.Count > 3) Field("More", (v.Aimed.Count - 3) + (v.Handheld ? " more matches" : " more matches · see chat"), MeterColours.Copy);
            }
            if (v.Total == 0) Field("Inventory", "No eligible inventory blocks", MeterColours.Warning);
            else
            {
                string total = overlaps ? "Total (" + (v.Total - v.Overlaps) + " hidden)" : "Total";
                Field("Inventory", total, MeterColours.Text, v.Total);
                Field("Dash", "Unmatched", MeterColours.Text, v.Unmatched);
                Field("Plus", "Single match", OverlayColours.Cyan, v.Total - v.Unmatched - v.Overlaps);
                Field("Diamond", v.Overlaps == 0 ? "No overlaps" : "Overlaps", OverlayColours.Amber, v.Overlaps);
            }
            if (v.Rules > rows || v.OmittedMarkers != 0)
                Field("Omitted", (v.Rules - rows) + " rules · " + v.OmittedMarkers + " markers", MeterColours.Warning);
            if (rows > 0)
                Details.Add("Rule", MeterColours.Parent, "Container", MeterColours.Parent, .63f, trailing: "Eligible");
            for (int i = 0; i < rows; i++)
            {
                var r = v.Rows[i];
                Field("#" + r.Number, r.Container, MeterColours.Control, r.Count, name: true);
            }
        }

        private static string Definition(LootPreview v) => v.Hit.Type +
            (v.Hit.Subtype.Length == 0 ? " (empty subtype)" : "/" + v.Hit.Subtype);

        // A very long definition, rule key or list of matches still has an unabridged private reading.
        internal static string Extra(LootPreview v)
        {
            bool needed = v.Key.Length > 30 || v.Hit.Type.Length + v.Hit.Subtype.Length > 34 || v.Aimed.Count > 3;
            foreach (var r in v.Aimed) if (r.Container.Length > 26) needed = true;
            if (!needed) return null;
            var text = new StringBuilder(v.Key).Append(" · ").Append(Definition(v));
            foreach (var r in v.Aimed) text.Append("\n#").Append(r.Number).Append("   ").Append(r.Container);
            return text.ToString();
        }
    }
}
