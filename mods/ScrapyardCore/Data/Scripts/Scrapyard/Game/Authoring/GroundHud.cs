using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Hud;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed class GroundHud : IGroundCanvas
    {
        private const float Scale = .65f;
        private static readonly MyStringId Solid = MyStringId.GetOrCompute("SquareSimple");
        private readonly GroundView _view = new GroundView();
        private readonly HudPanel _panel;
        private IMyCamera _camera;

        internal GroundHud(HudPanel panel) { _panel = panel; }

        internal void Draw(IMyCamera camera, GroundDraft draft, RectangleF alert, RectangleF strip, RectangleF details)
        {
            _camera = camera;
            try
            {
                _view.Draw(this, draft, camera.ViewportSize, camera.ViewportOffset,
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
