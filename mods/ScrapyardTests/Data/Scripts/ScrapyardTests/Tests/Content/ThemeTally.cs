using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>What one slot gave over many clusters of a theme. Gaps in a line are not counted.</summary>
    public sealed class SlotTally
    {
        /// <summary>Such as "slot 3 Sheds", or "anchor Pylons" for an anchor that is a line.</summary>
        public string Name;

        /// <summary>The pieces of the clusters that were only rolled.</summary>
        public int Rolled;

        /// <summary>The pieces of the clusters that found a site: those with a place, and those without.</summary>
        public int Stood, Dropped;
    }

    /// <summary>Counts for one theme what its slots roll, and what of it finds room.</summary>
    /// <remarks>
    /// The slots of the theme's structures are counted under the theme. Those with the same
    /// number in their structure and the same ref are one: a dozen pieces of a railway name
    /// the same track. The first piece of an anchor is not counted, as the site is one where
    /// it stands. The others of an anchor that is a line are.
    /// </remarks>
    public sealed class ThemeTally
    {
        private readonly Dictionary<SlotDef, SlotTally> _bySlot = new Dictionary<SlotDef, SlotTally>();

        public ThemeTally(ThemeDef theme)
        {
            Theme = theme;
            Slots = new List<SlotTally>();
            if (theme.Anchor.Placement is LinePlacement)
                _bySlot.Add(theme.Anchor, Tally(NameOf(theme, theme.Anchor, null)));
            foreach (SlotDef slot in theme.Slots)
                _bySlot.Add(slot, Tally(NameOf(theme, slot, null)));
        }

        public ThemeDef Theme { get; private set; }

        /// <summary>The anchor's line and the theme's own slots, also those never used, then those of the structures.</summary>
        public List<SlotTally> Slots { get; private set; }

        /// <summary>The clusters that were only rolled.</summary>
        public int Rolls { get; private set; }

        /// <summary>The jobs that found a site, and those that did not.</summary>
        public int Sites { get; private set; }
        public int Missed { get; private set; }

        /// <summary>The candidate sites that the jobs with a site looked at, all together.</summary>
        public long Candidates { get; set; }

        /// <summary>What a slot is called in the files: see <see cref="SlotTally.Name"/>.</summary>
        /// <param name="owner">The structure the slot belongs to. Not asked for the theme's own.</param>
        public static string NameOf(ThemeDef theme, SlotDef slot, StructureDef owner)
        {
            string shown = ContentIds.IsGenerated(slot.Ref) ? "entries" : ContentIds.Shown(slot.Ref, theme.Mod);
            if (slot == theme.Anchor)
                return "anchor " + shown;
            int index = theme.Slots.IndexOf(slot);
            return "slot " + ((index < 0 ? owner.Slots.IndexOf(slot) : index) + 1) + " " + shown;
        }

        /// <summary>A cluster that was rolled and not placed.</summary>
        public void Rolled(RolledCluster rolled)
        {
            Rolls++;
            if (rolled.Theme.Anchor.Placement is LinePlacement)
                _bySlot[rolled.Theme.Anchor].Rolled += Pieces(rolled.Anchor) - 1;
            RolledUnder(rolled.Anchor);
            RolledIn(rolled.Slots, null);
        }

        /// <summary>A cluster that a job found a site for.</summary>
        public void Planned(ClusterPlan plan)
        {
            Sites++;
            for (int i = 1; i < plan.Pieces.Count; i++)
                Of(plan.Pieces[i].Slot, plan.Pieces[plan.Pieces[i].Parent].Structure).Stood++;
            foreach (DroppedPiece dropped in plan.Dropped)
                Of(dropped.Slot, plan.Pieces[dropped.Parent].Structure).Dropped++;
        }

        /// <summary>A job that found none.</summary>
        public void NoSite()
        {
            Missed++;
        }

        private static int Pieces(RolledSlot slot)
        {
            int pieces = 0;
            foreach (RolledPiece piece in slot.Pieces)
            {
                if (piece.Structure != null)
                    pieces++;
            }

            return pieces;
        }

        private void RolledIn(List<RolledSlot> slots, StructureDef owner)
        {
            foreach (RolledSlot slot in slots)
            {
                Of(slot.Slot, owner).Rolled += Pieces(slot);
                RolledUnder(slot);
            }
        }

        private void RolledUnder(RolledSlot slot)
        {
            foreach (RolledPiece piece in slot.Pieces)
                RolledIn(piece.Slots, piece.Structure);
        }

        // The tally of a slot: the theme's own, or one of the structure that owns it.
        private SlotTally Of(SlotDef slot, StructureDef owner)
        {
            SlotTally tally;
            if (_bySlot.TryGetValue(slot, out tally))
                return tally;

            string name = NameOf(Theme, slot, owner);
            tally = Slots.Find(other => other.Name == name) ?? Tally(name);
            _bySlot.Add(slot, tally);
            return tally;
        }

        private SlotTally Tally(string name)
        {
            var tally = new SlotTally { Name = name };
            Slots.Add(tally);
            return tally;
        }
    }
}
