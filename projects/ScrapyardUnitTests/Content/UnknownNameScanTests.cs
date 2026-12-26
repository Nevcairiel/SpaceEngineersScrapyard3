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
                case "Root": return new KnownElement { Attributes = new[] { "Id" }, Children = new[] { "Pool", "Note" }, Repeatable = new[] { "Pool" } };
                case "Pool": return new KnownElement { Attributes = new[] { "Id", "Weight" }, Children = new[] { "Entry" }, Repeatable = new[] { "Entry" } };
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
        public void ElementWrittenTwiceWhereOneIsAllowedIsReported()
        {
            var log = Scan("<Root>\n  <Note>a</Note>\n  <Pool /><Pool />\n  <Note>b</Note>\n</Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal(4, message.Line);
            Assert.Contains("<Note> appears more than once in <Root>", message.Text);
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
        public void OnlyTheSchemaInstanceAttributesThatExistAreIgnored()
        {
            var log = Scan("<Root xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:schemaLocation=\"urn:x x.xsd\">"
                + "<Pool xsi:type=\"T\" xsi:nil=\"false\" /><Pool Id=\"a\" xsi:Weight=\"5\" /></Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal("a", message.Id);
            Assert.Contains("unknown attribute 'xsi:Weight'", message.Text);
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

        private static System.Collections.Generic.HashSet<string> Paths(string xml)
        {
            return UnknownNameScan.Run(xml, Known, "Mod", "Scrapyard/File.xml", new ContentLog());
        }

        [Fact]
        public void ThePathOfEachProblemIsReturned()
        {
            var paths = Paths("<Root>"
                + "<Pool Id=\"a\" />"
                + "<Note>x</Note>"
                + "<Pool Id=\"b\" Colour=\"red\"><Entry Ref=\"x\" /><Entry Ref=\"y\" Wieght=\"1\" /></Pool>"
                + "<Pool Id=\"c\"><Drop /></Pool>"
                + "<Pool Id=\"d\"><Entry Ref=\"z\"><Pool /></Entry></Pool>"
                + "</Root>");

            // Counted per name among the children of one parent, from 0.
            Assert.Equal(new[] { "Pool[1]", "Pool[1]/Entry[1]", "Pool[2]", "Pool[3]/Entry[0]" }, paths.OrderBy(p => p));
        }

        [Fact]
        public void AProblemDirectlyInTheRootHasNoPath()
        {
            // Only the mark that something in the root is not read.
            Assert.Equal(new[] { UnknownNameScan.InRoot }, Paths("<Root Colour=\"red\"><Puddle /><Entry /></Root>"));
            Assert.Empty(Paths("<Root><Pool Id=\"a\" /></Root>"));
        }

        [Fact]
        public void AnElementWrittenTwiceWhereOneIsAllowedGivesThePathOfTheFirst()
        {
            Assert.Equal(new[] { "Note[0]" }, Paths("<Root><Note>a</Note><Pool /><Note>b</Note></Root>"));
        }

        [Fact]
        public void AProblemInsideADefinitionSaysThatItIsNotUsedAndNamesIt()
        {
            var log = Scan("<Root Colour=\"red\"><Pool Id=\"Sheds\"><Drop /></Pool></Root>");

            Assert.Equal(2, log.ErrorCount);
            Assert.Equal("unknown attribute 'Colour'", log.Messages[0].Text);
            Assert.Equal("unknown element <Drop> in <Pool>" + UnknownNameScan.NotUsed, log.Messages[1].Text);
            Assert.Equal("Pool", log.Messages[1].Kind);
            Assert.Equal("Sheds", log.Messages[1].Id);
        }

        [Theory]
        [InlineData("<Root><Pool Id = \"a\" Weight\n=\n'2' /></Root>")]
        [InlineData("<Root><Pool Id=\"a\"  ></Pool ></Root >")]
        [InlineData("<Root><Pool Id=\"a\"\n/></Root>")]
        [InlineData("<Root><?pi <Puddle> ?><Pool Id=\"a > b\" /><!DOCTYPE x></Root>")]
        public void LegalButUnusualXmlGivesNoMessage(string xml)
        {
            Assert.Empty(Scan(xml).Messages);
        }

        [Fact]
        public void AnAttributeAfterAValueOverSeveralLinesHasTheRightLine()
        {
            var log = Scan("<Root>\n<Pool Id=\"a\nb\nc\"\n   Colour=\"red\" />\n</Root>");

            Assert.Equal(5, Assert.Single(log.Messages).Line);
        }

        [Fact]
        public void ACDataSectionIsText()
        {
            var log = Scan("<Root>\n<Pool Id=\"b\">\n<![CDATA[x]]></Pool></Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal("text is written in <Pool>, which takes none" + UnknownNameScan.NotUsed, message.Text);
            Assert.Equal(3, message.Line);
        }

        [Theory]
        [InlineData("First.\n<!-- note -->\nSecond.", 4)]
        [InlineData("One <?pi?> two", 2)]
        [InlineData("One\n<!-- note --><![CDATA[two]]>", 3)]
        [InlineData("<![CDATA[one]]>\n<!-- note -->\ntwo", 4)]
        public void TextSplitByACommentIsReported(string text, int line)
        {
            var log = Scan("<Root>\n<Note>" + text + "</Note></Root>");

            var message = Assert.Single(log.Messages);
            Assert.StartsWith("the text in <Note> is split by a comment, and only its last piece would be read. Write the text in one piece", message.Text);
            Assert.Equal(line, message.Line);
        }

        [Theory]
        [InlineData("<!-- note -->\nAll of it.")]
        [InlineData("All of it.<!-- note -->")]
        [InlineData("<![CDATA[a <b> c]]>")]
        [InlineData("<![CDATA[a <b> c]]> and more")]
        [InlineData("One <![CDATA[two]]><![CDATA[three]]> four<!-- note -->")]
        public void TextInOnePieceIsFine(string text)
        {
            Assert.Empty(Scan("<Root><Note>" + text + "</Note></Root>").Messages);
        }

        [Fact]
        public void TextInAnElementThatTakesNoneIsReportedOnce()
        {
            var log = Scan("<Root>\n<Pool Id=\"Sheds\">\n  some text\n  <Entry Ref=\"x\" />more\n</Pool>\n<Note>fine here</Note>\n<Pool Id=\"b\"><![CDATA[]]><!-- a comment --></Pool></Root>");

            var message = Assert.Single(log.Messages);
            Assert.Equal("text is written in <Pool>, which takes none" + UnknownNameScan.NotUsed, message.Text);
            Assert.Equal("Sheds", message.Id);
            Assert.Equal(3, message.Line);
            Assert.Equal(new[] { "Pool[0]" }, Paths("<Root><Pool Id=\"a\">x</Pool><Pool Id=\"b\" /></Root>"));
        }

        [Fact]
        public void TextInsideAnUnknownElementIsNotReportedAgain()
        {
            Assert.Single(Scan("<Root><Puddle>wet<Drop>x</Drop></Puddle></Root>").Messages);
        }

        [Fact]
        public void AnInnerElementWithItsOwnNamespaceIsReportedAndNotCounted()
        {
            // The game's reader leaves such an element out, so the next one is the first in its list.
            const string xml = "<Root xmlns:xsi=\"urn:a\"><Pool xmlns=\"urn:x\" Id=\"a\"><Drop /></Pool><Pool Id=\"b\" Colour=\"red\" /><Pool Id=\"c\" /></Root>";
            var log = Scan(xml);

            Assert.Equal(2, log.ErrorCount);
            Assert.Equal("<Pool> has an xmlns of its own, so it is not read; take the xmlns away", log.Messages[0].Text);
            Assert.Equal(new[] { UnknownNameScan.InRoot, "Pool[0]" }, Paths(xml).OrderBy(p => p));
        }

        [Fact]
        public void AMessageInsideADefinitionNamesTheDefinition()
        {
            var log = Scan("<Root><Pool Id=\"Sheds\"><Entry Ref=\"x\" Wieght=\"1\" /></Pool><Pool Colour=\"red\" /></Root>");

            Assert.Equal(2, log.ErrorCount);
            Assert.Equal("Pool", log.Messages[0].Kind);
            Assert.Equal("Sheds", log.Messages[0].Id);
            Assert.Equal("<Entry>: unknown attribute 'Wieght'. The entry is left out, with the structure if it defines one", log.Messages[0].Text);
            Assert.Equal("unknown attribute 'Colour'" + UnknownNameScan.NotUsed, log.Messages[1].Text);
        }

        [Fact]
        public void AnEmptyXmlnsIsNoNamespace()
        {
            // The game's reader takes the element as usual, so it keeps its place in the list.
            Assert.Equal(new[] { "Pool[1]" }, Paths("<Root><Pool xmlns=\"\" Id=\"a\" /><Pool Id=\"b\" Colour=\"red\" /></Root>"));
        }

        [Fact]
        public void AnElementWithItsOwnNamespaceCostsWhatItIsWrittenIn()
        {
            Assert.Equal(new[] { "Pool[0]" }, Paths("<Root><Pool Id=\"a\"><Entry xmlns=\"urn:x\" Ref=\"x\" /></Pool></Root>"));
        }
    }
}
