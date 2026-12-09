using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.UnitTests.Prefabs;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>Runs mods written in a test through every step of the content load.</summary>
    public abstract class PipelineTestBase
    {
        protected const string Scatter = "<Scatter Distance=\"5\" />";

        protected ContentLog Log = new ContentLog();

        /// <summary>The game's prefabs. Null: every prefab name gives a simple grid (see <see cref="FakeGameData.For"/>).</summary>
        protected FakeGameData Game;

        /// <summary>Mods "A", "B", "C" in load order, each with the given manifest content: built, resolved, merged, validated.</summary>
        protected ContentRegistry Load(params string[] modXmls)
        {
            var named = new string[modXmls.Length];
            for (int i = 0; i < modXmls.Length; i++)
                named[i] = (char)('A' + i) + "|" + modXmls[i];
            return LoadNamed(named);
        }

        /// <summary>The same with the mods' ids given, each as "Id|manifest content", in load order.</summary>
        protected ContentRegistry LoadNamed(params string[] mods)
        {
            var files = new FakeContentFiles();
            foreach (string mod in mods)
            {
                string id = mod.Substring(0, mod.IndexOf('|'));
                files.AddFile(files.AddMod(id + " folder"), ContentFileReader.ManifestPath,
                    "<ScrapyardManifest SchemaVersion=\"1\" Id=\"" + id + "\">" + mod.Substring(id.Length + 1) + "</ScrapyardManifest>");
            }

            ContentRegistry registry = ContentLoader.Load(files, Game ?? FakeGameData.For(mods));
            Log = registry.Log;
            return registry;
        }

        protected List<ContentMessage> Errors
        {
            get { return Log.Messages.Where(m => m.Severity == ContentSeverity.Error).ToList(); }
        }

        protected List<ContentMessage> Warnings
        {
            get { return Log.Messages.Where(m => m.Severity == ContentSeverity.Warning).ToList(); }
        }
    }
}
