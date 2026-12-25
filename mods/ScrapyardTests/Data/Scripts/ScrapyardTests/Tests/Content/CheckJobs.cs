using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>One spawn of a structure under check, with what stands in its slots.</summary>
    public sealed class CheckJob
    {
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
        /// for a structure without such a pair. The other slots get their first structure. A
        /// structure without a static grid gets one more, on steep ground, with the first
        /// structure in every slot.
        /// </summary>
        public static List<CheckJob> For(ContentRegistry registry, StructureDef structure, PlanetInfo planet)
        {
            var jobs = new List<CheckJob>();
            for (int i = 0; i < structure.Slots.Count; i++)
            {
                SlotDef slot = structure.Slots[i];
                if (!(slot.Placement is PinnedPlacement))
                    continue;

                foreach (StructureDef candidate in Candidates(registry, slot.Ref))
                    jobs.Add(Job(registry, structure, planet, i, candidate, false));
            }

            if (jobs.Count == 0)
                jobs.Add(Job(registry, structure, planet, -1, null, false));
            if (!structure.Piece.HasStatic)
                jobs.Add(Job(registry, structure, planet, -1, null, true));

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
                CheckJob job = Job(registry, structure, planet, -1, null, false);
                foreach (RolledSlot slot in job.Rolled.Anchor.Pieces[0].Slots)
                {
                    List<StructureDef> all = Candidates(registry, slot.Slot.Ref);
                    StructureDef piece = all[turn++ % all.Count];
                    slot.Pieces[0] = new RolledPiece { Structure = piece, Slots = Slots(registry, piece, -1, null) };
                }

                job.Rolled.RadiusBound = RadiusBound.Of(job.Rolled);
                jobs.Add(job);
            }

            return jobs;
        }

        /// <summary>Every structure a slot or an entry with this reference can give, through nested pools too, each once.</summary>
        public static List<StructureDef> Candidates(ContentRegistry registry, string key)
        {
            var found = new List<StructureDef>();
            Collect(registry, key, found);
            return found;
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

        private static CheckJob Job(ContentRegistry registry, StructureDef structure, PlanetInfo planet, int slot, StructureDef candidate, bool steepest)
        {
            // Its place and its headings come from its own name, so it stands on the same
            // ground whatever else is checked.
            uint hash = Hash(structure.Key + "|" + slot + "|" + (candidate == null ? "" : candidate.Key));
            RolledCluster rolled = ClusterRoll.RollStructure(registry, structure, planet, (int)(hash & int.MaxValue));
            rolled.Anchor.Pieces[0].Slots = Slots(registry, structure, slot, candidate);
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

        // The structure's own slots, each with one piece: the candidate in the slot it is for,
        // and in the others the first structure they can give.
        private static List<RolledSlot> Slots(ContentRegistry registry, StructureDef structure, int chosen, StructureDef candidate)
        {
            var slots = new List<RolledSlot>();
            for (int i = 0; i < structure.Slots.Count; i++)
            {
                SlotDef slot = structure.Slots[i];
                StructureDef piece = candidate;
                if (i != chosen)
                {
                    List<StructureDef> all = Candidates(registry, slot.Ref);
                    piece = all.Count == 0 ? null : all[0];
                }

                if (piece == null)
                    continue;

                var rolled = new RolledSlot { Slot = slot };
                rolled.Pieces.Add(new RolledPiece { Structure = piece, Slots = Slots(registry, piece, -1, null) });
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
