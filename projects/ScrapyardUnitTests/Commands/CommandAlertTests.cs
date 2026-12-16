using System.Collections.Generic;
using System.Text;
using Scrapyard.Engine.Commands;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class CommandAlertTests
    {
        [Fact]
        public void AlertIsSessionLocalAndHiddenTimeCounts()
        {
            var alert = new CommandAlert();
            alert.Observe("ERROR  syntax", 0);
            Assert.Equal(ReplySeverity.Normal, new CommandAlert().Visible(1, 1));
            Assert.Equal(ReplySeverity.Normal, alert.Visible(1, 0));
            Assert.Equal(ReplySeverity.Error, alert.Visible(1, 2));
            alert.Observe("WARNING  incomplete", 10);
            alert.Observe("Normal\nERROR  in data", 150);
            Assert.Equal(ReplySeverity.Warning, alert.Visible(189, 1));
            Assert.Equal(ReplySeverity.Normal, alert.Visible(190, 2));
            alert.Observe("ERROR  syntax", 200);
            alert.Clear();
            Assert.False(alert.Active(201));
        }

        [Theory]
        [InlineData(ReplySeverity.Error, "ERROR  ")]
        [InlineData(ReplySeverity.Warning, "WARNING  ")]
        public void PrefixFitsBeforeTruncationAndOnlyFirstPacketAlerts(ReplySeverity level, string label)
        {
            var bodies = new List<string>();
            string full = new string('a', CommandWire.MostLineBytes - label.Length);
            CommandWire.SendLines(new[] { full, "ERROR  grid", "WARNING  piece" }, "Topic", bodies.Add, severity: level);
            Assert.Equal(label + full, bodies[0]);
            Assert.Equal("Topic\nInfo  ERROR  grid\nWARNING  piece", bodies[1]);
            Assert.Equal(ReplySeverity.Normal, CommandWire.Severity(bodies[1]));
            Assert.Equal("Info  WARNING  Ship (T), seed 3", CommandWire.FirstRow("WARNING  Ship (T), seed 3"));
            bodies.Clear();
            CommandWire.SendLines(new[] { full.Substring(0, full.Length - 4) + "\ud83d\ude80!" }, "T", bodies.Add, true, level);
            Assert.Equal(label + full.Substring(0, full.Length - 4) + "\u2026", Assert.Single(bodies));
            Assert.InRange(Encoding.UTF8.GetByteCount(bodies[0]), 1, CommandWire.MostLineBytes);
        }
    }
}
