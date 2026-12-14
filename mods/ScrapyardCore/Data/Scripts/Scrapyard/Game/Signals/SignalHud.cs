using System;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Signals;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Signals
{
    /// <summary>Immediate-mode graphics on the local client. The game composites menus above this layer.</summary>
    public sealed class SignalHud
    {
        private const string Font = "White";
        private readonly MyStringId _dot = MyStringId.GetOrCompute("WhiteDot");
        private readonly MyStringId _line = MyStringId.GetOrCompute("SquareSimple");
        private readonly SignalView _view = new SignalView();
        private readonly StringBuilder _measure = new StringBuilder();
        private readonly Func<Vector3D, Vector3D> _project;
        private readonly Action<SignalGlyph> _draw;
        private IMyCamera _camera;
        private Vector2 _offset, _size;
        private bool _ready;

        public SignalHud()
        {
            _project = Project;
            _draw = DrawMarker;
        }

        public void Draw(long tick, SignalClient client)
        {
            if (client == null || client.Enabled != true)
                return;
            if (client.Markers == null || client.Markers.Length == 0)
            {
                _view.Draw(tick, 0, null, client.Display, null, _project, _draw, client.Revision);
                return;
            }

            var session = MyAPIGateway.Session;
            var camera = session.Camera;
            var player = session.LocalHumanPlayer;
            Vector3D body;
            if (camera == null || player == null || !GamePlayers.TryPosition(player, out body))
                return;
            if (!_ready)
            {
                _ready = MyScreenSpaceSprite.IsMaterialAvailable(_dot) && MyScreenSpaceSprite.IsMaterialAvailable(_line)
                    && MyScreenSpaceText.IsFontAvailable(Font);
                if (!_ready)
                    return;
            }

            MatrixD world = camera.WorldMatrix;
            _size = camera.ViewportSize;
            _offset = camera.ViewportOffset;
            var frame = new SignalFrame
            {
                Body = body, Camera = camera.Position, Forward = world.Forward, Right = world.Right,
                Up = world.Up, Size = _size, Offset = _offset
            };
            _camera = camera;
            try
            {
                _view.Draw(tick, session.Config.HudState, frame, client.Display, client.Markers, _project, _draw, client.Revision);
            }
            finally
            {
                _camera = null;
            }
        }

        private Vector3D Project(Vector3D centre)
        {
            return _camera.WorldToScreen(ref centre);
        }

        private void DrawMarker(SignalGlyph glyph)
        {
            var colour = new Color(glyph.Colour >> 16, (glyph.Colour >> 8) & 255, glyph.Colour & 255);
            if (glyph.Angle.HasValue)
            {
                float angle = glyph.Angle.Value;
                int dx = (int)Math.Round(-4 * Math.Sin(angle));
                int dy = (int)Math.Round(4 * Math.Cos(angle));
                // Two slim bars meet at the outward tip of the chevron.
                Bar(glyph.X - dx, glyph.Y - dy, angle + (float)(Math.PI / 4), colour);
                Bar(glyph.X + dx, glyph.Y + dy, angle - (float)(Math.PI / 4), colour);
            }
            else
                MyScreenSpaceSprite.DrawPixels(_dot, new Rectangle(glyph.X - 8, glyph.Y - 8, 16, 16), null, colour);

            if (glyph.Label != null)
            {
                Color name = colour;
                name.A = (byte)Math.Round(255 * glyph.NameOpacity);
                if (name.A != 0)
                    Text(glyph.Label, new Vector2(glyph.X, glyph.Y - 12), 0.7f, name,
                        MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM);
            }

            Vector2 distanceAt = new Vector2(glyph.X, glyph.Y + 12);
            if (glyph.Angle.HasValue || glyph.X < _offset.X + 100 || glyph.X > _offset.X + _size.X - 100
                || glyph.Y > _offset.Y + _size.Y - 80)
            {
                _measure.Clear();
                _measure.Append(glyph.Distance);
                Vector2 textSize = MyScreenSpaceText.MeasurePixels(Font, _measure, glyph.DistanceScale);
                distanceAt = glyph.DistancePosition(_offset, _size, textSize);
            }
            Text(glyph.Distance, distanceAt, glyph.DistanceScale, colour, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP);
        }

        private void Bar(int x, int y, float rotation, Color colour)
        {
            MyScreenSpaceSprite.DrawPixels(_line, new Rectangle(x - 7, y - 2, 14, 4), null, colour, rotation);
        }

        private static void Text(string text, Vector2 position, float scale, Color colour, MyGuiDrawAlignEnum align)
        {
            MyScreenSpaceText.DrawPixels(Font, text, position + new Vector2(1, 1), scale, new Color(0, 0, 0, colour.A), align);
            MyScreenSpaceText.DrawPixels(Font, text, position, scale, colour, align);
        }
    }
}
