using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// One mod's definitions as written, before the mods are merged. Settings that a profile
    /// or the mod defaults can supply are still text in the XML classes.
    /// </summary>
    public sealed class ModContent
    {
        /// <summary>The manifest id.</summary>
        public string Id;

        public ContentMod Mod;

        /// <summary>The files the content was built from.</summary>
        public ModFiles Source;

        /// <summary>Standalone structures and those written inline in a pool.</summary>
        public List<RawStructure> Structures = new List<RawStructure>();

        /// <summary>Pools as written. A pool made from entries written in a slot belongs to that slot (SlotDef.OwnPool).</summary>
        public List<RawPool> Pools = new List<RawPool>();

        public List<RawTheme> Themes = new List<RawTheme>();

        public List<LootRuleSet> LootRuleSets = new List<LootRuleSet>();
        public List<DatapadSet> DatapadSets = new List<DatapadSet>();
        public List<ProcessingRuleSet> ProcessingRuleSets = new List<ProcessingRuleSet>();

        public List<Profile<StructureValues>> StructureProfiles = new List<Profile<StructureValues>>();
        public List<Profile<SlotValues>> SlotProfiles = new List<Profile<SlotValues>>();

        /// <summary>The manifest's Defaults. Never null; without the element nothing is stated.</summary>
        public ModDefaults Defaults = new ModDefaults();

        /// <summary>How many extensions of each theme this mod has written so far; keeps the ids of their slots' pools apart.</summary>
        public Dictionary<string, int> ThemeExtensions = new Dictionary<string, int>();

        /// <summary>
        /// What can't be used and is not among the written definitions: definitions without
        /// a usable id, and extensions, which define nothing.
        /// </summary>
        public int RejectedUnnamed;

        /// <summary>Whether an extension of this mod found nothing to extend. What it wrote is then not referred to, through no mistake in it.</summary>
        public bool ExtensionSkipped;

        /// <summary>
        /// Every definition the mod wrote with a usable id, also those that were rejected:
        /// two definitions with one id clash even when one of them has another error.
        /// </summary>
        public List<WrittenDef> Written = new List<WrittenDef>();

        public void Wrote(string kind, string id, string file, string inlineIn = null)
        {
            Written.Add(new WrittenDef { Kind = kind, Id = id, File = file, InlineIn = inlineIn });
        }

        /// <summary>Whether the mod wrote a definition of one of the kinds with this id, used or not.</summary>
        public bool HasWritten(string id, params string[] kinds)
        {
            foreach (WrittenDef written in Written)
            {
                if (written.Id == id && System.Array.IndexOf(kinds, written.Kind) >= 0)
                    return true;
            }
            return false;
        }

        private readonly HashSet<string> _rejected = new HashSet<string>();

        /// <summary>
        /// Remembers a definition that was written but can't be used, so that a reference to
        /// it can be told from a reference to something that never existed.
        /// </summary>
        public void Reject(string kind, string id)
        {
            _rejected.Add(kind + "\n" + id);
        }

        /// <summary>How many definitions were written but can't be used.</summary>
        public int RejectedCount
        {
            get
            {
                int count = RejectedUnnamed;
                foreach (WrittenDef written in Written)
                {
                    if (IsRejected(written.Kind, written.Id))
                        count++;
                }

                return count;
            }
        }

        public bool IsRejected(string kind, string id)
        {
            return _rejected.Contains(kind + "\n" + id);
        }
    }

    /// <summary>A definition as it was found in a file, before anything is known about its worth.</summary>
    public sealed class WrittenDef
    {
        public string Kind, Id, File;

        /// <summary>For a structure written in a pool or slot: where, in words. Null otherwise.</summary>
        public string InlineIn;
    }

    /// <summary>A named set of values. It belongs to the mod that defines it.</summary>
    public sealed class Profile<T>
    {
        public string Id;
        public string Mod;
        public string File;
        public T Values;

        /// <summary>Something names this profile. Set while values are resolved.</summary>
        public bool Used;
    }

    public sealed class RawStructure
    {
        public string Id;
        public string File;

        /// <summary>The structure profile it names. Null: none of its own.</summary>
        public string Profile;

        /// <summary>For a structure written inline in a pool: that pool's Profile. Null otherwise.</summary>
        public string PoolProfile;

        /// <summary>Where it was written when not standalone, such as "pool 'Sheds'". Null otherwise.</summary>
        public string InlineIn;

        /// <summary>What the structure itself states of the settings a profile can also give.</summary>
        public StructureValues Values;

        /// <summary>The slots that always go with this structure, in the order written.</summary>
        public List<RawSlot> Slots = new List<RawSlot>();

        public StructureDef Def;
    }

    public sealed class RawPool
    {
        public string Id;
        public string File;

        /// <summary>The structure profile for the structures written in the pool. Null: none.</summary>
        public string Profile;

        /// <summary>Adds its entries to the pool of the same id instead of defining one.</summary>
        public bool Extend;

        public PoolDef Def;
    }

    public sealed class RawTheme
    {
        public string Id;
        public string File;

        /// <summary>Adds its slots to the theme of the same id instead of defining one.</summary>
        public bool Extend;

        public ThemeDef Def;

        /// <summary>What the theme itself states; null where it states nothing.</summary>
        public string Owner;
        public string Loot;
        public ConditionSet Conditions;

        /// <summary>Null on an extension.</summary>
        public RawSlot Anchor;

        public List<RawSlot> Slots = new List<RawSlot>();
    }

    /// <summary>
    /// A slot as its owner wrote it. What the slot itself states is parsed; anything not
    /// stated (null below) may still come from its profile.
    /// </summary>
    public sealed class RawSlot
    {
        public string File;

        /// <summary>The slot profile it names. Null: none.</summary>
        public string Profile;

        /// <summary>"anchor" or "slot 2": the slot's place in its owner, for messages.</summary>
        public string Label;

        public bool IsAnchor;

        /// <summary>The slot was written wrongly; the error is logged. Whether its owner can do without it is decided once profiles are known.</summary>
        public bool Invalid;

        /// <summary>Whether the slot is Required can't be told: the text is unreadable, or (known once values are resolved) the profile that may say so can't be found. It then counts as Required.</summary>
        public bool RequiredUnsure;

        /// <summary>Count, Chance, Spacing, Required and placement, as far as the slot states them.</summary>
        public SlotValues Values = new SlotValues();

        /// <summary>Holds what is final already: the mod and what the slot places.</summary>
        public SlotDef Def;
    }
}
