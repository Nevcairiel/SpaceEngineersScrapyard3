using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A named list of changes made to a prefab before it is spawned.</summary>
    public sealed class ProcessingRuleSet : Definition
    {
        public override string Kind
        {
            get { return Kinds.ProcessingRules; }
        }

        public List<RemoveBlocksRule> RemoveBlocks = new List<RemoveBlocksRule>();
        public List<ClearInventoriesRule> ClearInventories = new List<ClearInventoriesRule>();
    }

    /// <summary>Which blocks a processing rule is for: those that match every part that is set.</summary>
    public abstract class BlockSelector
    {
        /// <summary>The block's custom name. Null: any.</summary>
        public string Name;

        public string Type;
        public string Subtype;
    }

    /// <summary>Removes the blocks it matches. At least one part is set.</summary>
    public sealed class RemoveBlocksRule : BlockSelector
    {
    }

    /// <summary>Empties the inventories of the blocks it matches. With no part set it matches every block.</summary>
    public sealed class ClearInventoriesRule : BlockSelector
    {
    }
}
