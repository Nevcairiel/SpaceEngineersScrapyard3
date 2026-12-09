namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Ids are local to the mod that defines them. Across mods a definition is known by its
    /// key, "ModId/Id", which is also how one mod refers to another mod's definition. A
    /// reference without a mod id means the definition of the mod it is written in.
    /// </summary>
    public static class ContentIds
    {
        public const char Separator = '/';

        public static string Key(string mod, string id)
        {
            return mod + Separator + id;
        }

        /// <summary>The key a reference written in the given mod stands for.</summary>
        public static string Qualify(string reference, string mod)
        {
            return reference.IndexOf(Separator) >= 0 ? reference : Key(mod, reference);
        }

        public static string ModOf(string key)
        {
            return key.Substring(0, key.IndexOf(Separator));
        }

        /// <summary>The id within its mod.</summary>
        public static string IdOf(string key)
        {
            return key.Substring(key.IndexOf(Separator) + 1);
        }

        /// <summary>The key as an author of the given mod writes it: without the mod id for the mod's own.</summary>
        public static string Shown(string key, string mod)
        {
            return ModOf(key) == mod ? IdOf(key) : key;
        }

        /// <summary>
        /// Whether the key is of a pool made from the entries written in a slot. Its id has a
        /// separator of its own, which no written id can have.
        /// </summary>
        public static bool IsGenerated(string key)
        {
            return key.IndexOf(Separator) != key.LastIndexOf(Separator);
        }
    }
}
