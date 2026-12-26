using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Content;
using Scrapyard.Game.Directing;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // The test supplies the camera, owner identities and clipboard. Use the actual game
    // adapter and issue the same chat commands on both paths, with no report registration.
    internal sealed class MeasureDelivery : IDisposable
    {
        private readonly object _player = new object();
        private readonly ReportPeer _peer = new ReportPeer(Guid.NewGuid());
        private readonly SelectionService _selection;
        private readonly MeasureServer _server;
        private readonly MeasureClient _client;
        private readonly MeasureView _view;
        private long _tick;

        // Capture immediate calls without asking the dedicated server for a camera or fonts.
        private sealed class Capture : IPreviewCanvas
        {
            public readonly int[] Lines = new int[2], Labels = new int[2], Bottom = new int[2];
            public bool Part;
            public Vector3D Project(Vector3D world) => Vector3D.Zero;
            public Vector2 Measure(string text) => new Vector2(text.Length * 9, 18);
            public void Line(bool child, PreviewLine style, Vector3D start, Vector3D end)
            {
                if (!start.IsValid() || !end.IsValid() || start == end) throw new InvalidOperationException("Bad preview edge");
                Lines[child ? 1 : 0]++;
                if (style == PreviewLine.Bottom) Bottom[child ? 1 : 0]++;
            }
            public void Text(bool child, string text, Vector2 position)
            {
                Labels[child ? 1 : 0]++;
                if (text.Contains("Measure only")) Part = true;
            }
            public bool Matches(int index, MeasureRole role)
            {
                if (role == null) return Lines[index] == 0 && Labels[index] == 0;
                var d = role.Drawing;
                return d != null && Lines[index] == (d.Box == d.MeasuredBox ? 14 : 26) &&
                    Bottom[index] == 6 && Labels[index] >= 2 && Labels[index] <= 5;
            }
        }
        private readonly CommandChat _chat;
        private readonly List<string> _errors = new List<string>();
        private SelectionRay _ray;
        private string _clipboard = "marker", _last;
        private int _copies, _notifications;
        private byte[] _late;

        public MeasureDelivery(ClusterTable table, GameDirectorWorld planets, bool guest)
        {
            var access = new SelectionAccess(() => 1, () => guest, id => _player, id => true, id => _peer);
            _selection = new SelectionService(new SelectionWorld(access, planets, ScrapyardSession.Content), ScrapyardSession.Content, table);
            _server = new MeasureServer(_selection, id => _peer, id => true, id => false, access.Guest,
                (id, bytes) =>
                {
                    if (id != 2) throw new InvalidOperationException("Wrong measurement recipient");
                    _client.Receive(bytes, true);
                    if (_client.Last?.Outcome == SelectionOutcome.Exportable) _late = bytes;
                    return true;
                }, ex => _errors.Add(ex.Message));
            Func<MeasureRequest, MeasureResult> local = q => _server.Local(access.Local(), q);
            _client = new MeasureClient(guest ? null : local, () => guest ? _peer.Key : Guid.Empty, () => _player,
                () => true, () => _ray, bytes =>
                {
                    if (!guest) throw new InvalidOperationException("Host sent a packet");
                    _server.Receive(2, false, 1, bytes);
                    return true;
                },
                text => _last = text, xml => { _copies++; _clipboard = xml; }, text => _notifications++, () => { });
            _server.LocalLoss = _client.Lost;
            _client.AfterLocal = _server.FlushLoss;
            _view = new MeasureView(_client, PreviewBinding.Bind);
            _chat = new CommandChat(_ => false, (_, text) => _errors.Add(text), ex => _errors.Add("text route"));
            _chat.Measure = _client.Request;
        }

        // Check the independently measured pin survived delivery, then load the actual
        // clipboard as a slot. The formatter under test must not supply the expected text.
        private bool MatchesPin(string exact)
        {
            var result = _client.Last;
            if (result?.Outcome != SelectionOutcome.Exportable) return false;
            var measured = result.Values;
            if (measured.Export().Xml != exact || (_clipboard != exact && _clipboard.Length >= exact.Length))
                return false;

            var content = new GameContentFiles().FromXml<ContentXml>(
                "<ScrapyardContent><Structure Prefab=\"Parent\"><Slot Ref=\"Child\">" + _clipboard +
                "</Slot></Structure></ScrapyardContent>");
            var xml = content.Structures[0].Slots[0].Pinned;
            var log = new ContentLog();
            var pin = DefinitionBuilder.Pinned(xml, "", new Where(), log);
            if (pin == null || log.ErrorCount != 0 || pin.OnGround != (measured.Mode == PinMode.Ground)) return false;
            Vector3D delta = pin.Offset - measured.OffsetMetres;
            if (!(Math.Abs(delta.X) <= 0.001 && Math.Abs(delta.Y) <= 0.001 && Math.Abs(delta.Z) <= 0.001)) return false;
            if (pin.OnGround)
                return xml.Offset.y == null && xml.Yaw != null &&
                    (Headings.Direction(Headings.FromDegrees(pin.Yaw)) - Headings.Direction(measured.YawRadians)).Length() <= 1e-5;

            double limit = 0.005 * Math.PI / 180;
            // Up to 1 degree of tilt the copy is level and has a Yaw. How far the cart sags isn't fixed.
            if (measured.Up.Y >= Math.Cos(Math.PI / 180))
                return xml.Yaw != null && xml.Forward == null && xml.Up == null && (PlanJob.Local(pin).Up - Vector3D.Up).Length() < 1e-6 &&
                    (Headings.Direction(Headings.FromDegrees(pin.Yaw)) - Headings.Direction(PlanJob.PinnedTurn(
                        MatrixD.CreateWorld(Vector3D.Zero, measured.Forward, measured.Up)))).Length() <= limit + 1e-6;

            if (xml.Yaw != null || xml.Forward == null || xml.Up == null) return false;
            var expected = MatrixD.CreateWorld(Vector3D.Zero, measured.Forward, measured.Up);
            var actual = PlanJob.Local(pin);
            // The trace of the relative rotation is 1 + 2 cos(angle).
            double trace = Vector3D.Dot(expected.Right, actual.Right) + Vector3D.Dot(expected.Up, actual.Up)
                + Vector3D.Dot(expected.Forward, actual.Forward);
            double turn = PlanJob.PinnedTurn(actual) - PlanJob.PinnedTurn(expected);
            return (trace - 1) / 2 >= Math.Cos(limit) && Math.Cos(turn) >= Math.Cos(limit);
        }

        public void Check(string suffix, SelectionRay ray, SelectionOutcome expected, string xml = null)
        {
            _ray = ray;
            bool broadcast = true;
            int before = _copies;
            string marker = _clipboard;
            _last = null;
            _chat.Entered("/sy measure" + suffix, ref broadcast);
            for (int j = 0; j < 15; j++) _server.Update();
            if (_late != null) _client.Receive(_late, true);
            bool valid = !broadcast && _errors.Count == 0 && _last != null && _notifications == _copies;
            if (expected == SelectionOutcome.Exportable)
                valid &= _copies == before + 1 && _client.Last?.Outcome == expected &&
                    (xml != null ? MatchesPin(xml) : _clipboard.StartsWith("<Pinned"));
            else
            {
                valid &= _copies == before && marker == _clipboard;
                if (expected == SelectionOutcome.MeasuredOnly) valid &= _client.Last?.Outcome == expected && _last.Contains("Measure only");
                else if (expected == SelectionOutcome.Selected) valid &= _client.From != null && _client.Last == null;
                else if (expected == SelectionOutcome.Cleared) valid &= _client.From == null && _client.Last == null;
                else valid &= _client.Last == null && _last.Contains(xml);
            }
            var from = _client.From;
            var severity = expected == SelectionOutcome.Failed ? ReplySeverity.Error :
                expected == SelectionOutcome.MeasuredOnly || from?.Part == true ? ReplySeverity.Warning : ReplySeverity.Normal;
            valid &= _last != null && CommandWire.Severity(_last) == severity;
            var child = _client.Last?.Measured;
            _view.Update(++_tick);
            var capture = new Capture();
            _view.Draw(capture, 2, new Vector2(1920, 1080), Vector2.Zero, Vector3D.Zero, Vector3D.Forward);
            if (!capture.Matches(0, from) || !capture.Matches(1, child) ||
                capture.Part != (from?.Part == true || child?.Part == true))
                throw new InvalidOperationException("Preview " + suffix + " lines " + capture.Lines[0] + "/" +
                    capture.Lines[1] + ", labels " + capture.Labels[0] + "/" + capture.Labels[1]);
            if (!valid) throw new InvalidOperationException("Measurement delivery " + suffix + " expected " + expected +
                ", got " + _last + " " + string.Join(" ", _errors));
        }

        // Drive the real pick and clipboard paths through the same press edges as
        // a client. Host and guest both use the same stationary grid fixtures.
        public void Handheld(SelectionRay parent, SelectionRay fixedRay, SelectionRay groundRay, string fixedPin, string groundPin)
        {
            var focus = new ToolFocus { Body = _player, Item = new object(), Visible = true };
            var tool = new ToolControls(_client, () => focus);
            _client.Update();
            tool.Presented(true);
            _last = null;
            int copies = _copies, notifications = _notifications;
            // The child has a real floor. Contact alone must never select it as the parent.
            long revision = _client.Revision;
            string marker = _clipboard;
            Toggle(tool);
            Click(tool, fixedRay);
            if (!tool.Child || _client.From != null || _client.Last != null || _client.Revision != revision ||
                _client.Pending != ToolPending.None || _copies != copies || _clipboard != marker)
                throw new InvalidOperationException("Measured without an explicit parent");
            Toggle(tool);
            Click(tool, parent);
            Click(tool, fixedRay);
            if (!MatchesPin(fixedPin) || !tool.Sent) throw new InvalidOperationException("Handheld Auto pin");
            string autoPin = _clipboard;
            Click(tool, default(SelectionRay), true);
            Click(tool, fixedRay);
            if (!MatchesPin(fixedPin) || _clipboard != autoPin || tool.Placement != MeasureAction.Fixed)
                throw new InvalidOperationException("Handheld Fixed pin");
            Click(tool, default(SelectionRay), true);
            Click(tool, groundRay);
            if (!MatchesPin(groundPin) || tool.Placement != MeasureAction.Ground || _copies != copies + 3 ||
                _notifications != notifications || _last != null || _errors.Count != 0)
                throw new InvalidOperationException("Handheld Ground pin or feedback: " + string.Join(" ", _errors));
            if (autoPin == fixedPin && _clipboard == groundPin)
                throw new InvalidOperationException("Neither stationary fixture exercised a shorter clipboard pin");
        }

        public void CheckHostFocusFailure(SelectionRay parent)
        {
            _ray = parent;
            bool broadcast = true;
            _last = null;
            _chat.Entered("/sy measure parent", ref broadcast);
            if (broadcast || _server.Waiting != 1) throw new InvalidOperationException("Guest parent was not queued");

            var fault = new InvalidOperationException("Unavailable host focus");
            var host = new MeasureClient(q => null, null, () => _player, () => true, null, null, null, null, null, null);
            new ToolControls(host, () => { throw fault; });
            Exception caught = null;
            ScrapyardSession.UpdateMeasurements(host, _server, ex => caught = ex, ex => _errors.Add(ex.Message));
            host.Unload();
            if (caught != fault || _errors.Count != 0 || _server.Waiting != 0 || _last == null ||
                _client.Pending != ToolPending.None || _client.From == null || _client.Last != null)
                throw new InvalidOperationException("Host focus failure interrupted guest selection");
        }

        private void Toggle(ToolControls tool)
        {
            tool.Sample(default(ToolButtons));
            tool.Sample(new ToolButtons { Right = true, NewRight = true });
            _client.Update();
            _server.Update();
        }

        private void Click(ToolControls tool, SelectionRay ray, bool placement = false)
        {
            _ray = ray;
            tool.Sample(default(ToolButtons));
            tool.Sample(new ToolButtons { Left = !placement, NewLeft = !placement, Right = placement,
                NewRight = placement, Shift = placement });
            // Long enough for the tool to allow the next pick.
            for (int i = 0; i < ToolControls.PickSpacing; i++)
            {
                _client.Update();
                _server.Update();
                if (tool.Failure != MeasureFailure.None) throw new InvalidOperationException(tool.ErrorCaption);
            }
        }

        public void Dispose()
        {
            _view.Unload();
            _client.Unload();
            _server.Unload();
            _selection.Unload();
        }
    }
}
