using Scrapyard.Engine.Settings;
using Xunit;
using static Scrapyard.UnitTests.Settings.SettingsDisk;

namespace Scrapyard.UnitTests.Settings
{
    public class SettingsEditTests
    {
        private const string Root = "<ScrapyardSettings Version=\"1\">";
        private const string End = "</ScrapyardSettings>";
        private const string Slot = "<!-- <SamplesPerTick>500</SamplesPerTick> -->";
        private const string Element = "<SamplesPerTick>497</SamplesPerTick>";
        private const string Budget = "Spawn.SamplesPerTick";

        [Fact]
        public void ReplaceOnlyTheScalarAndRetainItsXmlWhitespaceAndOriginalBytes()
        {
            string original = "\ufeff<?xml version='1.0' encoding='utf-8'?>\r\n" + Root +
                "<!-- Épave &amp; 🚀 -->\n<Director>\r\n\t<SpawnChancePerTrigger> \n0.40\t </SpawnChancePerTrigger>\n" +
                "<MinGridClearance>  0900 </MinGridClearance></Director>" + End + "<?ok test?>\r\n";
            var disk = new SettingsDisk(original);
            Assert.Contains("already", disk.Run("Director.SpawnChancePerTrigger 0.4"));
            Assert.Equal(original, disk.Text);
            Assert.DoesNotContain("open " + Main, disk.Calls);
            disk.Run("Director.SpawnChancePerTrigger 0.5");
            disk.Run("Director.MinGridClearance 1e3");
            Assert.Equal(original.Replace("0.40", "0.5").Replace("0900", "1000"), disk.Text);
            Assert.True(disk.Service.File.Bom);
        }

        [Theory]
        [InlineData("<ScrapyardSettings Version='1'/>")]
        [InlineData("<ScrapyardSettings Version='1' />")]
        [InlineData(Root + End)]
        [InlineData(Root + "<Spawn/>" + End)]
        [InlineData(Root + "<Spawn></Spawn>" + End)]
        [InlineData(Root + "<Director>" + Slot + "</Director>" + End)]
        [InlineData(Root + "<Spawn><!-- a <SamplesPerTick>500</SamplesPerTick> --><?sample <SamplesPerTick>500</SamplesPerTick>?></Spawn>" + End)]
        public void AppendDocumentedSettingOnceAndReuseItsSlot(string xml)
        {
            var disk = new SettingsDisk(xml);
            string reply = disk.Run(Budget + " 497");
            Assert.Contains("-> 497", reply);
            string first = disk.Text;
            Assert.Contains(SettingsCatalogue.Find(Budget).Description, first);
            Assert.Contains(Element + "\n", first);
            Assert.Contains("-> 500", disk.Run("reset " + Budget));
            Assert.Equal(first.Replace(Element, Slot), disk.Text);
            disk.Run(Budget + " 497");
            Assert.Equal(first, disk.Text);
        }

        [Fact]
        public void MatchNearbyIndentAndNewlinesWithoutChangingTheRest()
        {
            string xml = Root + "\n\t<Spawn>\r\n\t\t<BlocksPerTick>22</BlocksPerTick>\r\n\t</Spawn>\n" + End;
            var disk = new SettingsDisk(xml);
            disk.Run(Budget + " 497");
            Assert.Contains("\r\n\t\t<!-- ", disk.Text);
            Assert.EndsWith("\r\n\t\t" + Element + "\r\n\t</Spawn>\n" + End, disk.Text);
            Assert.StartsWith(xml.Substring(0, xml.IndexOf("\t</Spawn>")), disk.Text);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DuplicateMatchingExamplesCannotReceiveAWriteOrReset(bool active)
        {
            var disk = new SettingsDisk(Root + "<Spawn>" + Slot + (active ? Element : "") + Slot + "</Spawn>" + End);
            Assert.Contains("Keep one example", disk.Run(active ? "reset " + Budget : Budget + " 497"));
            Assert.Empty(disk.Calls);
            if (active) Assert.Contains("-> 498", disk.Run(Budget + " 498"));
        }

        [Fact]
        public void HandAddedOverrideBesideAnExampleResetsByRemovingOnlyTheElement()
        {
            string xml = Root + "<Spawn>" + Slot + "\n  " + Element + "<!-- keep -->\n</Spawn>" + End;
            var disk = new SettingsDisk(xml);
            disk.Run(Budget + " 498");
            Assert.Equal(xml.Replace("497", "498"), disk.Text);
            disk.Run("reset " + Budget);
            Assert.Equal(xml.Replace(Element, ""), disk.Text);
            disk.Run(Budget + " 497");
            Assert.Equal(xml.Replace(Element, "").Replace(Slot, Element), disk.Text);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void ByteLimitIncludesBomAndMultibyteCharacters(int extra)
        {
            string xml = "\ufeff" + Root + "<Spawn>" + Element + "</Spawn><!-- É -->" + End;
            string original = xml.PadRight(xml.Length + SettingsFile.MaxBytes - Bytes(xml).Length - 1 + extra);
            var disk = new SettingsDisk(original);
            string result = disk.Run(Budget + " 1000");
            if (extra == 0)
            {
                Assert.Contains("-> 1000", result);
                Assert.Equal(SettingsFile.MaxBytes, disk.Files[Main].Length);
            }
            else
            {
                Assert.Contains("64 KiB", result);
                Assert.Equal(original, disk.Text);
                Assert.Empty(disk.Calls);
            }
        }
    }
}
