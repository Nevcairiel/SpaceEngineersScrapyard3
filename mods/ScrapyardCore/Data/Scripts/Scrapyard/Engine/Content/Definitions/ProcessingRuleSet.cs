using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A named list of changes made to a prefab before it is spawned.</summary>
    public sealed class ProcessingRuleSet
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;
        public List<RemoveBlocksRule> Rules = new List<RemoveBlocksRule>();
    }

    /// <summary>Removes the blocks that match every part that is set.</summary>
    public sealed class RemoveBlocksRule
    {
        /// <summary>The block's custom name. Null: any.</summary>
        public string Name;

        public string Type;
        public string Subtype;
    }
}
