using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class ManifestIdTests : PipelineTestBase
    {
        [Fact]
        public void AnIdThatEndsInALineBreakIsNotAnId()
        {
            ContentRegistry registry = LoadNamed("A&#10;|<Structure Prefab=\"S\" />");

            Assert.Empty(registry.Mods);
            Assert.Single(Errors);
        }
    }

    public class ContentFileReaderTests
    {
        private const string Manifest = ContentFileReader.ManifestPath;

        private readonly FakeContentFiles _files = new FakeContentFiles();
        private readonly ContentLog _log = new ContentLog();
        private readonly ContentMod _mod;

        public ContentFileReaderTests()
        {
            _mod = _files.AddMod("Mod Folder");
        }

        private static string ManifestText(string inner = "", string attributes = "SchemaVersion=\"1\" Id=\"Scrap\"")
        {
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ScrapyardManifest " + attributes + ">\n" + inner + "\n</ScrapyardManifest>";
        }

        private ModFiles Read()
        {
            return ContentFileReader.Read(_files, _mod, _log);
        }

        private ContentMessage OnlyError()
        {
            var message = Assert.Single(_log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            return message;
        }

        [Fact]
        public void ModWithoutManifestIsIgnoredSilently()
        {
            _files.AddFile(_mod, "Scrapyard/Themes.xml", "<ScrapyardContent />");

            Assert.Null(Read());
            Assert.Empty(_log.Messages);
        }

        [Fact]
        public void ManifestOnlyModLoads()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<Pool Id=\"Sheds\" />"));

            var result = Read();

            Assert.Empty(_log.Messages);
            Assert.Equal("Scrap", result.Id);
            var file = Assert.Single(result.Files);
            Assert.Equal(Manifest, file.Key);
            Assert.Same(result.Manifest, file.Value);
            Assert.Equal("Sheds", file.Value.Pools[0].Id);
        }

        [Fact]
        public void ListedFilesAreReadInOrder()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/B.xml</File><File>Scrapyard\\A.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent><Pool Id=\"a\" /></ScrapyardContent>");
            _files.AddFile(_mod, "Scrapyard/B.xml", "<ScrapyardContent><Pool Id=\"b\" /></ScrapyardContent>");

            var result = Read();

            Assert.Empty(_log.Messages);
            Assert.Equal(new[] { Manifest, "Scrapyard/B.xml", "Scrapyard\\A.xml" }, result.Files.Select(f => f.Key));
            Assert.Equal("b", result.Files[1].Value.Pools[0].Id);
            Assert.Equal("a", result.Files[2].Value.Pools[0].Id);
        }

        [Fact]
        public void MissingListedFileIsAnErrorAndTheRestLoads()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/Gone.xml</File><File>Scrapyard/A.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent />");

            var result = Read();

            var message = OnlyError();
            Assert.Equal("Scrap", message.Mod);
            Assert.Equal("Scrapyard/Gone.xml", message.File);
            Assert.Contains("not found", message.Text);
            Assert.Equal(new[] { Manifest, "Scrapyard/A.xml" }, result.Files.Select(f => f.Key));
        }

        [Fact]
        public void FileListedTwiceIsReadOnceWithAWarning()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File><File>scrapyard\\a.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent />");

            var result = Read();

            var message = Assert.Single(_log.Messages);
            Assert.Equal(ContentSeverity.Warning, message.Severity);
            Assert.Contains("listed twice", message.Text);
            Assert.Equal(2, result.Files.Count);
        }

        [Fact]
        public void ListingTheManifestItselfIsAWarning()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/Manifest.xml</File>"));

            var result = Read();

            Assert.Contains("the manifest itself", Assert.Single(_log.Messages).Text);
            Assert.Single(result.Files);
        }

        [Theory]
        [InlineData("../Other/Scrapyard/A.xml")]
        [InlineData("Scrapyard\\..\\..\\A.xml")]
        [InlineData("C:\\A.xml")]
        [InlineData("/A.xml")]
        [InlineData("\\\\server\\share\\A.xml")]
        public void PathOutOfTheModIsAnError(string path)
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>" + path + "</File>"));
            // Even if the outside world would serve it:
            _files.AddFile(_mod, path, "<ScrapyardContent />");

            var result = Read();

            var message = OnlyError();
            Assert.Equal(path, message.File);
            Assert.Contains("inside the mod's folder", message.Text);
            Assert.Single(result.Files);
        }

        [Fact]
        public void EmptyFileEntryIsAnError()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>  </File>"));

            Read();

            Assert.Contains("empty <File>", OnlyError().Text);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  \n ")]
        public void EmptyFileIsAnError(string text)
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", text);

            var result = Read();

            var message = OnlyError();
            Assert.Equal("Scrapyard/A.xml", message.File);
            Assert.Contains("empty", message.Text);
            Assert.Single(result.Files);
        }

        [Fact]
        public void EmptyManifestIsAnError()
        {
            _files.AddFile(_mod, Manifest, "");

            Assert.True(Read().Unusable);
            var message = OnlyError();
            Assert.Equal("Mod Folder", message.Mod);
            Assert.Equal(Manifest, message.File);
        }

        [Fact]
        public void BrokenXmlIsAnErrorWithTheSerializersTextAndLine()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File><File>Scrapyard/B.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent>\n  <Pool Id=\"a\">\n  <Pool Id=\"b\" />\n</ScrapyardContent>");
            _files.AddFile(_mod, "Scrapyard/B.xml", "<ScrapyardContent />");

            var result = Read();

            var message = OnlyError();
            Assert.Equal("Scrapyard/A.xml", message.File);
            Assert.StartsWith("not valid XML: ", message.Text);
            Assert.Equal(4, message.Line);
            Assert.Equal(new[] { Manifest, "Scrapyard/B.xml" }, result.Files.Select(f => f.Key));
        }

        [Fact]
        public void BrokenManifestIsAnError()
        {
            _files.AddFile(_mod, Manifest, "<ScrapyardManifest SchemaVersion=\"1\" Id=\"Scrap\">");

            Assert.True(Read().Unusable);
            Assert.StartsWith("not valid XML: ", OnlyError().Text);
        }

        [Theory]
        [InlineData("<ScrapyardManifest SchemaVersion=\"1\" Id=\"X\" />", "<ScrapyardManifest>")]
        [InlineData("<Definitions />", "<Definitions>")]
        [InlineData("just some text", "none")]
        [InlineData("<!-- <ScrapyardContent /> -->\n<scrapyardcontent />", "<scrapyardcontent>")]
        public void WrongRootElementIsAnError(string text, string found)
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", text);

            var result = Read();

            var message = OnlyError();
            Assert.Contains("expected <ScrapyardContent>", message.Text);
            Assert.EndsWith("found " + found, message.Text);
            Assert.Single(result.Files);
        }

        [Fact]
        public void ContentFileAsManifestIsAnError()
        {
            _files.AddFile(_mod, Manifest, "<ScrapyardContent />");

            Assert.True(Read().Unusable);
            Assert.Contains("expected <ScrapyardManifest>", OnlyError().Text);
        }

        [Fact]
        public void RootAfterDeclarationAndCommentIsFound()
        {
            _files.AddFile(_mod, Manifest, "<?xml version=\"1.0\"?>\n<!-- <Other> first -->\n<ScrapyardManifest SchemaVersion=\"1\" Id=\"Scrap\" />");

            Assert.NotNull(Read());
            Assert.Empty(_log.Messages);
        }

        [Theory]
        [InlineData("SchemaVersion=\"1\"")]
        [InlineData("SchemaVersion=\"1\" Id=\"\"")]
        [InlineData("SchemaVersion=\"1\" Id=\"My Mod\"")]
        [InlineData("SchemaVersion=\"1\" Id=\"A/B\"")]
        public void MissingOrBadIdIsAnError(string attributes)
        {
            _files.AddFile(_mod, Manifest, ManifestText(attributes: attributes));

            Assert.True(Read().Unusable);
            var message = OnlyError();
            Assert.Equal("Mod Folder", message.Mod);
            Assert.Contains("needs an Id", message.Text);
        }

        [Theory]
        [InlineData("Id=\"Scrap\"")]
        [InlineData("SchemaVersion=\"2\" Id=\"Scrap\"")]
        [InlineData("SchemaVersion=\"1.0\" Id=\"Scrap\"")]
        [InlineData("SchemaVersion=\"\" Id=\"Scrap\"")]
        public void SchemaVersionOtherThan1IsAnError(string attributes)
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File>", attributes));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent />");

            Assert.True(Read().Unusable);
            var message = OnlyError();
            Assert.Equal("Scrap", message.Mod);
            Assert.Contains("SchemaVersion", message.Text);
        }

        [Fact]
        public void UnknownNamesAreReportedAndTheFileStillLoads()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File>\n<Pool Id=\"Sheds\" Wieght=\"2\" />"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent>\n  <Puddle />\n  <Pool Id=\"a\" />\n</ScrapyardContent>");

            var result = Read();

            Assert.Equal(2, _log.ErrorCount);
            Assert.Equal(Manifest, _log.Messages[0].File);
            Assert.Equal(4, _log.Messages[0].Line);
            Assert.Contains("Wieght", _log.Messages[0].Text);
            Assert.Equal("Scrapyard/A.xml", _log.Messages[1].File);
            Assert.Contains("Puddle", _log.Messages[1].Text);
            Assert.Equal("a", result.Files[1].Value.Pools[0].Id);
        }

        [Fact]
        public void FileOrDefaultsInAContentFileIsReported()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent><File>x.xml</File><Defaults Owner=\"SCRAP\" /></ScrapyardContent>");

            Read();

            Assert.Equal(2, _log.ErrorCount);
            Assert.Contains("<File> is not allowed in <ScrapyardContent>", _log.Messages[0].Text);
            Assert.Contains("<Defaults> is not allowed in <ScrapyardContent>", _log.Messages[1].Text);
        }

        [Fact]
        public void ExceptionFromReadIsAnErrorNotACrash()
        {
            var files = new ThrowingFiles(_files) { ThrowOnRead = "Scrapyard/A.xml" };
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File><File>Scrapyard/B.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent />");
            _files.AddFile(_mod, "Scrapyard/B.xml", "<ScrapyardContent />");

            var result = ContentFileReader.Read(files, _mod, _log);

            var message = OnlyError();
            Assert.Equal("Scrapyard/A.xml", message.File);
            Assert.Contains("can't be read: disk on fire", message.Text);
            Assert.Equal(2, result.Files.Count);
        }

        [Fact]
        public void ExceptionFromExistsIsAnErrorNotACrash()
        {
            var files = new ThrowingFiles(_files) { ThrowOnExists = Manifest };
            _files.AddFile(_mod, Manifest, ManifestText());

            Assert.True(ContentFileReader.Read(files, _mod, _log).Unusable);
            Assert.Contains("disk on fire", OnlyError().Text);
        }

        // Passes everything on, except for the paths set to fail.
        private sealed class ThrowingFiles : IContentFiles
        {
            private readonly IContentFiles _inner;

            public string ThrowOnRead;
            public string ThrowOnExists;

            public ThrowingFiles(IContentFiles inner)
            {
                _inner = inner;
            }

            public IList<ContentMod> Mods
            {
                get { return _inner.Mods; }
            }

            public bool Exists(ContentMod mod, string path)
            {
                if (path == ThrowOnExists)
                    throw new InvalidOperationException("disk on fire");
                return _inner.Exists(mod, path);
            }

            public string Read(ContentMod mod, string path)
            {
                if (path == ThrowOnRead)
                    throw new InvalidOperationException("disk on fire");
                return _inner.Read(mod, path);
            }

            public T FromXml<T>(string xml)
            {
                return _inner.FromXml<T>(xml);
            }
        }

        [Fact]
        public void AMistypedSchemaVersionOrIdNameIsNamed()
        {
            _files.AddFile(_mod, Manifest, "<ScrapyardManifest SchemaVersoin=\"1\" Id=\"Scrap\" />");

            Assert.True(ContentFileReader.Read(_files, _mod, _log).Unusable);
            Assert.Equal(2, _log.ErrorCount);
            Assert.Equal("unknown attribute 'SchemaVersoin'", _log.Messages[0].Text);
            Assert.StartsWith("SchemaVersion is missing", _log.Messages[1].Text);
        }

        [Fact]
        public void TheSameFileUnderTwoSpellingsIsReadOnce()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File><File>./Scrapyard//A.xml</File><File>Scrapyard\\.\\a.XML</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent><Pool Id=\"P\" /></ScrapyardContent>");

            ModFiles read = ContentFileReader.Read(_files, _mod, _log);

            Assert.Equal(2, read.Files.Count);
            Assert.Equal(2, _log.WarningCount);
            Assert.Equal(0, _log.ErrorCount);
        }

        [Fact]
        public void WhereUnknownNamesAreIsKeptPerFile()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File>Scrapyard/A.xml</File><Pool Id=\"M\" Wieght=\"1\" />"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent><Pool Id=\"P\" /><Pool Id=\"Q\"><Entry Reff=\"x\" /></Pool></ScrapyardContent>");

            ModFiles read = ContentFileReader.Read(_files, _mod, _log);

            Assert.Equal(new[] { "Pool[0]" }, read.UnknownNames[Manifest]);
            Assert.Equal(new[] { "Pool[1]/Entry[0]" }, read.UnknownNames["Scrapyard/A.xml"]);
        }

        [Fact]
        public void AFileElementWithAnUnknownNameIsNotRead()
        {
            _files.AddFile(_mod, Manifest, ManifestText("<File Kind=\"x\">Scrapyard/A.xml</File><File>Scrapyard/B.xml</File>"));
            _files.AddFile(_mod, "Scrapyard/A.xml", "<ScrapyardContent><Pool Id=\"A\" /></ScrapyardContent>");
            _files.AddFile(_mod, "Scrapyard/B.xml", "<ScrapyardContent><Pool Id=\"B\" /></ScrapyardContent>");

            ModFiles read = ContentFileReader.Read(_files, _mod, _log);

            Assert.EndsWith("unknown attribute 'Kind'. The file is not read", TestContent.OnlyError(_log).Text);
            Assert.Equal(new[] { Manifest, "Scrapyard/B.xml" }, read.Files.Select(f => f.Key));
        }
    }
}
