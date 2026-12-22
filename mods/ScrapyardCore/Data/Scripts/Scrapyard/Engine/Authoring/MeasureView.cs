using System;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public interface IPreviewBinding
    {
        bool Changed { get; }
        bool Verify();
        bool TryWorld(out MatrixD reference);
        void Stop();
    }

    public delegate IPreviewBinding BindPreview(MeasureRole role, out bool changed);

    public enum PreviewLine { Edge, Bottom, Blocks }

    public enum OutlineState { Shown, Hidden, Missing }

    // What the panel says about the outline of each role. Shown needs no line.
    public struct Outlines
    {
        public OutlineState From, Child;
    }

    public interface IPreviewCanvas
    {
        Vector3D Project(Vector3D world);
        Vector2 Measure(string text);
        void Text(bool child, string text, Vector2 position);
        void Line(bool child, PreviewLine style, Vector3D start, Vector3D end);
    }

    // Only Update resolves entities. Draw uses the confirmed shape and the live reference.
    public sealed class MeasureView
    {
        private sealed class Slot
        {
            public MeasureRole Role;
            public PreviewShape Shape;
            public PreviewLabels Labels;
            private IPreviewBinding _binding;
            private long _retry;
            public bool Ready;

            private void Release()
            {
                var old = _binding;
                _binding = null;
                Ready = false;
                old?.Stop();
            }

            public void Clear()
            {
                Role = null;
                Shape = null;
                Labels = null;
                Release();
            }

            public void Update(MeasureClient client, MeasureRole role, long tick, BindPreview bind)
            {
                if (role?.Drawing == null) role = null;
                if (role != Role)
                {
                    Clear();
                    if (role == null) return;
                    Shape = new PreviewShape(role.Drawing);
                    Role = role;
                    _retry = tick;
                }
                if (role == null) return;
                bool changed = false;
                if (_binding != null && !_binding.Verify())
                {
                    changed = _binding.Changed;
                    Release();
                }
                if (!changed && _binding == null && tick >= _retry)
                {
                    _retry = tick + 30;
                    _binding = bind(role, out changed);
                    if (_binding != null && !_binding.Verify())
                    {
                        changed = _binding.Changed;
                        Release();
                    }
                }
                if (!changed) return;
                client.Retire(role);
                Clear();
            }

            public void Prepare()
            {
                MatrixD reference;
                Ready = _binding != null && _binding.TryWorld(out reference) && Shape.Place(reference);
            }
        }

        private readonly Slot _from = new Slot(), _child = new Slot();
        private readonly MeasureClient _client;
        private readonly BindPreview _bind;
        private readonly PreviewLayout _layout = new PreviewLayout();
        private bool _closed;

        public MeasureView(MeasureClient client, BindPreview bind)
        {
            _client = client;
            _bind = bind;
        }

        public bool Active => !_closed && _from.Role != null && _from.Role == _client.From &&
            _from.Role.Drawing != null && _child.Role == _client.Last?.Measured && _client.CanDraw;

        public void Update(long tick)
        {
            if (_closed) return;
            if (!_client.CanDraw)
            {
                if (_from.Role != null || _child.Role != null) Clear();
                return;
            }
            var oldFrom = _from.Role;
            var oldChild = _child.Role;
            _from.Update(_client, _client.From, tick, _bind);
            _child.Update(_client, _client.Last?.Measured, tick, _bind);
            if (_from.Role == null || oldFrom == _from.Role && oldChild == _child.Role && _from.Labels != null) return;
            var names = MeasureText.Names(_from.Role, _child.Role);
            _from.Labels = new PreviewLabels(_from.Role, names[0], names[1], null);
            if (_child.Role != null) _child.Labels = new PreviewLabels(_child.Role, names[2], names[3], _client.Last);
        }

        // Prepares as Draw does, so the panel and the outlines of one frame agree.
        // Until the next Update binds a new role, there is nothing to report.
        public Outlines Outlines()
        {
            bool active = Active;
            if (active)
            {
                _from.Prepare();
                _child.Prepare();
            }
            return new Outlines
            {
                From = State(_client.From, _from, active),
                Child = State(_client.Last?.Measured, _child, active)
            };
        }

        private static OutlineState State(MeasureRole role, Slot slot, bool active) =>
            role != null && role.Drawing == null ? OutlineState.Missing :
            active && role != null && !slot.Ready ? OutlineState.Hidden : OutlineState.Shown;

        public void Draw(IPreviewCanvas canvas, int hud, Vector2 size, Vector2 offset, Vector3D camera, Vector3D forward,
            RectangleF alert = default(RectangleF), RectangleF strip = default(RectangleF), RectangleF details = default(RectangleF))
        {
            if (!Active || canvas == null || hud != 1 && hud != 2 || !camera.IsValid() ||
                !forward.IsValid() || !PiecePose.Unit(forward) || !_layout.Begin(size, offset, alert, strip, details)) return;
            _from.Prepare();
            _child.Prepare();
            bool fromTag = DrawRole(_from, false, canvas);
            bool childTag = _child.Role != null && DrawRole(_child, true, canvas);
            if (fromTag) _layout.DrawTag(canvas, _from.Labels, false, _from.Shape.Centre, camera, forward);
            if (childTag) _layout.DrawTag(canvas, _child.Labels, true, _child.Shape.Centre, camera, forward);
        }

        private bool DrawRole(Slot slot, bool child, IPreviewCanvas canvas)
        {
            if (slot.Ready) slot.Shape.Draw(canvas, child);
            return _layout.DrawDetails(canvas, slot.Labels, child, slot.Ready, _from.Ready);
        }

        private void Clear()
        {
            try { _from.Clear(); }
            finally { _child.Clear(); }
        }

        public void Unload()
        {
            _closed = true;
            Clear();
        }
    }

    // Bits 0, 1, 2 select X, Z, Y respectively. Corners 0..3 lie on the actual bottom.
    internal sealed class PreviewShape
    {
        private readonly MeasureDrawing _drawing;
        private readonly Vector3D[] _local, _world;
        public Vector3D Centre => (_world[0] + _world[7]) * 0.5;

        public PreviewShape(MeasureDrawing drawing)
        {
            _drawing = drawing;
            _local = new Vector3D[drawing.Box == drawing.MeasuredBox ? 8 : 16];
            _world = new Vector3D[_local.Length];
            for (int i = 0; i < _local.Length; i++)
            {
                var box = i < 8 ? drawing.Box : drawing.MeasuredBox;
                _local[i] = new Vector3D((i & 1) == 0 ? box.Min.X : box.Max.X,
                    (i & 4) == 0 ? box.Min.Y : box.Max.Y, (i & 2) == 0 ? box.Min.Z : box.Max.Z);
            }
        }

        public bool Place(MatrixD reference)
        {
            MatrixD world;
            if (!_drawing.Recover(reference, out world)) return false;
            for (int i = 0; i < _local.Length; i++)
            {
                var point = Vector3D.Transform(_local[i], world);
                // Protect float billboard calculations without narrowing the measurement codec.
                if (!point.IsValid() || point.LengthSquared() > 1e24 ||
                    (point - reference.Translation).LengthSquared() > 1e12) return false;
                _world[i] = point;
            }
            return true;
        }

        public void Draw(IPreviewCanvas canvas, bool child)
        {
            for (int i = 0; i < _world.Length; i++)
                for (int bit = 1; bit <= 4; bit *= 2)
                    if ((i & bit) == 0)
                        canvas.Line(child, i >= 8 ? PreviewLine.Blocks :
                            (i | bit) < 4 ? PreviewLine.Bottom : PreviewLine.Edge, _world[i], _world[i | bit]);
            canvas.Line(child, PreviewLine.Bottom, _world[0], _world[3]);
            canvas.Line(child, PreviewLine.Bottom, _world[1], _world[2]);
        }
    }
}
