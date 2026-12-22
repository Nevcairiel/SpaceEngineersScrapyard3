using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>The content of all mods as one set, by id, with the messages from loading it.</summary>
    public sealed class ContentRegistry
    {
        internal sealed class LoadEntry
        {
            public string Name, Id;
            public ModContent Accepted;
        }

        internal readonly List<LoadEntry> LoadOrder = new List<LoadEntry>();

        // Extensions skipped because the mod of what they add to isn't there. They cost only
        // themselves, but what else of that mod they name is an error like anywhere else.
        internal readonly List<Definition> SkippedForAMod = new List<Definition>();

        public ContentRegistry(ContentLog log)
        {
            Log = log;
        }

        /// <summary>The mods whose content is in here, in load order.</summary>
        public List<ModContent> Mods { get; } = new List<ModContent>();

        public Dictionary<string, StructureDef> Structures { get; } = new Dictionary<string, StructureDef>();

        /// <summary>Pools as written, and those made from the entries written in a slot.</summary>
        public Dictionary<string, PoolDef> Pools { get; } = new Dictionary<string, PoolDef>();

        public Dictionary<string, ThemeDef> Themes { get; } = new Dictionary<string, ThemeDef>();
        public Dictionary<string, LootRuleSet> LootRuleSets { get; } = new Dictionary<string, LootRuleSet>();
        public Dictionary<string, DatapadSet> DatapadSets { get; } = new Dictionary<string, DatapadSet>();
        public Dictionary<string, ProcessingRuleSet> ProcessingRuleSets { get; } = new Dictionary<string, ProcessingRuleSet>();

        public ContentLog Log { get; }

        /// <summary>Every slot: those of the structures, and each theme's anchor and slots.</summary>
        public IEnumerable<SlotDef> Slots()
        {
            foreach (StructureDef structure in Structures.Values)
            {
                foreach (SlotDef slot in structure.Slots)
                    yield return slot;
            }

            foreach (ThemeDef theme in Themes.Values)
            {
                yield return theme.Anchor;
                foreach (SlotDef slot in theme.Slots)
                    yield return slot;
            }
        }

        /// <summary>Whether the themes were checked for an owner in this world. For the tests.</summary>
        public bool OwnersChecked;

        /// <summary>How many prefabs were read to measure the structures.</summary>
        public int PrefabsRead;

        /// <summary>How many definitions and extensions were taken out after the mods' content was merged.</summary>
        public int TakenOut;

        /// <summary>How many definitions were written but are not used because of an error.</summary>
        public int Disabled
        {
            get
            {
                int count = TakenOut;
                foreach (ModContent mod in Mods)
                    count += mod.RejectedCount;
                return count;
            }
        }

        /// <summary>
        /// Takes a theme with an error out, with the pools made from its slots' entries.
        /// A mod whose extension added to it is told.
        /// </summary>
        public void RemoveTheme(ThemeDef theme)
        {
            Themes.Remove(theme.Key);
            TakenOut++;

            // A pool made from a slot's entries goes with the slot's owner.
            if (theme.Anchor.OwnPool != null)
                Pools.Remove(theme.Anchor.OwnPool.Key);
            foreach (SlotDef slot in theme.Slots)
            {
                if (slot.OwnPool != null)
                    Pools.Remove(slot.OwnPool.Key);
            }

            foreach (Where extension in theme.ExtendedFrom)
                ExtensionGoesWith(extension, theme);
        }

        /// <summary>Tells a mod that its extension is skipped because the pool or theme it adds to is not used.</summary>
        public void ExtensionGoesWith(Where extension, Definition target)
        {
            string word = target.Kind.ToLowerInvariant();
            Log.Warning(extension.Mod, extension.File, target.Kind, target.Key,
                "this mod's extension is skipped: the " + word + " of mod '" + target.Mod + "' it adds to is not used (see its error)");
            Known[extension.Mod].SkipExtension();
        }

        /// <summary>
        /// Every mod with a manifest id, by it. Null for one whose content is left out as a
        /// whole: a reference to it can then say so.
        /// </summary>
        public Dictionary<string, ModContent> Known { get; } = new Dictionary<string, ModContent>();

        /// <summary>Mods that are left out and have no manifest id of their own: it can't be read, or an earlier mod has it.</summary>
        public int LeftOutWithoutId;

        /// <summary>How many mods have a manifest and content that is not used as a whole.</summary>
        public int ModsLeftOut
        {
            get
            {
                int count = LeftOutWithoutId;
                foreach (ModContent mod in Known.Values)
                {
                    if (mod == null)
                        count++;
                }
                return count;
            }
        }

        /// <summary>One line saying what loaded, such as "Scrapyard content: 2 mods, 12 structures, …; 0 errors, 1 warning, 0 disabled".</summary>
        public string Summary
        {
            get
            {
                int pools = 0;
                foreach (PoolDef pool in Pools.Values)
                {
                    if (!pool.Generated)
                        pools++;
                }

                return "Scrapyard content: " + Count(Mods.Count, "mod") + ", " + Count(Structures.Count, "structure") + ", " + Count(pools, "pool") + ", "
                    + Count(Themes.Count, "theme") + ", " + Count(LootRuleSets.Count, "loot rule set") + ", " + Count(DatapadSets.Count, "datapad set") + ", "
                    + Count(ProcessingRuleSets.Count, "processing rule set") + "; "
                    + Count(Log.ErrorCount, "error") + ", " + Count(Log.WarningCount, "warning") + ", " + Disabled + " disabled"
                    + (ModsLeftOut > 0 ? ", " + Count(ModsLeftOut, "mod") + " left out" : "");
            }
        }

        /// <summary>Why nothing of these kinds has the key that a reference written in the given mod stands for (see <see cref="Missing.Why"/>).</summary>
        public string WhyMissing(string key, string word, string mod, string attribute, params string[] kinds)
        {
            return Missing.Why(key, word, mod, attribute, Known, kinds);
        }

        private static string Count(int count, string what)
        {
            return count + " " + what + (count == 1 ? "" : "s");
        }
    }
}
