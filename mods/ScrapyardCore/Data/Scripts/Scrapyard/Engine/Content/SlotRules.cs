using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// The rules a slot must meet as a whole, with its final values: its own or its
    /// profile's. A placement's own rules are checked where it is read.
    /// </summary>
    public static class SlotRules
    {
        internal const int AnchorCount = 1;
        internal const float AnchorChance = 1;

        /// <summary>What is wrong with the slot, or null.</summary>
        public static string Check(SlotDef slot, bool isAnchor)
        {
            var line = slot.Placement as LinePlacement;

            if (isAnchor)
            {
                if (slot.Placement != null && line == null)
                    return "an anchor has no parent, so it takes no placement except a <Line>";
                if (slot.Chance < AnchorChance)
                    return "an anchor is always placed, so it can't have a Chance below 1";
                if (slot.Count.Min < AnchorCount)
                    return "an anchor is always placed, so its Count can't start at 0";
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

        /// <summary>
        /// What a usable slot states that can't have any effect, or null. Nothing is wrong
        /// with such a slot, so this is for a warning.
        /// </summary>
        /// <param name="requiredWritten">Whether the slot itself, not its profile, says Required.</param>
        public static string WithoutEffect(SlotDef slot, bool isAnchor, bool requiredWritten)
        {
            if (isAnchor)
                return requiredWritten ? "Required has no effect on an anchor: a theme is never placed without its anchor" : null;

            if (slot.Count.Max < 1)
                return "its Count is 0, so this slot never places anything";
            if (slot.Chance <= 0)
                return "its Chance is 0, so this slot never places anything";
            return null;
        }
    }
}
