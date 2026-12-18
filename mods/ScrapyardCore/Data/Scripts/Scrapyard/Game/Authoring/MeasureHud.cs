using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using VRage.Game;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Authoring
{
    internal sealed class MeasureHud : IPreviewCanvas
    {
        private const float Scale = 0.72f;
        private const string Font = "White";
        private readonly MyStringId _line = MyStringId.GetOrCompute("WhiteDot");
        private readonly StringBuilder _text = new StringBuilder();
        private IMyCamera _camera;

        public void Draw(MeasureView view, RectangleF alert, RectangleF strip, RectangleF details)
        {
            var session = MyAPIGateway.Session;
            var camera = session?.Camera;
            if (camera == null || !MyScreenSpaceText.IsFontAvailable(Font) ||
                !MyScreenSpaceSprite.IsMaterialAvailable(_line)) return;
            _camera = camera;
            try
            {
                view.Draw(this, session.Config.HudState, camera.ViewportSize, camera.ViewportOffset,
                    camera.Position, camera.WorldMatrix.Forward, alert, strip, details);
            }
            finally { _camera = null; }
        }

        public Vector3D Project(Vector3D world) => _camera.WorldToScreen(ref world);

        public Vector2 Measure(string text)
        {
            _text.Clear();
            _text.Append(text);
            return MyScreenSpaceText.MeasurePixels(Font, _text, Scale);
        }

        public void Text(bool child, string text, Vector2 position)
        {
            var colour = child ? OverlayColours.Amber : OverlayColours.Cyan;
            MyScreenSpaceText.DrawPixels(Font, text, position + new Vector2(1, 1), Scale, Color.Black);
            MyScreenSpaceText.DrawPixels(Font, text, position, Scale, colour);
        }

        public void Line(bool child, PreviewLine style, Vector3D start, Vector3D end)
        {
            var delta = end - start;
            double length = delta.Length();
            if (length <= 0.001) return;
            var colour = child ? new Vector4(1f, 0.6f, 0.06f, 1f) : new Vector4(0.06f, 0.85f, 1f, 1f);
            float thickness = style == PreviewLine.Bottom ? 0.045f : 0.025f;
            if (style == PreviewLine.Blocks) colour *= 0.4f;
            MyTransparentGeometry.AddLineBillboard(_line, colour, start, (Vector3)(delta / length), (float)length, thickness);
        }
    }
}
