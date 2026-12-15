using System.Collections.Generic;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>A named list of texts for datapads.</summary>
    public sealed class DatapadSet : Definition
    {
        public override string Kind
        {
            get { return Kinds.DatapadSet; }
        }
        public List<DatapadEntry> Entries = new List<DatapadEntry>();
    }

    public sealed class DatapadEntry
    {
        /// <summary>The datapad's name in the inventory.</summary>
        public string Title;

        /// <summary>The text, with lines separated by "\n" and the file's indentation removed.</summary>
        public string Body;

        public float Weight = ContentDefaults.Weight;

        /// <summary>Its place in the set as written, from 1, also when entries before it were left out.</summary>
        public int Number;
    }
}
