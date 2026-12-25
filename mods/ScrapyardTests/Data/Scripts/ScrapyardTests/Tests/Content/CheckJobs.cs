using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>One spawn of a structure under check, with what stands in its slots.</summary>
    public sealed class CheckJob
    {
        /// <summary>In the pose it is checked in: see <see cref="CheckJobs.Forms"/>.</summary>
        public StructureDef Structure;

        /// <summary>The number of the pinned slot it is made for among the structure's own, -1 when it is for none.</summary>
        public int Slot;

        /// <summary>What it has in that slot, else null.</summary>
        public StructureDef Candidate;

        /// <summary>Wants the steepest of the places that take it, not the first.</summary>
        public bool Steepest;

        /// <summary>The number of the place it tries first.</summary>
        public int FirstPlace;

        public RolledCluster Rolled;
    }

    /// <summary>Works out which spawns show everything a structure can be spawned with.</summary>
    /// <remarks>
    /// Nothing is drawn. From a seed a hangar would get one vehicle of many, and every hangar
    /// with the same slot the same one. Conditions are not asked either: what stands on
    /// another planet only is checked on this one.
    /// </remarks>
    public static class CheckJobs
    {
        /// <summary>
        /// One job for every pair of a pinned slot and a structure it can give, or one alone
        /// for a structure without such a pair. What a slot gives in several poses, or at several
        /// yaws, has a job for each of them. The other slots get their first structure at their
        /// first yaw. A structure without a static grid gets one more, on steep ground, with the
        /// first structure in every slot.
        /// </summary>
        /// <param name="structure">In the pose that is checked.</param>
        public static List<CheckJob> For(ContentRegistry registry, StructureDef structure, PlanetInfo planet)
        {
            var jobs = new List<CheckJob>();
            for (int i = 0; i < structure.Slots.Count; i++)
            {
                SlotDef slot = structure.Slots[i];
                var pinned = slot.Placement as PinnedPlacement;
                if (pinned == null)
                    continue;

                foreach (StructureDef candidate in Candidates(registry, slot))
                {
                    for (int yaw = 0; yaw < (pinned.Yaws == null ? 1 : pinned.Yaws.Count); yaw++)
                        jobs.Add(Job(registry, structure, planet, i, candidate, yaw, false));
                }
            }

            if (jobs.Count == 0)
                jobs.Add(Job(registry, structure, planet, -1, null, 0, false));
            if (!structure.Piece.HasStatic)
                jobs.Add(Job(registry, structure, planet, -1, null, 0, true));

            return jobs;
        }

        /// <summary>
        /// One job for each structure. The slots take their candidates by turns, so that the
        /// buildings that share a pool show different vehicles.
        /// </summary>
        public static List<CheckJob> ForRows(ContentRegistry registry, IEnumerable<StructureDef> structures, PlanetInfo planet)
        {
            var jobs = new List<CheckJob>();
            int turn = 0;
            foreach (StructureDef structure in structures)
            {
                CheckJob job = Job(registry, structure, planet, -1, null, 0, false);
                foreach (RolledSlot slot in job.Rolled.Anchor.Pieces[0].Slots)
                {
                    List<StructureDef> all = Candidates(registry, slot.Slot);
                    slot.Pieces[0] = Piece(registry, slot.Slot, all[turn++ % all.Count], 0);
                }

                job.Rolled.RadiusBound = RadiusBound.Of(job.Rolled);
                jobs.Add(job);
            }

            return jobs;
        }

        /// <summary>
        /// The definitions a structure can stand as, each once: itself when it has no poses or
        /// they aren't taken, else those of its poses in the order they are written.
        /// </summary>
        /// <param name="poses">Whether where it stands takes its poses: see <see cref="SlotDef.Poses"/>.</param>
        public static List<StructureDef> Forms(StructureDef structure, bool poses)
        {
            var forms = new List<StructureDef>();
            if (!poses || structure.Poses.Count == 0)
            {
                forms.Add(structure);
                return forms;
            }

            foreach (PoseDef pose in structure.Poses)
            {
                if (!forms.Contains(pose.Structure))
                    forms.Add(pose.Structure);
            }

            return forms;
        }

        /// <summary>Everything a slot can give, through nested pools too: each structure once, in each of its poses if the slot takes them.</summary>
        public static List<StructureDef> Candidates(ContentRegistry registry, SlotDef slot)
        {
            var found = new List<StructureDef>();
            Collect(registry, slot.Ref, found);
            var forms = new List<StructureDef>();
            foreach (StructureDef structure in found)
                forms.AddRange(Forms(structure, slot.Poses));
            return forms;
        }

        private static void Collect(ContentRegistry registry, string key, List<StructureDef> found)
        {
            StructureDef structure;
            if (registry.Structures.TryGetValue(key, out structure))
            {
                if (!found.Contains(structure))
                    found.Add(structure);
                return;
            }

            // The content load has taken out every pool that leads back to itself.
            PoolDef pool;
            if (!registry.Pools.TryGetValue(key, out pool))
                return;
            foreach (PoolEntry entry in pool.Entries)
            {
                if (entry.Weight > 0)
                    Collect(registry, entry.Ref, found);
            }
        }

        private static CheckJob Job(ContentRegistry registry, StructureDef structure, PlanetInfo planet, int slot, StructureDef candidate, int yaw, bool steepest)
        {
            // Its place and its headings come from its own name, so it stands on the same
            // ground whatever else is checked. What is as built and at the first yaw has the
            // name it had before there were others.
            uint hash = Hash(structure.PieceName + "|" + slot + "|" + (candidate == null ? "" : candidate.PieceName)
                + (yaw == 0 ? "" : "|" + Yaws(structure.Slots[slot])[yaw].ToString(CultureInfo.InvariantCulture)));
            RolledCluster rolled = ClusterRoll.RollStructure(registry, structure, planet, (int)(hash & int.MaxValue));

            // The roll draws a pose for a structure as built that has some.
            rolled.Anchor.Pieces[0].Structure = structure;
            rolled.Anchor.Pieces[0].Slots = Slots(registry, structure, slot, candidate, yaw);
            rolled.RadiusBound = RadiusBound.Of(rolled);
            return new CheckJob
            {
                Structure = structure,
                Slot = slot,
                Candidate = candidate,
                Steepest = steepest,
                FirstPlace = (int)(hash % CheckPlaces.Count),
                Rolled = rolled,
            };
        }

        // The yaws a piece of the slot draws from, null when it draws none.
        private static List<float> Yaws(SlotDef slot)
        {
            return (slot.Placement as PinnedPlacement)?.Yaws ?? (slot.Placement as ScatterPlacement)?.Yaws;
        }

        private static RolledPiece Piece(ContentRegistry registry, SlotDef slot, StructureDef structure, int yaw)
        {
            return new RolledPiece { Structure = structure, Yaw = Yaws(slot)?[yaw], Slots = Slots(registry, structure, -1, null, 0) };
        }

        // The structure's own slots, each with one piece: the candidate in the slot it is for, at
        // that yaw of the slot, and in the others the first structure they can give, at their first.
        private static List<RolledSlot> Slots(ContentRegistry registry, StructureDef structure, int chosen, StructureDef candidate, int yaw)
        {
            var slots = new List<RolledSlot>();
            for (int i = 0; i < structure.Slots.Count; i++)
            {
                SlotDef slot = structure.Slots[i];
                StructureDef piece = candidate;
                if (i != chosen)
                {
                    List<StructureDef> all = Candidates(registry, slot);
                    piece = all.Count == 0 ? null : all[0];
                }

                if (piece == null)
                    continue;

                var rolled = new RolledSlot { Slot = slot };
                rolled.Pieces.Add(Piece(registry, slot, piece, i == chosen ? yaw : 0));
                slots.Add(rolled);
            }

            return slots;
        }

        /// <summary>FNV-1a. String.GetHashCode is not promised to stay the same.</summary>
        public static uint Hash(string text)
        {
            uint hash = 2166136261;
            foreach (char c in text)
                hash = unchecked((hash ^ c) * 16777619);
            return hash;
        }
    }
}
