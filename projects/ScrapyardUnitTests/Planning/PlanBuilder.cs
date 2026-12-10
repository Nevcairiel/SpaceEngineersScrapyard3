using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>
    /// Structures for planner tests, with a measure set by hand instead of a prefab. A piece
    /// is a box standing on its pivot: the pivot is the middle of its bottom unless moved.
    /// It is fully dynamic unless made static, and its terrain limits are wide unless set:
    /// a test never rests on the built-in values.
    /// </summary>
    public sealed class PlanBuilder
    {
        private readonly StructureDef _structure;
        private readonly PieceMeasure _piece = new PieceMeasure();

        private PlanBuilder(string name, float width, float height, float length)
        {
            _piece.Box = new BoundingBox(new Vector3(-width / 2, 0, -length / 2), new Vector3(width / 2, height, length / 2));
            _piece.MeasuredBox = _piece.Box;
            _piece.Blocks = 1;
            _piece.Grids.Add(new GridMeasure { Large = true, Blocks = 1, BlocksInFile = 1, ToPiece = MatrixD.Identity, Box = _piece.Box, LocalBox = _piece.Box });
            _structure = new StructureDef { Prefab = name, MaxSlope = 90, MaxHeightVariation = 1000, Piece = _piece };
        }

        /// <summary>A piece this wide (x), high (y) and long (z).</summary>
        public static PlanBuilder Box(float width, float height, float length, string name = "Piece")
        {
            return new PlanBuilder(name, width, height, length);
        }

        public PlanBuilder Static()
        {
            _piece.HasStatic = true;
            _piece.Grids[0].Static = true;
            return this;
        }

        public PlanBuilder GroundOffset(float offset)
        {
            _structure.GroundOffset = offset;
            return this;
        }

        public PlanBuilder Limits(float maxSlope, float maxHeightVariation)
        {
            _structure.MaxSlope = maxSlope;
            _structure.MaxHeightVariation = maxHeightVariation;
            return this;
        }

        /// <summary>Adds a small grid with this box in the piece frame, its lowest point this far above the pivot.</summary>
        public PlanBuilder SmallGrid(BoundingBox box, float lowest)
        {
            box.Min.Y = lowest;
            _piece.Grids.Add(new GridMeasure { Large = false, Blocks = 1, BlocksInFile = 1, Parent = 0, ToPiece = MatrixD.Identity, Box = box, LocalBox = box, Lowest = lowest });
            _piece.Blocks++;
            return this;
        }

        /// <summary>Moves the pivot to this x and z, counted from the middle of the box.</summary>
        public PlanBuilder PivotAt(float x, float z)
        {
            var shift = new Vector3(x, 0, z);
            _piece.Box = new BoundingBox(_piece.Box.Min - shift, _piece.Box.Max - shift);
            _piece.MeasuredBox = _piece.Box;
            _piece.Grids[0].Box = _piece.Box;
            return this;
        }

        public StructureDef Build()
        {
            return _structure;
        }
    }
}
