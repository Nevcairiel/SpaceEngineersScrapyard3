using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Planning
{
    /// <summary>Rolls what a cluster of a theme consists of, or a cluster of one structure.</summary>
    /// <remarks>
    /// The order of draws is fixed, since a recorded seed must keep its meaning: the plan
    /// seed, the loot seed, then slot by slot. A slot whose conditions fail draws nothing.
    /// Any other draws one number for its chance, also at a chance of 1; if it is used, its
    /// count, and then piece by piece the pool pick, the pose, the yaw and straight after
    /// it that piece's own slots. A pose is drawn only for a structure with two or more, in a
    /// slot that allows them, and a yaw only in a slot with two or more. A structure rolled alone draws the two seeds, its pose under the same rule,
    /// and then its own slots, one after the other.
    /// </remarks>
    public static class ClusterRoll
    {
        /// <summary>
        /// Null when the theme's or its anchor slot's conditions don't hold on the planet, or
        /// the anchor has nothing to give there.
        /// </summary>
        public static RolledCluster Roll(ContentRegistry registry, ThemeDef theme, PlanetInfo planet, int seed)
        {
            if (!Conditions.Hold(theme.Conditions, planet))
                return null;

            var random = new Random(Seeds.Mix(seed));
            var rolled = new RolledCluster { Theme = theme, Seed = seed };
            rolled.PlanSeed = random.Next();
            rolled.LootSeed = random.Next();

            rolled.Anchor = RollSlot(registry, theme.Anchor, planet, random, true);
            if (rolled.Anchor == null)
                return null;

            foreach (SlotDef slot in theme.Slots)
            {
                RolledSlot used = RollSlot(registry, slot, planet, random, false);
                if (used != null)
                    rolled.Slots.Add(used);
            }

            rolled.RadiusBound = Planning.RadiusBound.Of(rolled);
            return rolled;
        }

        /// <summary>
        /// A cluster of one structure as its anchor, with what the structure's own slots
        /// bring, and no theme. The plan seed and the loot seed are the ones
        /// <see cref="Roll"/> draws from the same seed.
        /// </summary>
        public static RolledCluster RollStructure(ContentRegistry registry, StructureDef structure, PlanetInfo planet, int seed)
        {
            var random = new Random(Seeds.Mix(seed));
            var rolled = new RolledCluster { Seed = seed };
            rolled.PlanSeed = random.Next();
            rolled.LootSeed = random.Next();

            // The slot a theme would name it in as its anchor: no placement, no conditions.
            var slot = new SlotDef { Mod = structure.Mod, File = structure.File, Ref = structure.Key };
            rolled.Anchor = new RolledSlot { Slot = slot };
            rolled.Anchor.Pieces.Add(Piece(registry, structure, slot, planet, random));
            rolled.RadiusBound = Planning.RadiusBound.Of(rolled);
            return rolled;
        }

        // A piece of the structure for the slot, in one of its poses if the slot takes them and at
        // one of the slot's yaws, with its own slots rolled one after the other.
        private static RolledPiece Piece(ContentRegistry registry, StructureDef structure, SlotDef slot, PlanetInfo planet, Random random)
        {
            var piece = new RolledPiece { Structure = slot.Poses ? Pose(structure, random) : structure };
            List<float> yaws = (slot.Placement as ScatterPlacement)?.Yaws ?? (slot.Placement as PinnedPlacement)?.Yaws;
            if (yaws != null)
                piece.Yaw = yaws[random.Next(yaws.Count)];

            foreach (SlotDef own in structure.Slots)
            {
                RolledSlot used = RollSlot(registry, own, planet, random, false);
                if (used != null)
                    piece.Slots.Add(used);
            }

            return piece;
        }

        // The definition of the pose the piece lies in. With one pose there is nothing to draw.
        private static StructureDef Pose(StructureDef structure, Random random)
        {
            List<PoseDef> poses = structure.Poses;
            if (poses.Count == 0)
                return structure;

            return poses[poses.Count == 1 ? 0 : Weights.Draw(poses.ConvertAll(pose => (double)pose.Weight), random)].Structure;
        }

        // Null: the slot is not used.
        private static RolledSlot RollSlot(ContentRegistry registry, SlotDef slot, PlanetInfo planet, Random random, bool anchor)
        {
            if (!Conditions.Hold(slot.Conditions, planet))
                return null;
            if (!(random.NextDouble() < slot.Chance))
                return null;

            int count = slot.Count.Roll(random);
            bool line = slot.Placement is LinePlacement;
            var rolled = new RolledSlot { Slot = slot };
            for (int i = 0; i < count; i++)
            {
                // The anchor and a line's first piece are needed: "nothing" is not drawn for them.
                bool needed = i == 0 && (anchor || line);
                StructureDef structure = PoolPick.From(registry, slot.Ref, planet, random, needed);
                if (structure == null)
                {
                    if (needed)
                        return null;
                    if (line)
                        rolled.Pieces.Add(new RolledPiece());
                    continue;
                }

                rolled.Pieces.Add(Piece(registry, structure, slot, planet, random));
            }

            return rolled.Pieces.Count > 0 ? rolled : null;
        }
    }
}
