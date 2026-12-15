using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// One mod's definitions as written, before the mods are merged. Settings that a profile
    /// or the mod defaults can supply are parsed as far as the definition states them.
    /// </summary>
    public sealed class ModContent
    {
        /// <summary>The manifest id.</summary>
        public string Id;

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
        public bool ExtensionSkipped { get; private set; }

        /// <summary>An extension of this mod is not used, whatever the reason: it counts as disabled.</summary>
        public void SkipExtension()
        {
            ExtensionSkipped = true;
            RejectedUnnamed++;
        }

        /// <summary>
        /// Every definition the mod wrote with a usable id, also those that were rejected:
        /// two definitions with one id clash even when one of them has another error.
        /// </summary>
        internal readonly List<Definition> Extensions = new List<Definition>();
        internal readonly List<EntryRecord> Entries = new List<EntryRecord>();

        internal sealed class EntryRecord
        {
            public string Pool, File, Target;
            public int Index;
            public PoolEntry Entry;
        }

        public List<WrittenDef> Written = new List<WrittenDef>();

        public void Wrote(string kind, string id, string file, string inlineIn = null)
        {
            Written.Add(new WrittenDef { Kind = kind, Id = id, File = file, InlineIn = inlineIn });
        }

        /// <summary>Whether the mod wrote a definition of this kind and id, used or not.</summary>
        public bool HasWritten(string kind, string id)
        {
            return Written.Exists(written => written.Kind == kind && written.Id == id);
        }

        /// <summary>Whether the mod wrote a definition of one of the kinds with this id that was not rejected.</summary>
        public bool HasUsable(string id, params string[] kinds)
        {
            foreach (WrittenDef written in Written)
            {
                if (written.Id == id && System.Array.IndexOf(kinds, written.Kind) >= 0 && !IsRejected(written.Kind, id))
                    return true;
            }
            return false;
        }

        // By kind and id: the mod the definition needs and that isn't there, when that is
        // all that is wrong with it; null otherwise.
        private readonly Dictionary<string, string> _rejected = new Dictionary<string, string>();

        /// <summary>
        /// Remembers a definition that was written but can't be used, so that a reference to
        /// it can be told from a reference to something that never existed. neededMod: the
        /// mod it needs and that isn't there, when that is the only reason.
        /// </summary>
        public void Reject(string kind, string id, string neededMod = null)
        {
            string key = kind + "\n" + id;
            string before;
            _rejected[key] = _rejected.TryGetValue(key, out before) ? null : neededMod;
        }

        /// <summary>The mod a rejected definition needs and that isn't there, when that is the only reason it is rejected.</summary>
        public string NeededBy(string kind, string id)
        {
            string needed;
            _rejected.TryGetValue(kind + "\n" + id, out needed);
            return needed;
        }

        private sealed class Need
        {
            public ContentMessage Message;
            public string Start, Shown, End;
            public bool ShownNamesTheMod;
            public int Places;
        }

        private readonly Dictionary<string, Need> _needs = new Dictionary<string, Need>();

        /// <summary>
        /// Notes a place in this mod that is not used because it needs a mod that isn't
        /// there. All of them together give one error, where the first came up: a mod that
        /// is not loaded would otherwise give an error for every reference to it. The place
        /// it shows is one that names the mod itself (namesTheMod) before one that only follows
        /// from another, and among those the first by name, so that it doesn't depend on
        /// the order of loading.
        /// mods: every mod with a manifest id, with null for one that is left out.
        /// </summary>
        public void Needs(string neededMod, Where place, string what, bool namesTheMod, IDictionary<string, ModContent> mods, ContentLog log)
        {
            Need need;
            if (!_needs.TryGetValue(neededMod, out need))
            {
                need = new Need
                {
                    Start = "this mod uses content of mod '" + neededMod + "', " + Missing.ModState(neededMod, mods) + ", ",
                    // A '/' in a name that was not meant as a mod id is the other way to get here.
                    End = ". What needs it is not used; a structure or rule that only takes its loot or datapads from it stays and gets none"
                        + (mods.ContainsKey(neededMod) ? "" : ". In a reference, what stands before '/' is the id of a mod"),
                };
                need.Message = log.Error(Id, null, null, null, "");
                _needs[neededMod] = need;
            }

            string shown = (place.File != null ? place.File + ": " : "") + (place.Kind != null ? place.Kind + (place.Id != null ? " '" + place.Id + "'" : "") + ": " : "") + what;
            if (need.Shown == null || (namesTheMod && !need.ShownNamesTheMod) || (namesTheMod == need.ShownNamesTheMod && string.CompareOrdinal(shown, need.Shown) < 0))
            {
                need.Shown = shown;
                need.ShownNamesTheMod = namesTheMod;
            }

            need.Places++;
            need.Message.Text = need.Start
                + (need.Places == 1 ? "in 1 place: " : "in " + need.Places + " places, for example: ") + need.Shown
                + need.End;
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
            return _rejected.ContainsKey(kind + "\n" + id);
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
        public SignalValues Signal;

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
