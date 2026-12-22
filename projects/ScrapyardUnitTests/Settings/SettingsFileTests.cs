using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Settings
{
    public class SettingsFileTests
    {
        private const string Root = "<ScrapyardSettings Version='1'>";
        private const string End = "</ScrapyardSettings>";
        private const string Debug = "<Logging><Debug>true</Debug></Logging>";
        private const string Valid = Root + "\r\n<!-- Épave -->" + Debug + End;
        private byte[] _stored;
        private int _checks, _opens, _writes;
        private string _fault;

        private bool Exists()
        {
            _checks++;
            if (_fault == "exists" + _checks) throw new IOException("private path");
            if (_checks == 2 && _fault == "recheck-open") return true;
            if (_checks == 2 && _fault == "appeared") _stored = Encoding.UTF8.GetBytes(Valid);
            // Seen, then neither opened nor found again: still never a reason to write defaults.
            if (_fault == "lost") return _checks == 1;
            return _fault == "hidden" ? false : _fault == "vanished" || _stored != null;
        }

        private sealed class BrokenReader : BinaryReader
        {
            private readonly bool _close;
            public BrokenReader(bool close) : base(new MemoryStream()) => _close = close;
            public override byte[] ReadBytes(int count) =>
                _close ? Encoding.UTF8.GetBytes(Valid) : throw new FileNotFoundException();

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (_close) throw new IOException();
            }
        }

        private BinaryReader Open()
        {
            _opens++;
            if (_fault == "null") return null;
            if (_fault == "open" || (_fault == "verify" && _opens == 2)) throw new IOException();
            if (_fault == "read" || _fault == "close") return new BrokenReader(_fault == "close");
            if (_stored == null) throw new FileNotFoundException();
            return new BinaryReader(new MemoryStream(_stored));
        }

        private sealed class Writer : BinaryWriter
        {
            private readonly SettingsFileTests _store;
            public Writer(SettingsFileTests store) : base(new MemoryStream()) => _store = store;
            public override void Write(byte[] bytes)
            {
                if (_store._fault == "write") throw new IOException();
                base.Write(bytes);
            }

            protected override void Dispose(bool disposing)
            {
                var bytes = ((MemoryStream)BaseStream).ToArray();
                base.Dispose(disposing);
                if (_store._fault == "partial") Array.Resize(ref bytes, 10);
                if (_store._fault == "wrong") bytes[0]++;
                _store._stored = bytes;
                if (_store._fault == "flush") throw new IOException();
            }
        }

        private BinaryWriter Create()
        {
            _writes++;
            if (_fault == "create") throw new IOException();
            return new Writer(this);
        }

        private SettingsFile Load() => SettingsFile.Load(Exists, Open, Create, FakeContentFiles.Deserialize<SettingsRoot>);

        [Fact]
        public void CreatesOnceAndUsesVerifiedBytesForTheSnapshot()
        {
            var first = Load();
            Assert.True(first.Created);
            Assert.False(first.Bom);
            Assert.Equal(2, _checks);
            Assert.Equal(2, _opens);
            Assert.Equal(Encoding.UTF8.GetBytes(SettingsTemplate.Render()), _stored);
            Assert.Equal(_stored, first.Bytes);
            Assert.Equal(0, first.Overrides);
            Assert.True(first.Resolution.CanWrite);
            Assert.False(first.Resolution.Missing);
            Assert.Empty(first.Resolution.Log.Messages);
            var second = Load();
            Assert.False(second.Created);
            Assert.NotSame(first.Resolution.Values, second.Resolution.Values);
            Assert.Equal(first.Bytes, second.Bytes);
            Assert.Equal(1, _writes);
        }

        [Theory]
        [InlineData("hidden")]
        [InlineData("appeared")]
        public void ReadsAnExistingFileEvenIfFirstCheckSaidMissing(string fault)
        {
            _fault = fault;
            if (fault == "hidden") _stored = Encoding.UTF8.GetBytes(Valid);
            var file = Load();
            Assert.Equal(Valid, file.Text);
            Assert.True(file.Resolution.Values.Debug);
            Assert.False(file.Created);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData("vanished", 0)]
        [InlineData("lost", 0)]
        [InlineData("exists1", 0)]
        [InlineData("exists2", 0)]
        [InlineData("recheck-open", 0)]
        [InlineData("open", 0)]
        [InlineData("null", 0)]
        [InlineData("read", 0)]
        [InlineData("close", 0)]
        [InlineData("create", 1)]
        [InlineData("write", 1)]
        [InlineData("flush", 1)]
        [InlineData("partial", 1)]
        [InlineData("wrong", 1)]
        [InlineData("verify", 1)]
        public void FailuresBlockWritesAndNeverRetry(string fault, int writes)
        {
            _fault = fault;
            var file = Load();
            Assert.Equal(writes, _writes);
            Assert.False(file.Created);
            Assert.False(file.Resolution.CanWrite);
            Assert.False(file.Resolution.Missing);
            Assert.False(file.Resolution.Values.Debug);
            Assert.DoesNotContain("private path", Assert.Single(file.Resolution.Log.Messages).Text);
            if (_stored == null) return;
            _fault = null;
            Load();
            Assert.Equal(writes, _writes);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void KeepsBytesAndCrLfAcrossLoadsAndUsesOnlyExplicitValues(bool bom)
        {
            string xml = "<?xml version='1.0' encoding='uTf-8'?>" + Valid.Replace(End,
                "<Spawn><SamplesPerTick>500</SamplesPerTick></Spawn>" + End + "<!-- end -->");
            _stored = Encoding.UTF8.GetBytes((bom ? "\ufeff" : "") + xml);
            var file = Load();
            Assert.Equal(xml, file.Text);
            Assert.Equal(bom, file.Bom);
            Assert.Equal(_stored, file.Bytes);
            Assert.Equal(2, file.Overrides);
            Assert.True(file.Resolution.Values.Debug);
            Assert.Equal(SettingSource.WorldFile, file.Resolution.SourceOf(SettingsCatalogue.Find("Spawn.SamplesPerTick")));
            Assert.Equal(SettingSource.BuiltIn, file.Resolution.SourceOf(SettingsCatalogue.Find("Spawn.BlocksPerTick")));
            _stored = Encoding.UTF8.GetBytes(Root + End);
            Assert.False(Load().Resolution.Values.Debug);
            Assert.Equal(0, _writes);
        }

        [Fact]
        public void PartialErrorsPreserveIndependentOverridesAndTheUneditedFile()
        {
            _stored = Encoding.UTF8.GetBytes(Root + Debug + "<Signals><VisibleSeconds>20</VisibleSeconds>" +
                "<IntervalSeconds>8</IntervalSeconds><Enabled>bad</Enabled></Signals>" + End);
            var file = Load();
            Assert.Equal(1, file.Overrides);
            Assert.True(file.Resolution.Values.Debug);
            Assert.Equal(15, file.Resolution.Values.Signals.IntervalSeconds);
            Assert.Equal(3, file.Resolution.Values.Signals.VisibleSeconds);
            Assert.Equal(1, file.Resolution.Log.ErrorCount);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData("\ufeff\ufeff", "")]
        [InlineData("", "\u00a0")]
        [InlineData("", "\u00a0<!-- tail -->")]
        public void OnlyOneLeadingBomAndXmlWhitespaceAroundTheDocument(string prefix, string suffix)
        {
            _stored = Encoding.UTF8.GetBytes(prefix + Valid + suffix);
            var file = Load();
            Assert.False(file.Resolution.CanWrite);
            Assert.Equal(0, file.Overrides);
            Assert.Equal(0, _writes);
        }

        [Fact]
        public void RefusesUnreadableBytesAndDocumentsWithoutReplacement()
        {
            foreach (var bytes in new[] {
                new byte[0], Encoding.UTF8.GetBytes(" \r\n"), Encoding.UTF8.GetPreamble(),
                Encoding.UTF8.GetBytes(Root), Encoding.UTF8.GetBytes(Valid.Replace("'1'", "'2'")),
                Encoding.Unicode.GetBytes(Valid), Encoding.UTF8.GetBytes("<?xml version='1.0' encoding='UTF-16'?>" + Valid),
                Encoding.UTF8.GetBytes(Root + "<!--").Concat(new byte[] { 0xc3, 0x28 })
                    .Concat(Encoding.UTF8.GetBytes("-->" + Debug + End)).ToArray()
            })
            {
                _stored = bytes;
                var file = Load();
                Assert.False(file.Resolution.CanWrite);
                Assert.False(file.Resolution.Missing);
                Assert.Equal(1, file.Resolution.Log.ErrorCount);
                Assert.Equal(0, file.Overrides);
                Assert.Equal(0, _writes);
            }
        }

        [Fact]
        public void ByteLimitIncludesBomAndRejectsAnOtherwiseValidPrefix()
        {
            _stored = Encoding.UTF8.GetBytes(("\ufeff" + Root + Debug + End).PadRight(SettingsFile.MaxBytes - 2));
            Assert.True(Load().Resolution.Values.Debug);
            _stored = _stored.Concat(new byte[] { 32 }).ToArray();
            Assert.False(Load().Resolution.CanWrite);
            Assert.Equal(0, _writes);
        }

        [Theory]
        [InlineData("<!--", true)]
        [InlineData("<!--", false)]
        [InlineData("<?", true)]
        [InlineData("<?", false)]
        public void RefusesRepeatedOpenersAtLimitPromptly(string opener, bool leading)
        {
            _stored = Encoding.UTF8.GetBytes(Valid);
            Load();
            string xml = Root + Debug + End;
            int n = SettingsFile.MaxBytes - xml.Length;
            string bad = string.Concat(Enumerable.Repeat(opener, n / opener.Length)).PadRight(n);
            _stored = Encoding.UTF8.GetBytes(leading ? bad + xml : xml + bad);
            var clock = Stopwatch.StartNew();
            var file = Load();
            clock.Stop();
            Assert.False(file.Resolution.CanWrite);
            Assert.Equal(1, file.Resolution.Log.ErrorCount);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), clock.Elapsed.ToString());
        }
    }
}
