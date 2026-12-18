using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Reports;
using Xunit;

namespace Scrapyard.UnitTests.Reports
{
    public class SessionLogTests
    {
        private readonly Dictionary<string, MemoryStream> _files = new Dictionary<string, MemoryStream>();
        private readonly List<string> _game = new List<string>();

        private SessionLog Start()
        {
            return new SessionLog(_game.Add, _files.ContainsKey,
                path => _files.TryGetValue(path, out var file) ? new BinaryReader(new MemoryStream(file.ToArray())) : throw new FileNotFoundException(),
                path => new BinaryWriter(_files[path] = new MemoryStream()), DateTime.UtcNow);
        }

        private string Text(string name) => Encoding.UTF8.GetString(_files[name].ToArray());

        [Fact]
        public void TwoSessionsSurviveRotationAndShutdown()
        {
            using (var log = Start())
            {
                Assert.Equal(SessionLog.A, log.Name);
                log.Service("Scrapyard: director: quiet");
                log.Important("Scrapyard: error: first");
                log.Debug = true;
                log.Service("Scrapyard: director: verbose");
                log.Update(300);
                log.Debug = false;
                Assert.DoesNotContain("quiet", Text(log.Name));
                Assert.Contains("verbose", Text(log.Name));
                Assert.Single(_game);
            }
            Assert.False(_files[SessionLog.A].CanWrite);
            using (var second = Start()) second.Important("second");
            Assert.Contains("first", Text(SessionLog.A));
            using (var third = Start()) third.Important("third");
            Assert.Contains("second", Text(SessionLog.B));
            Assert.Contains("third", Text(SessionLog.A));
            Assert.DoesNotContain("first", Text(SessionLog.A));
            Assert.Equal(2, _files.Count);
        }

        [Fact]
        public void TornHeaderCannotDestroyTheGoodPeer()
        {
            using (var first = Start()) first.Important("keep");
            _files[SessionLog.B] = new MemoryStream(new byte[] { 1 });
            using (var next = Start()) Assert.Equal(SessionLog.B, next.Name);
            Assert.Contains("keep", Text(SessionLog.A));
        }

        [Fact]
        public void InvalidStartTimeDoesNotSupersedeTheLastValidHeader()
        {
            using (var first = Start()) first.Important("keep");
            _files[SessionLog.B] = new MemoryStream(Encoding.UTF8.GetBytes("Scrapyard log 999 incomplete\n"));
            using (var next = Start()) Assert.Equal(SessionLog.B, next.Name);
            Assert.Contains("keep", Text(SessionLog.A));
        }

        [Fact]
        public void FullLogReservesErrorsAndNeverReopens()
        {
            using (var log = Start())
            {
                log.Debug = true;
                string row = new string('x', 9000);
                for (int i = 0; i < 500; i++) log.Service(row);
                Assert.True(log.Omitted > 0);
                log.Service("Scrapyard: error: survived");
                Assert.Contains("survived", Text(log.Name));
                for (int i = 0; i < 100; i++) log.Service("Scrapyard: error: " + row);
                Assert.True(log.Bytes <= SessionLog.Limit);
                Assert.Single(_game, s => s.StartsWith("Scrapyard: warning:"));
                Assert.Single(_files);
            }
        }

        private sealed class Broken : MemoryStream
        {
            public string Failure;
            public int Flushes;
            public override void Flush()
            {
                if (Failure == "flush") throw new IOException();
                Flushes++;
                base.Flush();
            }
            public override void Write(byte[] buffer, int offset, int count)
            {
                if (Failure == "write") throw new IOException();
                base.Write(buffer, offset, count);
            }
            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (Failure == "close") throw new IOException();
            }
        }

        [Theory]
        [InlineData("read")]
        [InlineData("open")]
        [InlineData("write")]
        [InlineData("flush")]
        [InlineData("close")]
        public void FaultsStayLocalAndReportOnce(string fault)
        {
            var stream = new Broken();
            var log = new SessionLog(_game.Add, _ => false,
                _ => fault == "read" ? throw new IOException() : throw new FileNotFoundException(),
                _ => fault == "open" ? throw new IOException() : new BinaryWriter(stream), DateTime.UtcNow);
            stream.Failure = fault;
            log.Important("Scrapyard: error: visible");
            log.Update(600);
            log.Dispose();
            log.Dispose();
            Assert.NotNull(log.Problem);
            Assert.Single(_game, s => s.StartsWith("Scrapyard: warning:"));
            Assert.Contains("Scrapyard: error: visible", _game);
        }

        // A log whose slots are both absent, writing into the stream.
        private SessionLog Start(Broken stream)
        {
            return new SessionLog(_game.Add, _ => false, _ => throw new FileNotFoundException(), _ => new BinaryWriter(stream), DateTime.UtcNow);
        }

        private static MemoryStream Header(string generation)
        {
            return new MemoryStream(Encoding.UTF8.GetBytes("Scrapyard log " + generation + " 2026-12-18T10:00:00.0000000Z\n"));
        }

        [Theory]
        [InlineData("3", "3")]
        [InlineData("torn", "torn")]
        [InlineData("2", "9223372036854775807")]
        [InlineData("9223372036854775807", "torn")]
        public void SlotsThatCannotBeOrderedDisableTheLogAndTouchNeither(string a, string b)
        {
            _files[SessionLog.A] = a == "torn" ? new MemoryStream(new byte[] { 1 }) : Header(a);
            _files[SessionLog.B] = b == "torn" ? new MemoryStream(new byte[] { 1 }) : Header(b);
            bool opened = false;
            var log = new SessionLog(_game.Add, _files.ContainsKey, path => new BinaryReader(new MemoryStream(_files[path].ToArray())),
                path => { opened = true; return new BinaryWriter(new MemoryStream()); }, DateTime.UtcNow);

            Assert.False(opened);
            Assert.Null(log.Name);
            Assert.Equal("World log unavailable", log.Problem);
            Assert.Equal(new[] { "Scrapyard: warning: World log unavailable" }, _game);
        }

        [Fact]
        public void AFileThatIsThereThoughItCouldNotBeReadDisablesTheLog()
        {
            bool opened = false;
            var log = new SessionLog(_game.Add, path => path == SessionLog.B, _ => throw new FileNotFoundException(),
                path => { opened = true; return new BinaryWriter(new MemoryStream()); }, DateTime.UtcNow);

            Assert.False(opened);
            Assert.Equal("World log unavailable", log.Problem);
        }

        [Fact]
        public void AFileThatWasThereWhenItsReadFoundNoneDisablesTheLog()
        {
            // There before its read, gone after it: what the read met can't be known.
            int asked = 0;
            bool opened = false;
            var log = new SessionLog(_game.Add, path => path == SessionLog.A && ++asked == 1, _ => throw new FileNotFoundException(),
                path => { opened = true; return new BinaryWriter(new MemoryStream()); }, DateTime.UtcNow);

            Assert.False(opened);
            Assert.Equal("World log unavailable", log.Problem);
        }

        [Fact]
        public void AFileThatAppearsAfterItsReadFoundNoneDisablesTheLog()
        {
            // Absent for both of its reads, there when the log would open it.
            int asked = 0;
            bool opened = false;
            var log = new SessionLog(_game.Add, path => path == SessionLog.A && ++asked > 2, _ => throw new FileNotFoundException(),
                path => { opened = true; return new BinaryWriter(new MemoryStream()); }, DateTime.UtcNow);

            Assert.False(opened);
            Assert.Equal("World log unavailable", log.Problem);
        }

        [Fact]
        public void LinesAreFlushedEveryThreeHundredTicksAndAnErrorAtOnce()
        {
            var stream = new Broken();
            using (var log = Start(stream))
            {
                Assert.Equal(1, stream.Flushes);
                log.Debug = true;
                log.Service("Scrapyard: director: one");
                log.Update(299);
                Assert.Equal(1, stream.Flushes);
                log.Update(300);
                Assert.Equal(2, stream.Flushes);

                // Nothing written since: nothing to flush.
                log.Update(450);
                Assert.Equal(2, stream.Flushes);

                // The next 300 ticks count from that flush.
                log.Service("Scrapyard: director: two");
                log.Update(599);
                Assert.Equal(2, stream.Flushes);
                log.Update(600);
                Assert.Equal(3, stream.Flushes);

                log.Important("Scrapyard: error: three");
                Assert.Equal(4, stream.Flushes);
                log.Important("Scrapyard: warning: four");
                Assert.Equal(4, stream.Flushes);
            }
        }

        [Fact]
        public void ALongLineIsCutToTheLineLimit()
        {
            var stream = new Broken();
            using (var log = Start(stream))
            {
                log.Update(7);
                log.Important("Scrapyard: warning: " + new string('x', 20000));
                log.Flush();
                string[] lines = Encoding.UTF8.GetString(stream.ToArray()).Split('\n');
                Assert.StartsWith("7 Scrapyard: warning: xxx", lines[1]);
                Assert.EndsWith("x\u2026", lines[1]);
                // 8 KiB a line, its line end included.
                Assert.Equal(8191, Encoding.UTF8.GetByteCount(lines[1]));
            }
        }

        [Fact]
        public void TheLastThirtyTwoWarningsAreKeptCutAndWithoutPaths()
        {
            using (var log = Start(new Broken()))
            {
                log.Important("Scrapyard: warning: " + new string('x', 600));
                log.Important("Scrapyard: warning: in C:\\Saves\\World");
                for (int i = 1; i <= 32; i++)
                    log.Service("Scrapyard: warning: " + i);
                log.Important("Scrapyard: error: not a warning");

                Assert.Equal(34, log.Warnings);
                string[] recent = log.Recent.ToArray();
                Assert.Equal(32, recent.Length);
                Assert.Equal("Scrapyard: warning: 1", recent[0]);
                Assert.Equal("Scrapyard: warning: 32", recent[31]);
            }

            using (var log = Start(new Broken()))
            {
                log.Important("Scrapyard: warning: " + new string('x', 600));
                log.Important("Scrapyard: warning: in C:\\Saves\\World");

                string[] recent = log.Recent.ToArray();
                Assert.Equal(512, Encoding.UTF8.GetByteCount(recent[0]));
                Assert.EndsWith("x\u2026", recent[0]);
                Assert.Equal("[path withheld]", recent[1]);
            }
        }

        [Fact]
        public void ALineAfterTheDisposeReachesNeitherLog()
        {
            var stream = new Broken();
            var log = Start(stream);
            log.Important("Scrapyard: warning: before");
            log.Debug = true;
            log.Dispose();
            int bytes = log.Bytes;
            long omitted = log.Omitted;

            log.Important("Scrapyard: error: after");
            log.Service("Scrapyard: warning: after");
            log.Service("Scrapyard: director: after");

            Assert.Equal(new[] { "Scrapyard: warning: before" }, _game);
            Assert.Equal(bytes, log.Bytes);
            Assert.Equal(1, log.Warnings);
            Assert.Equal(omitted, log.Omitted);
        }
    }
}
