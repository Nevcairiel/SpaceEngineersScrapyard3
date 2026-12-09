using System.Collections.Generic;
using System.IO;
using Scrapyard.Engine.Content;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>Mods that are folders on disk, read the way the game reads a mod's folder.</summary>
    public sealed class FolderContentFiles : IContentFiles
    {
        private readonly List<ContentMod> _mods = new List<ContentMod>();

        public IList<ContentMod> Mods
        {
            get { return _mods; }
        }

        /// <summary>Adds a mod at the end of the load order. Its name is the folder's name.</summary>
        public ContentMod AddMod(string folder)
        {
            var mod = new ContentMod { Name = Path.GetFileName(folder), Handle = folder };
            _mods.Add(mod);
            return mod;
        }

        public bool Exists(ContentMod mod, string path)
        {
            return File.Exists(Path.Combine((string)mod.Handle, path));
        }

        public string Read(ContentMod mod, string path)
        {
            return File.ReadAllText(Path.Combine((string)mod.Handle, path));
        }

        public T FromXml<T>(string xml)
        {
            return FakeContentFiles.Deserialize<T>(xml);
        }
    }
}
