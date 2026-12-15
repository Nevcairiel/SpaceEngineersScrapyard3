using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>A complete placement and its pasteable text, or a failure with neither.</summary>
    public sealed class MeasuredPin
    {
        public readonly PinnedPlacement Placement;
        public readonly string Xml;
        public readonly string Note;
        public readonly string Failure;

        internal MeasuredPin(PinnedPlacement placement, string xml, string note)
        {
            Placement = placement;
            Xml = xml;
            Note = note;
        }

        private MeasuredPin(string failure)
        {
            Failure = failure;
        }

        internal static MeasuredPin Fail(string failure)
        {
            return new MeasuredPin(failure);
        }

        /// <summary>Supply the nearest standing ancestor of the parent when known, including the parent itself.</summary>
        public static MeasuredPin Fixed(PiecePose parent, PiecePose child, PiecePose standingAncestor = null)
        {
            MatrixD from, to;
            string error = PiecePose.Recover(parent, "Parent", out from);
            if (error != null) return Fail(error);
            error = PiecePose.Recover(child, "Child", out to);
            if (error != null) return Fail(error);
            if (child.RequiresGround)
                return Fail("This child requires ground placement because it includes or requires a static grid.");

            MatrixD? parentLocal = null;
            if (standingAncestor != null)
            {
                MatrixD standing;
                error = PiecePose.Recover(standingAncestor, "Standing ancestor", out standing);
                if (error != null) return Fail(error);
                parentLocal = parent == standingAncestor ? MatrixD.Identity : PiecePose.Relative(standing, from);
            }
            return PinXml.Fixed(PiecePose.Relative(from, to), parentLocal);
        }

        public static MeasuredPin Ground(PiecePose parent, PiecePose child, GroundMap map)
        {
            if (map == null) return Fail("Ground placement needs a shared ground map and gravity.");
            MatrixD from, to;
            string error = PiecePose.Recover(parent, "Parent", out from);
            if (error != null) return Fail(error);
            error = PiecePose.Recover(child, "Child", out to);
            return error == null ? map.Measure(from, to) : Fail(error);
        }
    }
}
