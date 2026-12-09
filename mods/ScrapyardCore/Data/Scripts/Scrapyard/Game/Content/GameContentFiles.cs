using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using VRage.Game;

namespace Scrapyard.Game.Content
{
    /// <summary>Reads content files of the session's mods through the ModAPI.</summary>
    public sealed class GameContentFiles : IContentFiles
    {
        private readonly List<ContentMod> _mods = new List<ContentMod>();

        public GameContentFiles()
        {
            foreach (MyObjectBuilder_Checkpoint.ModItem mod in MyAPIGateway.Session.Mods)
                _mods.Add(new ContentMod { Name = mod.Name, Handle = mod });
        }

        public IList<ContentMod> Mods
        {
            get { return _mods; }
        }

        public bool Exists(ContentMod mod, string path)
        {
            return MyAPIGateway.Utilities.FileExistsInModLocation(path, (MyObjectBuilder_Checkpoint.ModItem)mod.Handle);
        }

        public string Read(ContentMod mod, string path)
        {
            using (var reader = MyAPIGateway.Utilities.ReadFileInModLocation(path, (MyObjectBuilder_Checkpoint.ModItem)mod.Handle))
                return reader.ReadToEnd();
        }

        public T FromXml<T>(string xml)
        {
            return MyAPIGateway.Utilities.SerializeFromXML<T>(xml);
        }
    }
}
