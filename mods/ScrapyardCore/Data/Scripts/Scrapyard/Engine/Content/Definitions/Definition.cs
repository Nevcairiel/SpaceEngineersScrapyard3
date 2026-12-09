namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>What a mod defines under an id: a structure, a pool, a theme or one of the rule and datapad sets.</summary>
    public abstract class Definition
    {
        /// <summary>The id within its mod, as written.</summary>
        public string Id;

        /// <summary>The manifest id of the mod that defines it.</summary>
        public string Mod;

        public string File;

        /// <summary>"ModId/Id": what the registry and every reference know it by.</summary>
        public string Key
        {
            get { return ContentIds.Key(Mod, Id); }
        }

        /// <summary>The name of its element, such as "Pool".</summary>
        public abstract string Kind { get; }

        /// <summary>Where it is written, for a message about it.</summary>
        public Where At
        {
            get { return new Where(Mod, File, Kind, Id); }
        }
    }
}
