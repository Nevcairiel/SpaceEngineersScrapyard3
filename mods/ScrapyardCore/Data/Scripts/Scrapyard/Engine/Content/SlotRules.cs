using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// The rules a slot must meet as a whole, with its final values: its own or its
    /// profile's. A placement's own rules are checked where it is read.
    /// </summary>
    public static class SlotRules
    {
        /// <summary>What is wrong with the slot, or null.</summary>
        public static string Check(SlotDef slot, bool isAnchor)
        {
            var line = slot.Placement as LinePlacement;

            if (isAnchor)
            {
                if (slot.Placement != null && line == null)
                    return "an anchor has no parent, so it takes no placement except a <Line>";
                if (slot.Chance < 1)
                    return "an anchor is always placed, so it can't have a Chance below 1";
                if (line == null && slot.Count.Max > 1)
                    return "an anchor is one piece; a Count above 1 needs a <Line>";
                if (line != null && (line.Distance != null || line.Offset != null))
                    return "an anchor's line starts at the site, so it takes no Distance and no <Offset>";
                if (line != null && (line.Yaw != null || line.FaceParent))
                    return "an anchor has no parent, so its heading is always random: no Yaw and no FaceParent";
                return null;
            }

            if (slot.Placement == null)
                return "needs a placement: <Scatter>, <Pinned> or <Line>, its own or its profile's";
            if (slot.Placement is PinnedPlacement && slot.Count.Max > 1)
                return "a Count above 1 on a pinned slot would put every piece on the same spot";
            if (line != null && line.Distance == null && line.Offset == null)
                return "a line needs a Distance (a ring around the parent) or an <Offset> for its first piece";
            return null;
        }
    }
}
