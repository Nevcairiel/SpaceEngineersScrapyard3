using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>Builds a mod's content from XML written in a test.</summary>
    public static class TestContent
    {
        public const string File1 = "Scrapyard/One.xml";
        public const string File2 = "Scrapyard/Two.xml";

        /// <summary>
        /// A mod "Scrap" whose manifest holds the first text; a second and third text become
        /// the content files File1 and File2.
        /// </summary>
        public static ModContent Build(ContentLog log, string inManifest, string inFile1 = null, string inFile2 = null)
        {
            ModFiles files = Read(log, "Scrap", inManifest, inFile1, inFile2);
            Assert.NotNull(files);
            return DefinitionBuilder.Build(files, log);
        }

        public static ModFiles Read(ContentLog log, string id, string inManifest, string inFile1 = null, string inFile2 = null)
        {
            var files = new FakeContentFiles();
            ContentMod mod = files.AddMod(id + " folder");
            string list = (inFile1 != null ? "<File>" + File1 + "</File>" : "") + (inFile2 != null ? "<File>" + File2 + "</File>" : "");
            files.AddFile(mod, ContentFileReader.ManifestPath,
                "<ScrapyardManifest SchemaVersion=\"1\" Id=\"" + id + "\">" + list + inManifest + "</ScrapyardManifest>");
            if (inFile1 != null)
                files.AddFile(mod, File1, "<ScrapyardContent>" + inFile1 + "</ScrapyardContent>");
            if (inFile2 != null)
                files.AddFile(mod, File2, "<ScrapyardContent>" + inFile2 + "</ScrapyardContent>");
            return ContentFileReader.Read(files, mod, log);
        }

        /// <summary>The log's only message, which must be an error.</summary>
        public static ContentMessage OnlyError(ContentLog log)
        {
            ContentMessage message = Assert.Single(log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            return message;
        }

        /// <summary>The log's only message, which must be a warning.</summary>
        public static ContentMessage OnlyWarning(ContentLog log)
        {
            ContentMessage message = Assert.Single(log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            return message;
        }
    }
}
