using System;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public sealed partial class PlanJob
    {
        // Whether a piece with this footprint and spacing has the room it needs from every
        // placed piece: no overlap, and a gap of the larger of the two spacings. Null when
        // it has, else what is in the way.
        private string Crowded(MapRect footprint, float spacing)
        {
            foreach (PlannedPiece placed in _plan.Pieces)
            {
                double gap = Math.Max(spacing, placed.Spacing);
                if (MapRect.KeepsGap(footprint, placed.Footprint, gap))
                    continue;

                return MapRect.Overlap(footprint, placed.Footprint)
                    ? "it overlaps " + placed.Structure.Id
                    : "it is " + Text(MapRect.Gap(footprint, placed.Footprint)) + " m from " + placed.Structure.Id + ", closer than the spacing of " + Text(gap) + " m";
            }

            return null;
        }
    }
}
