using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>A structure with its place in the rows, both counted from 1.</summary>
    public sealed class RowPiece
    {
        public StructureDef Structure;

        /// <summary>Its number among the structures the layout was given, from 0.</summary>
        public int Index;

        public int Row, Number;

        /// <summary>Where its pivot is on the map, X along the row.</summary>
        public Vector2D Spot;
    }

    /// <summary>
    /// Stands structures side by side in rows, one spot tried at a time. Each file they are
    /// defined in starts a row, and goes on in the next when one is full. All look along the
    /// map's back, +Y, with their fronts in line, and each row is behind the one before it. So
    /// who stands before a row and looks at it counts from left to right.
    /// </summary>
    /// <remarks>
    /// A structure that can't stand at its spot moves along the row. One that finds none in
    /// the rest of it starts the next row, and is missing when that has none either.
    /// </remarks>
    public sealed class RowLayout
    {
        // In metres.
        private const double Longest = 400, Between = 15, BetweenRows = 30, Move = 5;

        private readonly IList<StructureDef> _structures;
        private readonly Func<int, Vector2D, string> _stand;

        // The structure that is next, and where its left side would be. The row it would be in,
        // with its front and how deep it is so far.
        private int _index;
        private double _left, _front, _depth;
        private int _row = 1, _number;

        /// <param name="stand">Given the number of a structure and a spot: null when it can stand there, else why not.</param>
        public RowLayout(IList<StructureDef> structures, Func<int, Vector2D, string> stand)
        {
            _structures = structures;
            _stand = stand;
            Placed = new List<RowPiece>();
            Missing = new List<KeyValuePair<StructureDef, string>>();
        }

        public List<RowPiece> Placed { get; private set; }

        /// <summary>Those that stand nowhere, each with what was wrong at the last spot.</summary>
        public List<KeyValuePair<StructureDef, string>> Missing { get; private set; }

        /// <summary>How many rows have a piece.</summary>
        public int Rows
        {
            get { return Placed.Count == 0 ? 0 : Placed[Placed.Count - 1].Row; }
        }

        /// <summary>Tries the next spot. False when nothing is left to try.</summary>
        public bool Step()
        {
            if (_index >= _structures.Count)
                return false;

            StructureDef structure = _structures[_index];
            BoundingBox box = structure.Piece.Box;
            double width = box.Max.X - box.Min.X;
            if (_number > 0 && (structure.File != Placed[Placed.Count - 1].Structure.File || _left + width > Longest))
                NextRow();

            // It looks the other way than the map does, so its right is the map's left.
            var spot = new Vector2D(_left + box.Max.X, _front + box.Min.Z);
            string wrong = _stand(_index, spot);
            if (wrong == null)
            {
                _number++;
                Placed.Add(new RowPiece { Structure = structure, Index = _index, Row = _row, Number = _number, Spot = spot });
                _left += width + Between;
                _depth = Math.Max(_depth, box.Max.Z - box.Min.Z);
                _index++;
                return true;
            }

            _left += Move;
            if (_number == 0 && _left + width > Longest)
            {
                Missing.Add(new KeyValuePair<StructureDef, string>(structure, wrong));
                _left = 0;
                _index++;
            }

            return true;
        }

        private void NextRow()
        {
            _front -= _depth + BetweenRows;
            _left = 0;
            _depth = 0;
            _number = 0;
            _row++;
        }
    }
}
