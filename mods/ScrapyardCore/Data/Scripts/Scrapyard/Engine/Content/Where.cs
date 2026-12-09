namespace Scrapyard.Engine.Content
{
    /// <summary>The item a message is about: its mod, file, kind and id.</summary>
    public struct Where
    {
        public string Mod;
        public string File;
        public string Kind;
        public string Id;

        public Where(string mod, string file, string kind, string id)
        {
            Mod = mod;
            File = file;
            Kind = kind;
            Id = id;
        }
    }
}
