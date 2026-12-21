using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Hud;
using VRage.Game;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed class GroundHud : IGroundCanvas
    {
        private const float Scale = .65f;
        private static readonly MyStringId Solid = MyStringId.GetOrCompute("SquareSimple");
        private static readonly MyStringId White = MyStringId.GetOrCompute("WhiteDot");
        private Vector3D _right, _up;
        private double _focal;
        public double Near { get; private set; }
        private readonly GroundView _view = new GroundView();
        private readonly HudPanel _panel;
        private IMyCamera _camera;

        internal GroundHud(HudPanel panel) { _panel = panel; }

        internal void Draw(IMyCamera camera, GroundDraft draft, RectangleF alert, RectangleF strip, RectangleF details)
        {
            var frame = camera.WorldMatrix;
            _right = frame.Right;
            _up = frame.Up;
            _focal = camera.ProjectionMatrix.M22 * camera.ViewportSize.Y * .5;
            Near = Math.Min(4, camera.NearPlaneDistance);
            if (!(_focal > 0 && _focal < double.MaxValue)) return;
            _camera = camera;
            try
            {
                _view.Draw(this, draft, camera.ViewportSize, camera.ViewportOffset,
                    camera.Position, frame.Forward, alert, strip, details);
            }
            finally { _camera = null; }
        }

        private readonly LootView _loot = new LootView();

        internal void DrawLoot(IMyCamera camera, LootPreview preview, LootOperation mode, Vector3D[] points,
            RectangleF alert, RectangleF strip, RectangleF details)
        {
            Near = Math.Min(4, camera.NearPlaneDistance);
            _camera = camera;
            try
            {
                _loot.Draw(this, preview, mode, points, camera.ViewportSize, camera.ViewportOffset,
                    camera.Position, camera.WorldMatrix.Forward, alert, strip, details);
            }
            finally { _camera = null; }
        }

        public Vector3D Project(Vector3D world) => _camera.WorldToScreen(ref world);
        public Vector2 Measure(string text) => _panel.Measure(text, Scale);

        public void Label(string text, Vector2 at, Color colour)
        {
            MyScreenSpaceText.DrawPixels("White", text, at + new Vector2(1, 1), Scale, Color.Black);
            MyScreenSpaceText.DrawPixels("White", text, at, Scale, colour);
        }

        public void Edge(GroundEdge edge)
        {
            // WhiteDot respects depth. The faint dashed projection is also
            // visible through blocks and terrain, unlike the continuous line.
            var quad = edge.Ribbon(_right, _up, _focal);
            var centre = (edge.Start + edge.End) * .5;
            var colour = edge.Colour;
            MyTransparentGeometry.AddQuad(White, ref quad, colour.ToVector4(), ref centre);
            int width = edge.DashWidth;
            if (width == 0) return;
            var d = edge.B - edge.A;
            float pixels = d.Length();
            if (pixels < 5) return;
            int count = Math.Min(32, 1 + (int)(pixels / 18));
            int length = Math.Min(8, (int)(pixels / count * .45f));
            float angle = (float)Math.Atan2(d.Y, d.X);
            colour.A = (byte)(edge.Kind == GroundLine.Prediction ? 144 : 100);
            for (int i = 0; i < count; i++)
            {
                var point = edge.A + d * ((i + .5f) / count);
                var rect = new Rectangle((int)Math.Round(point.X - length * .5),
                    (int)Math.Round(point.Y - width * .5), length, width);
                MyScreenSpaceSprite.DrawPixels(Solid, rect, null, colour, angle);
            }
        }

        public void Stroke(Vector2 start, Vector2 end, int width, Color colour)
        {
            var delta = end - start;
            int length = (int)Math.Round(delta.Length());
            if (length <= 0) return;
            float rotation = (float)Math.Atan2(delta.Y, delta.X);
            var origin = (start + end - new Vector2(length, width)) * .5f;
            int x = (int)Math.Round(origin.X), y = (int)Math.Round(origin.Y);
            MyScreenSpaceSprite.DrawPixels(Solid, new Rectangle(x - 1, y - 1, length + 2, width + 2),
                null, Color.Black, rotation);
            MyScreenSpaceSprite.DrawPixels(Solid, new Rectangle(x, y, length, width), null, colour, rotation);
        }
    }
}
