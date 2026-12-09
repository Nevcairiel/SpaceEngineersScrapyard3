using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A named list of texts for datapads.</summary>
    public sealed class DatapadSet : Definition
    {
        public override string Kind
        {
            get { return DefinitionBuilder.DatapadKind; }
        }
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
