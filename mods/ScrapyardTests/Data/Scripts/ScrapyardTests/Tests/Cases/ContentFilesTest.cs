using System;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Game.Content;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the two game calls the content loader rests on: reading a file from another
    /// mod's folder, and turning XML text into one of the engine's own classes.
    /// </summary>
    public sealed class ContentFilesTest : IGameTest
    {
        private const string ManifestPath = "Scrapyard/Manifest.xml";

        public string Name
        {
            get { return "content-files-readable"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check()
        {
            var files = new GameContentFiles();

            int tests = -1;
            int example = -1;
            string names = "";
            for (int i = 0; i < files.Mods.Count; i++)
            {
                names += (i == 0 ? "" : ", ") + files.Mods[i].Name;
                if (files.Mods[i].Name == "ScrapyardTests")
                    tests = i;
                if (files.Mods[i].Name == "ScrapyardExample")
                    example = i;
            }

            if (tests < 0 || example < 0)
                return "expected the mods ScrapyardTests and ScrapyardExample, found: " + names;
            if (tests > example)
                return "expected ScrapyardTests before ScrapyardExample, found: " + names;

            ContentMod mod = files.Mods[example];
            if (!files.Exists(mod, ManifestPath))
                return ManifestPath + " not found in ScrapyardExample";
            if (!files.Exists(mod, "Scrapyard\\Manifest.xml"))
                return "the manifest is not found when its path is written with a backslash";
            if (files.Exists(mod, "Scrapyard/Nope.xml"))
                return "a file that doesn't exist is reported as existing";

            ManifestXml manifest = files.FromXml<ManifestXml>(files.Read(mod, ManifestPath));
            if (manifest == null)
                return "the manifest was read as nothing";
            if (manifest.Id != "ScrapyardExample" || manifest.SchemaVersion != "1")
                return "manifest has Id '" + manifest.Id + "' and SchemaVersion '" + manifest.SchemaVersion + "'";
            if (manifest.Files.Count == 0 || manifest.Files[0] != "Scrapyard/Structures.xml")
                return "manifest lists " + manifest.Files.Count + " files, expected Scrapyard/Structures.xml as the first";

            ManifestXml loose = files.FromXml<ManifestXml>("<ScrapyardManifest Id=\"X\" Wrong=\"1\"><Other /></ScrapyardManifest>");
            if (loose == null || loose.Id != "X")
                return "a manifest with unknown names did not load";

            // The signal reader needs the decoded strings, even for an invalid setting.
            ManifestXml signals = files.FromXml<ManifestXml>("<ScrapyardManifest Id=\"X\">"
                + "<Defaults><Signal Label=\"Épave\" Enabled=\"false\" Colour=\"#FFC341\" /></Defaults>"
                + "<Theme Id=\"A\"><Signal Label=\"A&#10;B\" Enabled=\"bad\" /></Theme>"
                + "<Theme Id=\"B\"><Signal Label=\"A\nB\" /></Theme></ScrapyardManifest>");
            if (signals == null || signals.Defaults == null || signals.Defaults.Signal == null || signals.Themes.Count != 2)
                return "signal defaults or themes missing";
            SignalXml defaults = signals.Defaults.Signal;
            if (defaults.Label != "Épave" || defaults.Enabled != "false" || defaults.Colour != "#FFC341")
                return "the signal defaults did not round-trip";
            SignalXml first = signals.Themes[0].Signal;
            SignalXml second = signals.Themes[1].Signal;
            if (first == null || first.Enabled != "bad" || first.Colour != null || first.Label != "A\nB")
                return "the theme's signal did not preserve an invalid value, an omitted field or an escaped newline";
            if (second == null || second.Label != "A B")
                return "a literal newline in a signal label was not normalised to a space";

            // Exercise the same XML reader authors use after pasting a selector into a rule.
            const string subtype = "A&\"<B>\t\r\n雪";
            var exact = LootSelector.Create("MyObjectBuilder_CargoContainer", subtype);
            var wildcard = LootSelector.Create("OxygenGenerator", "");
            if (exact == null || exact.Wildcard || wildcard == null || !wildcard.Wildcard)
                return "loot selector creation failed or reported the wrong wildcard";
            var content = files.FromXml<ContentXml>("<ScrapyardContent><LootRules Id=\"L\"><Rule Container=\"C\" Count=\"1\">" +
                exact.Xml + wildcard.Xml + "</Rule></LootRules></ScrapyardContent>");
            var blocks = content.LootRules[0].Rules[0].Blocks;
            if (blocks.Count != 2 || blocks[0].Type != "CargoContainer" || blocks[0].Subtype != subtype ||
                blocks[1].Type != "OxygenGenerator" || blocks[1].Subtype != null)
                return "loot selectors lost attribute text or the omitted subtype";

            try
            {
                files.FromXml<ManifestXml>("<Broken");
                return "broken XML did not throw";
            }
            catch (InvalidOperationException)
            {
            }
            catch (Exception e)
            {
                return "broken XML threw " + e.GetType().Name + ", expected InvalidOperationException: " + e.Message;
            }

            try
            {
                files.Read(mod, "Scrapyard/Nope.xml");
                return "reading a missing file did not throw";
            }
            catch (Exception)
            {
            }

            return null;
        }
    }
}
