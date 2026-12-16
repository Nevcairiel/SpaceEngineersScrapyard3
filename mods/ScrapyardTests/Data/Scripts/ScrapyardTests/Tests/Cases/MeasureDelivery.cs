using System;
using System.Collections.Generic;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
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
            _selection = new SelectionService(new SelectionWorld(access, planets), ScrapyardSession.Content, table);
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
                    (xml != null ? _clipboard == xml : _client.From.Cell == null && _clipboard.StartsWith("<Pinned>"));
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

        public void Dispose()
        {
            _view.Unload();
            _client.Unload();
            _server.Unload();
            _selection.Unload();
        }
    }
}
