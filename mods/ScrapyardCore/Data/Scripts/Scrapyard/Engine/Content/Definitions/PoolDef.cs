using System.Collections.Generic;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A weighted list to pick one structure from.</summary>
    public sealed class PoolDef : Definition
    {
        public override string Kind
        {
            get { return Kinds.Pool; }
        }

        internal bool ExplicitNothing;
        internal string Profile;

        /// <summary>The weight of placing nothing. 0: the pool always gives a piece.</summary>
        public float NothingWeight = ContentDefaults.NothingWeight;

        /// <summary>Made from the entries written in a slot; no author named it.</summary>
        public bool Generated
        {
            get { return SlotLabel != null; }
        }

        /// <summary>For a pool made from a slot's entries: the slot, in words for a message, such as "slot 2"; and the kind and id of what the slot belongs to.</summary>
        public string SlotLabel, OwnerKind, OwnerId;

        /// <summary>Whether an entry written for the pool was left out for an error, its own or that of what it names.</summary>
        public bool LostEntries;

        public List<PoolEntry> Entries = new List<PoolEntry>();
    }

    public sealed class PoolEntry
    {
        /// <summary>The key of a structure or of another pool.</summary>
        public string Ref;

        /// <summary>The manifest id of the mod that wrote the entry. Differs from the pool's for an extension.</summary>
        public string Mod;

        /// <summary>The file the entry is written in.</summary>
        public string File;

        /// <summary>
        /// Whether another mod added the entry with a Mode="Extend" pool. What a mod adds to
        /// its own pool that way counts as written in the pool.
        /// </summary>
        public bool Extension;

        /// <summary>Whether a Weight is written. Without one, an entry that names a pool weighs what is in that pool.</summary>
        public bool ExplicitWeight;

        /// <summary>Whether the entry is a structure written in place (Prefab), not a reference (Ref).</summary>
        public bool Inline;

        /// <summary>The written weight, or 1. What the entry weighs in a draw is for <see cref="Planning.PoolPick.WeightOf"/> to say.</summary>
        public float Weight = ContentDefaults.Weight;

        /// <summary>Null: the entry may always be picked.</summary>
        public ConditionSet Conditions;
    }
}
