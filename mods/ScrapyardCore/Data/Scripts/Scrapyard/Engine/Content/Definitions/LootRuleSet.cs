using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>Says which blocks of a spawned structure get filled from which container type.</summary>
    public sealed class LootRuleSet
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;

        /// <summary>Applied in this order; a block is filled at most once.</summary>
        public List<LootRule> Rules = new List<LootRule>();
    }

    public sealed class LootRule
    {
        /// <summary>The id of a vanilla container type definition.</summary>
        public string Container;

        public List<BlockMatch> Blocks = new List<BlockMatch>();

        /// <summary>How many matching blocks of one structure are filled. Either this or Fraction is set.</summary>
        public IntRange? Count;

        /// <summary>The share of matching blocks that is filled, 0 to 1.</summary>
        public float? Fraction;

        /// <summary>Null: the rule drops no datapads.</summary>
        public DatapadDrop Datapads;
    }

    public sealed class BlockMatch
    {
        public string Type;

        /// <summary>Null: every subtype of the type.</summary>
        public string Subtype;
    }

    public sealed class DatapadDrop
    {
        /// <summary>The id of a datapad set.</summary>
        public string From;

        /// <summary>The chance, per structure, that the rule adds datapads at all.</summary>
        public float Chance = 1;

        public IntRange Count = new IntRange(1, 1);
    }
}
