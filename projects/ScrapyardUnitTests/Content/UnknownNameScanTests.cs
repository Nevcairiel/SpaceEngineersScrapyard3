using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Xml;
using Xunit;

namespace Scrapyard.UnitTests.Content
{
    public class UnknownNameScanTests
    {
        // A small schema of its own, so these tests don't change when the real one grows.
        private static KnownElement Known(string name)
        {
            switch (name)
            {
                case "Root": return new KnownElement { Attributes = new[] { "Id" }, Children = new[] { "Pool", "Note" } };
                case "Pool": return new KnownElement { Attributes = new[] { "Id", "Weight" }, Children = new[] { "Entry" } };
                case "Entry": return new KnownElement { Attributes = new[] { "Ref", "Weight" } };
                case "Note": return new KnownElement { HasText = true };
                default: return null;
            }
        }

        private static ContentLog Scan(string xml)
        {
            var log = new ContentLog();
            UnknownNameScan.Run(xml, Known, "Mod", "Scrapyard/File.xml", log);
            return log;
        }

        [Fact]
        public void KnownNamesGiveNoMessage()
        {
            var log = Scan("<?xml version=\"1.0\"?>\n<Root Id=\"a\">\n  <Pool Id=\"Sheds\" Weight=\"2\">\n    <Entry Ref=\"x\" />\n  </Pool>\n  <Note>text</Note>\n</Root>");

            Assert.Empty(log.Messages);
        }

        [Fact]
        public void UnknownAttributeIsReportedWithItsLine()
        {
            var log = Scan("<Root>\n  <Note>a</Note>\n  <Pool Id=\"Sheds\" Wieght=\"5\">\n  </Pool>\n</Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal(ContentSeverity.Error, message.Severity);
            Assert.Equal(3, message.Line);
            Assert.Equal("Pool", message.Kind);
            Assert.Equal("Sheds", message.Id);
            Assert.Contains("Wieght", message.Text);
            Assert.Equal("Mod", message.Mod);
            Assert.Equal("Scrapyard/File.xml", message.File);
        }

        [Fact]
        public void AttributeOnALaterLineOfATagGetsThatLine()
        {
            var log = Scan("<Root>\n  <Pool Id=\"Sheds\"\n        Wieght=\"5\" />\n</Root>");

            Assert.Equal(3, Assert.Single(log.Messages).Line);
        }

        [Fact]
        public void EveryUnknownAttributeOfATagIsReported()
        {
            var log = Scan("<Root><Pool Wieght=\"5\" Colour=\"red\" /></Root>");

            Assert.Equal(2, log.ErrorCount);
        }

        [Fact]
        public void UnknownElementIsReportedOnce()
        {
            var log = Scan("<Root>\n  <Puddle Depth=\"1\">\n    <Drop Size=\"2\"><Puddle /></Drop>\n  </Puddle>\n  <Pool Id=\"a\" />\n</Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal(2, message.Line);
            Assert.Contains("unknown element <Puddle>", message.Text);
            Assert.Contains("<Root>", message.Text);
        }

        [Fact]
        public void ScanGoesOnAfterAnUnknownElement()
        {
            var log = Scan("<Root><Puddle><Drop /></Puddle><Pool Wieght=\"1\" /></Root>");

            Assert.Equal(2, log.ErrorCount);
            Assert.Contains("Wieght", log.Messages[1].Text);
        }

        [Fact]
        public void KnownElementInTheWrongParentIsReported()
        {
            var log = Scan("<Root><Entry Ref=\"x\" /></Root>");

            var message = Assert.Single(log.Messages);
            Assert.Contains("<Entry> is not allowed in <Root>", message.Text);
        }

        [Fact]
        public void UnknownRootIsReported()
        {
            var log = Scan("<Wrong><Pool /></Wrong>");

            Assert.Contains("unknown element <Wrong>", Assert.Single(log.Messages).Text);
        }

        [Fact]
        public void CommentsAndCDataAreIgnored()
        {
            var log = Scan("<Root>\n<!-- <Wrong a=\"1\"> -->\n<Note><![CDATA[ <Wrong b=\"2\"> ]]></Note>\n</Root>");

            Assert.Empty(log.Messages);
        }

        [Fact]
        public void AttributeValuesMayContainAngleBrackets()
        {
            var log = Scan("<Root Id=\"a > b\"><Pool Id=\"<x>\" /></Root>");

            Assert.Empty(log.Messages);
        }

        [Fact]
        public void SingleQuotedAttributesWork()
        {
            var log = Scan("<Root><Pool Id='a' Wieght='5' /></Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal("a", message.Id);
            Assert.Contains("Wieght", message.Text);
        }

        [Fact]
        public void NamespaceAttributesAreIgnored()
        {
            var log = Scan("<Root xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"x.xsd\" xmlns=\"urn:x\" />");

            Assert.Empty(log.Messages);
        }

        [Fact]
        public void NamesAreCaseSensitive()
        {
            var log = Scan("<Root><Pool weight=\"1\" /><pool /></Root>");

            Assert.Equal(2, log.ErrorCount);
            Assert.Contains("weight", log.Messages[0].Text);
            Assert.Contains("<pool>", log.Messages[1].Text);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not xml at all")]
        [InlineData("<Root><Pool Id=\"a\"")]
        [InlineData("</Pool></Root></Root>")]
        [InlineData("<Root><Pool></Root>")]
        [InlineData("<<<>>> <Root Id=> <Pool Id=\"unterminated />")]
        public void MalformedTextDoesNotThrow(string xml)
        {
            Scan(xml);
        }

        [Fact]
        public void TheRealTableKnowsTheManifest()
        {
            var log = new ContentLog();
            UnknownNameScan.Run("<ScrapyardManifest SchemaVersion=\"1\" Id=\"X\"><File>a.xml</File></ScrapyardManifest>", "Mod", "f", log);
            UnknownNameScan.Run("<ScrapyardManifest Idd=\"X\" />", "Mod", "f", log);

            Assert.Contains("Idd", Assert.Single(log.Messages).Text);
            Assert.Null(KnownNames.Find("Nope"));
            Assert.True(KnownNames.Find("File").HasText);
            Assert.Empty(KnownNames.Find("ScrapyardContent").Children.ToList());
        }
    }
}
