using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A weighted list to pick one structure from.</summary>
    public sealed class PoolDef
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;

        /// <summary>The weight of placing nothing. 0: the pool always gives a piece.</summary>
        public float NothingWeight;

        /// <summary>Made from the entries written in a slot; no author named it.</summary>
        public bool Generated;

        /// <summary>For a pool made from a slot's entries: the slot, in words for a message, such as "slot 2"; and the kind and id of what the slot belongs to.</summary>
        public string SlotLabel, OwnerKind, OwnerId;

        /// <summary>Whether entries were written for the pool, whatever became of them.</summary>
        public bool HadEntries;

        public List<PoolEntry> Entries = new List<PoolEntry>();
    }

    public sealed class PoolEntry
    {
        /// <summary>The key of a structure or of another pool; as written until the mod's values are resolved.</summary>
        public string Ref;

        /// <summary>The manifest id of the mod that wrote the entry. Differs from the pool's for an extension.</summary>
        public string Mod;

        /// <summary>The file the entry is written in.</summary>
        public string File;

        /// <summary>Whether the entry was added by a Mode="Extend" pool, not written with the pool itself.</summary>
        public bool Extension;

        /// <summary>Whether the entry is a structure written in place (Prefab), not a reference (Ref).</summary>
        public bool Inline;

        public float Weight = 1;

        /// <summary>Null: the entry may always be picked.</summary>
        public ConditionSet Conditions;
    }
}
