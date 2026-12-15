using System.Collections.Generic;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>Says which blocks of a spawned structure get filled from which container type.</summary>
    public sealed class LootRuleSet : Definition
    {
        public override string Kind
        {
            get { return Kinds.LootRules; }
        }

        /// <summary>Applied in this order; a block is filled at most once.</summary>
        public List<LootRule> Rules = new List<LootRule>();
    }

    public sealed class LootRule
    {
        /// <summary>Its place among the rules as written, from 1: what messages call it.</summary>
        public int Number;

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
        public float Chance = ContentDefaults.Chance;

        public IntRange Count = ContentDefaults.SinglePiece;
    }
}
