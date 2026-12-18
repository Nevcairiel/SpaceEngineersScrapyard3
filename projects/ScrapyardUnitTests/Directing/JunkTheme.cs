using Scrapyard.Engine.Content.Definitions;
using Scrapyard.UnitTests.Planning;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>A theme whose plans are all rejected, and only after much work.</summary>
    internal static class JunkTheme
    {
        /// <summary>
        /// A hut with 200 carts pinned on its roof, the last required: every cart after the
        /// first overlaps it, so every plan is rejected after 199 spots that take no sample.
        /// </summary>
        internal static ThemeDef Junk(PlanContent content, string id = "Junk", int carts = 200)
        {
            content.Structure("Cart", PlanBuilder.Box(2, 2, 2));
            var slots = new SlotDef[carts];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = PlanContent.Slot("Cart", PlanContent.Pinned(0, 4, 0), required: i == slots.Length - 1);
            ThemeDef theme = content.Theme(id, PlanContent.Slot("Hut"), slots);
            theme.Owner = "SPRT";
            return theme;
        }
    }
}
