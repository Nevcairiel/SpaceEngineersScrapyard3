using System;
using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        /// <summary>How close to the gap rolled the search for a scattered piece's spot ends, in metres.</summary>
        private const double SearchEnd = 0.01;

        // One scattered piece: up to ScatterTries spots around its parent, at each of which
        // its own slots must find their places too, as far as they are required. It is in
        // the plan afterwards with what goes with it, or _reason says what was wrong at the
        // last spot. What a failed spot drew stays drawn.
        //
        // A try draws, in this order: where on the parent's middle line the ray starts, the
        // ray's direction, the gap, and the heading if it is random.
        //
        // A line's first piece is found the same way around its parent, but its own slots
        // wait until the line stands: the first spot at which it stands is its place.
        private IEnumerator<int> Scatter(int parentIndex, SlotDef slot, RolledPiece rolled, FloatRange distance, float? yaw, bool faceParent, bool startsLine)
        {
            StructureDef structure = rolled.Structure;
            PlannedPiece parent = _plan.Pieces[parentIndex];

            // The gap is rolled from what the spacing towards the parent leaves of the distance.
            // A spacing is a single-precision number and a distance is not: 5.3 and 5.3 differ
            // by less than the gap may fall short anyway.
            double spacing = Math.Max(slot.Spacing, parent.Spacing);
            if (spacing > distance.Max + MapRect.Tolerance)
            {
                _reason = "the spacing of " + Text(spacing) + " m to its parent is over its largest Distance of " + Text(distance.Max) + " m";
                yield break;
            }

            var gaps = new FloatRange(Math.Min(Math.Max(distance.Min, spacing), distance.Max), distance.Max);
            MapRect around = parent.Footprint;
            bool wide = around.Half.X >= around.Half.Y;
            Vector2D along = Headings.Turn(wide ? new Vector2D(1, 0) : new Vector2D(0, 1), around.Heading);
            double middle = 2 * Math.Abs(around.Half.X - around.Half.Y);

            for (int i = 0; i < ScatterTries; i++)
            {
                Vector2D start = around.Centre + along * ((_random.NextDouble() - 0.5) * middle);
                double direction = 2 * Math.PI * _random.NextDouble();
                double gap = gaps.Roll(_random);
                double heading;
                if (faceParent)
                    heading = direction + Math.PI + (yaw != null ? Headings.FromDegrees(yaw.Value) : 0);
                else if (yaw != null)
                    heading = parent.Heading + Headings.FromDegrees(yaw.Value);
                else
                    heading = 2 * Math.PI * _random.NextDouble();

                // Out along the ray, to where the gap to the parent is the one rolled.
                Vector2D ray = Headings.Direction(direction);
                double near = 0;
                double far = 2 * (around.Half.X + around.Half.Y) + gap + PieceStand.FootprintAt(structure, Vector2D.Zero, heading).Reach(Vector2D.Zero);
                while (far - near > SearchEnd)
                {
                    double between = (near + far) / 2;
                    if (MapRect.Gap(around, PieceStand.FootprintAt(structure, start + ray * between, heading)) > gap)
                        far = between;
                    else
                        near = between;
                }

                Vector2D spot = start + ray * far;
                MapRect level = PieceStand.FootprintAt(structure, spot, heading);
                double found = MapRect.Gap(around, level);
                if (!(found >= gap && found <= gap + RadiusBound.ScatterSlack))
                    _reason = "no spot " + Text(gap) + " m from its parent on the way drawn";
                else
                    _reason = Crowded(level, slot.Spacing);

                if (_reason == null)
                {
                    Standing standing = Stand(structure, spot, heading, false);
                    _reason = standing.Failure;

                    // A piece without a static grid lies on the slope and covers other ground than when level.
                    if (_reason == null && !structure.Piece.HasStatic)
                        _reason = Crowded(standing.Footprint, slot.Spacing);

                    if (_reason == null)
                    {
                        int dropped = _plan.Dropped.Count;
                        int index = Add(structure, slot, startsLine ? PieceKind.LineFirst : PieceKind.Scatter, parentIndex, spot, heading, standing);
                        if (startsLine)
                            _plan.Pieces[index].Line = index;
                        yield return Spent();
                        if (startsLine)
                            yield break;

                        IEnumerator<int> own = PlaceSlots(index, rolled.Slots, false);
                        while (own.MoveNext())
                            yield return own.Current;

                        if (_blocked == null)
                            yield break;

                        TakeBack(index, dropped);
                        _reason = _blocked;
                        _blocked = null;
                        continue;
                    }
                }

                yield return Spent();
            }
        }

        private static string Text(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
