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
            double spacing = Math.Max(slot.Spacing, parent.Slot.Spacing);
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
                double direction = AnyHeading();
                double gap = gaps.Roll(_random);
                double heading = HeadingBy(faceParent, yaw, direction + Math.PI, parent.Heading);

                // Out along the ray, to where the gap to the parent is the one rolled.
                Vector2D ray = Headings.Direction(direction);
                MapRect own = PieceStand.FootprintAt(structure, Vector2D.Zero, heading);
                double near = 0;
                double far = 2 * (around.Half.X + around.Half.Y) + gap + own.Reach(Vector2D.Zero);
                while (far - near > SearchEnd)
                {
                    // Far enough out, two doubles lie further apart than SearchEnd (0.125 m
                    // at 10^15 m), and the middle comes out as one of the two ends: the
                    // search is as narrow as it can be.
                    double between = (near + far) / 2;
                    if (between <= near || between >= far)
                        break;
                    if (MapRect.Gap(around, own.Moved(start + ray * between)) > gap)
                        far = between;
                    else
                        near = between;
                }

                Vector2D spot = start + ray * far;
                MapRect level = own.Moved(spot);
                double found = MapRect.Gap(around, level);
                var standing = default(Standing);
                if (!(found >= gap && found <= gap + RadiusBound.ScatterSlack))
                    _reason = "no spot " + Text(gap) + " m from its parent on the way drawn";
                else
                    standing = StandClear(structure, spot, heading, level, Room.Scattered(slot.Spacing));

                if (_reason == null)
                {
                    int dropped = _plan.Dropped.Count;
                    int index = Add(structure, slot, startsLine ? PieceKind.LineFirst : PieceKind.Scatter, parentIndex, spot, heading, standing);
                    _plan.Pieces[index].Yaw = rolled.Yaw;
                    if (startsLine)
                        _plan.Pieces[index].Line = index;
                    yield return Spent();
                    if (startsLine)
                        yield break;

                    IEnumerator<int> slots = PlaceSlots(index, rolled.Slots, false);
                    while (slots.MoveNext())
                        yield return slots.Current;

                    if (_blocked == null)
                        yield break;

                    TakeBack(index, dropped);
                    _reason = _blocked;
                    _blocked = null;
                    continue;
                }

                yield return Spent();
            }
        }

        // To the millimetre, which is the tolerance of every gap: a distance that is too
        // short never reads like the one it is held against.
        private static string Text(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
