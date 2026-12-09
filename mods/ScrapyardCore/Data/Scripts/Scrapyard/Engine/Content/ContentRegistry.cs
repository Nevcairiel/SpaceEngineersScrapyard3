using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>The content of all mods as one set, by id, with the messages from loading it.</summary>
    public sealed class ContentRegistry
    {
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

        /// <summary>How many definitions and extensions the validator took out.</summary>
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

        /// <summary>How many mods have content that is not used as a whole, because of an error in their Defaults.</summary>
        public int ModsLeftOut;

        /// <summary>The manifest ids of those mods, as far as they got one.</summary>
        public HashSet<string> LeftOutIds { get; } = new HashSet<string>();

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

        private static string Count(int count, string what)
        {
            return count + " " + what + (count == 1 ? "" : "s");
        }
    }
}
