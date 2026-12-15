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
            public override void Flush()
            {
                if (Failure == "flush") throw new IOException();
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
    }
}
