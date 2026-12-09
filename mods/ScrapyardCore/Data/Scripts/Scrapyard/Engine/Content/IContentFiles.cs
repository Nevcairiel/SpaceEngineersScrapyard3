using System.Collections.Generic;

namespace Scrapyard.Engine.Content
{
    /// <summary>A loaded mod, as the content loader sees it.</summary>
    public sealed class ContentMod
    {
        /// <summary>The mod's name in the world's mod list.</summary>
        public string Name;

        /// <summary>The game's own mod item. The engine only passes it back.</summary>
        public object Handle;
    }

    /// <summary>What the content loader needs from outside the engine.</summary>
    public interface IContentFiles
    {
        /// <summary>The loaded mods, in load order.</summary>
        IList<ContentMod> Mods { get; }

        /// <summary>Whether a file exists. The path is relative to the mod's folder.</summary>
        bool Exists(ContentMod mod, string path);

        /// <summary>The whole text of a file. Throws when the file can't be read.</summary>
        string Read(ContentMod mod, string path);

        /// <summary>
        /// Turns XML text into an object of the given class. Throws
        /// <see cref="System.InvalidOperationException"/> when the text is not valid XML for it.
        /// </summary>
        T FromXml<T>(string xml);
    }
}
