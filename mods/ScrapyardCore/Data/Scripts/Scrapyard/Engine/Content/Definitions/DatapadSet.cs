using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A named list of texts for datapads.</summary>
    public sealed class DatapadSet
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key { get { return ContentIds.Key(Mod, Id); } }

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;
        public List<DatapadEntry> Entries = new List<DatapadEntry>();
    }

    public sealed class DatapadEntry
    {
        /// <summary>The datapad's name in the inventory.</summary>
        public string Title;

        /// <summary>The text, with lines separated by "\n" and the file's indentation removed.</summary>
        public string Body;

        public float Weight = 1;
    }
}
