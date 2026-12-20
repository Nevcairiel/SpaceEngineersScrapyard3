using Scrapyard.Engine.Hud;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public enum GroundLine { Bottom, Frame, Prediction, Guide }

    // One visible interval after the near plane, viewport and HUD cuts.
    public struct GroundEdge
    {
        public GroundLine Kind;
        public Vector3D Start, End;
        public Vector2 A, B;
        public double StartDepth, EndDepth;
        public int Width => Kind == GroundLine.Prediction ? 3 : Kind == GroundLine.Guide ? 1 : 2;
        public int DashWidth => Kind == GroundLine.Guide ? 0 : 2;
        public Color Colour => Kind == GroundLine.Prediction ? OverlayColours.Amber :
            Kind == GroundLine.Guide ? OverlayColours.Cyan : MeterColours.Ruler;

        // Taper a single camera-facing quad to keep the projected width
        // constant. Its centreline remains at the measured world positions.
        public MyQuadD Ribbon(Vector3D right, Vector3D up, double focalPixels)
        {
            var delta = B - A;
            var normal = -(right * delta.Y + up * delta.X) * (Width * .5 / (delta.Length() * focalPixels));
            return new MyQuadD
            {
                Point0 = Start - normal * StartDepth, Point1 = End - normal * EndDepth,
                Point2 = End + normal * EndDepth, Point3 = Start + normal * StartDepth
            };
        }
    }
}
