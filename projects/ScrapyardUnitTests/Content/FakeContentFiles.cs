using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Serialization;
using Scrapyard.Engine.Content;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// Mods and their files in memory. XML is read by the same .NET serializer, created the
    /// same way, as the game's SerializeFromXML uses.
    /// </summary>
    public sealed class FakeContentFiles : IContentFiles
    {
        private readonly List<ContentMod> _mods = new List<ContentMod>();
        private readonly Dictionary<string, string> _files = new Dictionary<string, string>();

        public IList<ContentMod> Mods
        {
            get { return _mods; }
        }

        /// <summary>Adds a mod at the end of the load order.</summary>
        public ContentMod AddMod(string name)
        {
            var mod = new ContentMod { Name = name };
            _mods.Add(mod);
            return mod;
        }

        public FakeContentFiles AddFile(ContentMod mod, string path, string text)
        {
            _files[Key(mod, path)] = text;
            return this;
        }

        public bool Exists(ContentMod mod, string path)
        {
            return _files.ContainsKey(Key(mod, path));
        }

        public string Read(ContentMod mod, string path)
        {
            string text;
            if (!_files.TryGetValue(Key(mod, path), out text))
                throw new FileNotFoundException("No such file in the fake mod", path);
            return text;
        }

        public T FromXml<T>(string xml)
        {
            return Deserialize<T>(xml);
        }

        public static T Deserialize<T>(string xml)
        {
            if (string.IsNullOrEmpty(xml))
                return default(T);
            var serializer = new XmlSerializer(typeof(T));
            using (var text = new StringReader(xml))
            using (var reader = XmlReader.Create(text))
                return (T)serializer.Deserialize(reader);
        }

        private static string Key(ContentMod mod, string path)
        {
            return mod.Name + "|" + path.Replace('\\', '/');
        }
    }
}
