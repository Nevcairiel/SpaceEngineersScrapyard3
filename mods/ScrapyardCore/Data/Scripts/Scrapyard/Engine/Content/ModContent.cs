using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// One mod's definitions as written, before the mods are merged. Settings that a profile
    /// or the mod defaults can supply are still text in the XML classes.
    /// </summary>
    public sealed class ModContent
    {
        /// <summary>The manifest id.</summary>
        public string Id;

        public ContentMod Mod;

        /// <summary>Standalone structures and those written inline in a pool.</summary>
        public List<RawStructure> Structures = new List<RawStructure>();

        public List<RawPool> Pools = new List<RawPool>();

        private readonly HashSet<string> _rejected = new HashSet<string>();

        /// <summary>
        /// Remembers a definition that was written but can't be used, so that a reference to
        /// it can be told from a reference to something that never existed.
        /// </summary>
        public void Reject(string kind, string id)
        {
            _rejected.Add(kind + "\n" + id);
        }

        public bool IsRejected(string kind, string id)
        {
            return _rejected.Contains(kind + "\n" + id);
        }
    }

    public sealed class RawStructure
    {
        public StructureXml Xml;
        public string Id;
        public string File;

        /// <summary>For a structure written inline in a pool: that pool's Profile. Null otherwise.</summary>
        public string PoolProfile;

        /// <summary>The pool it was written in. Null for a standalone structure.</summary>
        public string InlineIn;

        public StructureDef Def;
    }

    public sealed class RawPool
    {
        public PoolXml Xml;
        public string Id;
        public string File;

        /// <summary>Adds its entries to a pool of the same id instead of replacing it.</summary>
        public bool Extend;

        public PoolDef Def;
    }
}
