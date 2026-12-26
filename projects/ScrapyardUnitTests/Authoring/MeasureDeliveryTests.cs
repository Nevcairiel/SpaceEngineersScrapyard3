using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasureDeliveryTests : SelectionTestBase
    {
        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void ShortPinsAgreeAcrossChatAndToolWithoutChangingMeasurement(bool local, bool ground)
        {
            Equip(local);
            _world.Target = _world.Parent = SupportTests.Grid(1, 1);
            Parent();
            _world.Target = SupportTests.Grid(2, 1);
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(-3.085979, 2.50000882, 9.146442);
            var cycle = new ToolButtons { Right = true, NewRight = true, Shift = true };
            Press(cycle);
            if (ground) Press(cycle);
            Click();
            string expected = ground ? "<Pinned OnGround=\"true\" Yaw=\"0\">\n  <Offset x=\"-3.086\" z=\"9.146\" />\n</Pinned>"
                : "<Pinned Yaw=\"0\">\n  <Offset x=\"-3.086\" y=\"2.5\" z=\"9.146\" />\n</Pinned>";
            Assert.Equal(expected, Assert.Single(_copies));
            Assert.Equal(-3.085979, _client.Last.Values.OffsetMetres.X, 10);
            string command = ground ? "measure ground" : "measure fixed";
            if (local) Type(command); else Deliver(command);
            Assert.Equal(new[] { expected, expected }, _copies);
            Assert.Equal(9.146442, _client.Last.Values.OffsetMetres.Z, 10);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OffsetOutsideFloatToleranceIsRefusedWithoutCopying(bool local)
        {
            StartDelivery(local);
            if (local) Type("measure parent"); else Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateTranslation(65536.00101, 0, 0);
            if (local) Type("measure fixed"); else Deliver("measure fixed");
            Assert.Empty(_copies);
            Assert.Contains("1 mm", _lines.Last());
        }

        [Theory]
        [InlineData("de-DE", 359.99996, "0")]
        [InlineData("fr-FR", 0.00004, "0")]
        [InlineData("en-US", 37.12346, "37.1235")]
        [InlineData("en-US", 0.03125, "0.0312")]
        public void GroundCopyRoundsMidpointsToEvenAndWrapsYaw(string culture, double degrees, string yaw)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                StartDelivery(true);
                _world.Target = _world.Parent = SupportTests.Grid(1, 1);
                Type("measure parent");
                _world.Target = SupportTests.Grid(2, 1);
                _world.Target.Grids[0].World = MatrixD.CreateRotationY(-degrees * Math.PI / 180)
                    * MatrixD.CreateTranslation(-0.0625, 0, 0.3125);
                Type("measure ground");
                if (degrees == 0.03125)
                    Assert.Equal(degrees, _client.Last.Values.YawRadians * 180 / Math.PI);
                Assert.Equal("<Pinned OnGround=\"true\" Yaw=\"" + yaw +
                    "\">\n  <Offset x=\"-0.062\" z=\"0.312\" />\n</Pinned>", Assert.Single(_copies));
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void FixedCopyRoundsAxisAndHeightMidpointsToEven()
        {
            StartDelivery(true);
            _world.Target = _world.Parent = SupportTests.Grid(1, 1);
            Type("measure parent");
            _world.Target = SupportTests.Grid(2, 1);
            const double x = 0.03125;
            var forward = new Vector3D(x, 0, -Math.Sqrt(1 - x * x));
            _world.Target.Grids[0].World = MatrixD.CreateWorld(new Vector3D(1, 0.0625, 2), forward, Vector3D.Up);
            Type("measure fixed");
            Assert.Equal("<Pinned Yaw=\"1.79\">\n  <Offset x=\"1\" y=\"0.062\" z=\"2\" />\n</Pinned>", Assert.Single(_copies));

            // A roll of 60 degrees keeps the axes.
            _world.Target.Grids[0].World = MatrixD.CreateWorld(new Vector3D(1, 0.0625, 2), forward, new Vector3D(-forward.Z, 0.5, x));
            Type("measure fixed");
            Assert.Equal(x, _client.Last.Values.Forward.X);
            Assert.Contains("\n  <Forward x=\"0.0312\" y=\"0\" z=\"-0.9995\" />\n", _copies.Last());
        }

        [Theory]
        [InlineData("parent ground")]
        [InlineData("clear as A")]
        [InlineData("ground fixed")]
        [InlineData("fixed fixed")]
        [InlineData("fixed as B as C")]
        [InlineData("as fixed")]
        [InlineData("as \"  \"")]
        [InlineData("parent as")]
        [InlineData("as \"Bad")]
        [InlineData("fixed as B tail")]
        [InlineData("add")]
        [InlineData("export")]
        [InlineData("undo")]
        public void InvalidMeasurementIsPrivateAndRevokesOlderCopy(string bad)
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var older = ReplyTo("measure fixed");
            Type("measure " + bad);
            Assert.Contains("/sy help", _lines.Last());
            Assert.Equal(2, _pictures);
            _client.Receive(older, true);
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
        }

        [Fact]
        public void InvalidMeasurementKeepsAFromInFlight()
        {
            StartDelivery();
            Type("measure parent");
            Assert.Single(_sent);
            Type("measure parent ground");
            Assert.Single(_sent);
            Assert.Contains("/sy help", _lines.Last());
            _server.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 15; i++) _server.Update();
            _client.Receive(Assert.Single(_answers), true);
            Assert.Equal(1, _service.Count);
            Assert.NotNull(_client.From);
            Assert.False(_client.Uncertain);
            Assert.Equal(ToolPending.None, _client.Pending);
        }

        [Theory]
        [InlineData("measure parent ground")]
        [InlineData("measure from")]
        [InlineData("measure from as A/B")]
        public void InvalidMeasurementKeepsTheLastPreview(string command)
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            Deliver("measure fixed");
            var last = _client.Last;
            Assert.NotNull(last);
            var parent = _client.From;
            var pin = Assert.Single(_copies);
            Type(command);
            Assert.Contains("/sy help", _lines.Last());
            Assert.Same(last, _client.Last);
            Assert.Same(parent, _client.From);
            Assert.Equal(pin, Assert.Single(_copies));
            Assert.Equal(2, _sent.Count);
        }

        [Theory]
        [InlineData("measure", false)]
        [InlineData("measure ground", true)]
        [InlineData("measure fixed", false)]
        public void DirectAndRemoteGiveIdenticalPins(string text, bool ground)
        {
            StartDelivery(true);
            _world.Online = false;
            _world.Peer = null;
            Type("measure parent");
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(1.25, 2, -3);
            Type(text);
            string pin = Assert.Single(_copies);
            Assert.Equal(ground, pin.Contains("OnGround"));
            Assert.Contains(ground ? "Yaw" : "Forward", _lines.Last());
            Assert.Equal(ground, _lines.Last().Contains("current pivots"));
            Assert.Equal(ReportClient.Sent, Assert.Single(_notifications));
            Assert.Empty(_sent);
            Assert.Equal(0, _world.Peers);
            Assert.Equal(2, _pictures);
            _missing = true;
            Type("measure parent");
            Assert.NotNull(_client.From);
            Type("measure clear");
            Assert.Null(_client.From);
            Assert.Equal(3, _pictures);
            _missing = false;
            _world.Target = _world.Parent;
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(1.25, 2, -3);
            var bytes = ReplyTo(text);
            Assert.DoesNotContain("<Pinned", Encoding.UTF8.GetString(bytes));
            _client.Receive(bytes, false);
            Assert.Single(_copies);
            _client.Receive(bytes, true);
            _client.Receive(bytes, true);
            Assert.Equal(new[] { pin, pin }, _copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FixedChatKeepsEachAxisOnOneRowWithoutEntityIds(bool local)
        {
            StartDelivery(local);
            _world.Target = _world.Parent = SupportTests.Grid(110000000000000001);
            _world.Target.Grids[0].Name = "EarthEasyStation";
            if (local) Type("measure parent"); else Deliver("measure parent");
            _world.Target = SupportTests.Grid(110000000000000002);
            _world.Target.Grids[0].Name = "Deterrent mk.1";
            _world.Target.Grids[0].World = MatrixD.CreateRotationY(0.35) * MatrixD.CreateTranslation(17, 18, -22);
            if (local) Type("measure fixed"); else Deliver("measure fixed");

            var rows = _lines.Last().Split('\n');
            Assert.Equal("Fixed \u00b7 manual", rows[0]);
            Assert.Equal("Parent  EarthEasyStation \u00b7 live, 1 grid", rows[1]);
            Assert.Equal("Measured  Deterrent mk.1 \u00b7 live, 1 grid", rows[2]);
            Assert.StartsWith("XYZ  ", rows[3]);
            Assert.StartsWith("Forward  ", rows[4]);
            Assert.StartsWith("Up  ", rows[5]);
            Assert.Equal("Helper blocks can shift the live bounds.", rows[6]);
            Assert.Equal(7, rows.Length);
            Assert.All(rows, row => Assert.InRange(row.Length, 1, 42));
            Assert.DoesNotContain("11000000000000000", string.Join("\n", _lines));
            Assert.StartsWith("<Pinned Yaw=\"339.95\">\n  <Offset ", Assert.Single(_copies));
            Assert.DoesNotContain("<Forward ", _copies[0]);
        }

        [Theory]
        [InlineData(true, 0.04, null)]
        [InlineData(false, 0.44, "Levelled. 0.4\u00b0 of tilt left out.")]
        [InlineData(true, 0.99, "Levelled. 1.0\u00b0 of tilt left out.")]
        [InlineData(false, 1.01, null)]
        public void TheCommandSaysInChatHowMuchTiltItLeftOut(bool local, double tilt, string line)
        {
            StartDelivery(local);
            _world.Target = _world.Parent = SupportTests.Grid(1);
            if (local) Type("measure parent"); else Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _world.Target.Grids[0].World = MatrixD.CreateRotationX(tilt * Math.PI / 180) * MatrixD.CreateTranslation(1, 2, 3);
            if (local) Type("measure fixed"); else Deliver("measure fixed");
            var rows = _lines.Last().Split('\n');
            Assert.StartsWith("Up  ", rows[5]);
            if (line != null) Assert.Equal(line, rows[6]);
            else Assert.DoesNotContain("Levelled", _lines.Last());
            Assert.Equal(tilt < 1, _copies.Single().StartsWith("<Pinned Yaw=\"0\">"));
        }

        [Fact]
        public void DuplicateNamesUseLocalNumbersAndSeparateReferenceRows()
        {
            StartDelivery(true, Warehouse(true));
            _world.Parent = _world.Target = Member(11);
            _changing = result => result.From.Grids = 4;
            Type("measure parent");
            _world.Target = Member(12);
            _changing = result =>
            {
                result.From.Grids = result.Measured.Grids = 4;
                result.Measured.Count = 2;
                result.Measured.Hit = 99999;
                result.Measured.HitName = "Rear wheel";
                var d = result.Measured.Drawing;
                result.Measured.Drawing = new MeasureDrawing(d.ToPiece, d.Box, d.MeasuredBox, new long[] { 12, 99999 });
            };
            Type("measure fixed");
            string text = _lines.Last();
            Assert.Contains("Parent  Truck (1)", text);
            Assert.Contains("Measured  Rear wheel", text);
            Assert.Contains("\nReference  Truck (2)\n", text);
            Assert.DoesNotContain("99999", text);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(10, 11, false)]
        [InlineData(11, 10, false)]
        [InlineData(11, 12, false)]
        [InlineData(10, 20, true)]
        public void DistinguishIncludedAndSeparateVehicles(int from, int to, bool export)
        {
            StartDelivery(false, Warehouse(true));
            _world.Parent = _world.Target = Member(from);
            Deliver("measure parent");
            _world.Target = Member(to);
            Deliver("measure");
            Assert.NotNull(_client.Last);
            Assert.Equal(export, _client.Last.Outcome == SelectionOutcome.Exportable);
            Assert.Equal(export ? 1 : 0, _copies.Count);
            Assert.Equal(export, _notifications.Any());
            Assert.Contains("Parent", _lines.Last());
            Assert.Contains("Measured", _lines.Last());
            Assert.Equal(export ? ReplySeverity.Normal : ReplySeverity.Warning, CommandWire.Severity(_lines.Last()));
            Assert.Contains(export ? "original prefab positions" : "Measure only", _lines.Last());
            if (!export) Assert.Contains("spawns with T/Shed", _lines.Last());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnresolvedOverhangAndMissingMapPreserveFromAndClipboard(bool local)
        {
            StartDelivery(local);
            Action<string> run = local ? Type : Deliver;
            run("measure parent");
            _world.Target = SupportTests.Grid(2);
            _copies.Add("marker");
            _world.Overhang = true;
            run("measure");
            Assert.Contains("Terrain may also support", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            _world.Overhang = false;
            _world.SupportType = SurfaceKind.Terrain;
            _world.NoMap = true;
            run("measure");
            Assert.Contains("Terrain support found", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            Assert.Equal("marker", Assert.Single(_copies));
            Assert.NotNull(_client.From);
            _world.NoMap = false;
            _world.Target.Grids[0].World = MatrixD.CreateRotationX(Math.PI / 2);
            run("measure");
            Assert.Contains("Terrain support found", _lines.Last());
            Assert.Contains("nearly vertical", _lines.Last());
            Assert.Equal("marker", Assert.Single(_copies));
            _world.Target.Grids[0].World = MatrixD.CreateRotationZ(Math.PI);
            run("measure");
            Assert.Contains("Ground resets pitch and roll.\n/sy measure fixed keeps a tilt over 1\u00b0.", _lines.Last());
            Assert.Contains("/sy measure fixed", _lines.Last());
            Assert.Contains("OnGround", _copies.Last());
            run("measure ground");
            Assert.Equal(3, _copies.Count);
            Assert.Equal(_copies[1], _copies[2]);
        }

        [Fact]
        public void UncertainSupportGivesContactsAndAUsefulRemedy()
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _world.OverlappingDeck = true;
            Deliver("measure");
            Assert.Contains("overlap", _lines.Last());
            Assert.Contains("Contacts on grids 0, on terrain 0 (24 samples)", _lines.Last());
            Assert.Contains("On a deck use /sy measure fixed", _lines.Last());
            Assert.Empty(_copies);
            Deliver("measure fixed");
            Assert.Single(_copies);
        }

        [Fact]
        public void LateExportCannotOverwriteInspectionOrAnotherReport()
        {
            StartDelivery(false, Warehouse());
            _world.Parent = _world.Target = Member(10);
            Deliver("measure parent");
            _world.Target = Member(20);
            var old = ReplyTo("measure");
            _world.Target = Member(11);
            Deliver("measure");
            _client.Receive(old, true);
            Assert.Empty(_copies);
            Assert.Equal(SelectionOutcome.MeasuredOnly, _client.Last.Outcome);
            Type("content");
            var report = ReportWire.Read(_reportData.Last(), Connection);
            _world.Target = Member(20);
            var pin = ReplyTo("measure");
            var part = ReportWire.Part(report, Encoding.UTF8.GetBytes("old"), 0);
            _reports.Receive(part, true);
            _client.Receive(part, true);
            _reports.Receive(pin, true);
            Assert.Empty(_copies);
            Type("errors");
            _client.Receive(pin, true);
            Assert.Empty(_copies);
            report = ReportWire.Read(_reportData.Last(), Connection);
            Deliver("measure clear");
            _reports.Receive(ReportWire.Part(report, Encoding.UTF8.GetBytes("current"), 0), true);
            Assert.Equal("current", Assert.Single(_copies));
        }

        [Theory]
        [InlineData("measure parent")]
        [InlineData("measure clear")]
        [InlineData("measure fixed")]
        public void OneTimeoutThenLateReplyIsSilent(string text)
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var answer = ReplyTo(text);
            _lines.Clear();
            for (int i = 0; i < 599; i++) _client.Update();
            Assert.Empty(_lines);
            _client.Update();
            Assert.Contains("timed out", Assert.Single(_lines));
            _client.Receive(answer, true);
            _client.Update();
            Assert.Single(_lines);
            Assert.Empty(_copies);
            Assert.Equal(text == "measure fixed", _client.From != null);
            if (_client.From == null) Assert.Contains("/sy measure parent", _lines[0]);
        }

        [Theory]
        [InlineData("owner")]
        [InlineData("source")]
        [InlineData("reference")]
        [InlineData("generation")]
        public void RightTicketWithDifferentParentCannotAuthorizeXml(string change)
        {
            StartDelivery(true, Warehouse(true));
            _world.Parent = _world.Target = Member(11);
            Type("measure parent");
            _world.Target = Member(20);
            _changing = result =>
            {
                if (change == "owner") result.From.Owner = "Other/Shed";
                if (change == "reference") result.From.Hit = result.From.Reference = 12;
                if (change == "generation") result.Generation++;
                if (change != "source") return;
                result.From.Source = FrameSource.Live;
                result.From.Cluster = result.From.Piece = result.From.Grids = result.From.Groups = 0;
                result.From.Component = -1;
                result.From.Owner = null;
                result.From.Notice = FrameNotice.LiveHelpers;
                result.Outcome = SelectionOutcome.Exportable;
                Assert.True(result.From.Valid());
            };
            Type("measure fixed");
            Assert.Empty(_copies);
            Assert.Null(_client.Last);
            Assert.Null(_client.From);
            Assert.Contains("Invalid measurement", _lines.Last());
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void TypedMeasurementRequiresFromBeforeReadingTheCamera(bool local, bool cleared)
        {
            StartDelivery(local);
            if (cleared)
            {
                if (local) { Type("measure parent"); Type("measure clear"); }
                else { Deliver("measure parent"); Deliver("measure clear"); }
                _lines.Clear();
            }
            int pictures = _pictures, requests = _sent.Count, reads = _world.Reads;
            foreach (string command in new[] { "measure", "measure fixed", "measure ground" })
            {
                Type(command);
                Assert.Equal("ERROR  Select the parent with /sy measure parent.", Assert.Single(_lines));
                _lines.Clear();
                Assert.Null(_client.From);
                Assert.Null(_client.Last);
                Assert.Equal(ToolPending.None, _client.Pending);
                Assert.Equal(pictures, _pictures);
                Assert.Equal(requests, _sent.Count);
                Assert.Equal(reads, _world.Reads);
                Assert.Empty(_copies);
                Assert.Empty(_notifications);
            }
        }

        [Fact]
        public void LongReasonKeepsBothErrorTagAndRetentionHint()
        {
            StartDelivery(true);
            Type("measure parent");
            var from = _client.From;
            _changing = result =>
            {
                result.From = null;
                result.Outcome = SelectionOutcome.Failed;
                result.Generation = _client.Generation;
                result.Failure = MeasureFailure.Other;
                result.Error = new string('\u20ac', 661);
            };
            Type("measure parent");
            Assert.Same(from, _client.From);
            string body = _lines.Last();
            Assert.StartsWith("ERROR  \u20ac", body);
            Assert.EndsWith("\u2026 Previous parent kept.", body);
            Assert.InRange(Encoding.UTF8.GetByteCount(body), 1981, 1983);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void ChatExplainsParentLossDuringSurveyOnce(bool local, bool fault)
        {
            var faults = new List<Exception>();
            StartDelivery(local, fault: faults.Add);
            if (local) Type("measure parent"); else Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _lines.Clear();
            _world.OnDown = () =>
            {
                _world.Watches.Last().Current = false;
                if (fault) throw new InvalidOperationException("survey");
            };
            Type("measure");
            if (!local)
            {
                _server.Receive(9, false, 7, _sent.Last());
                Advance(15);
                foreach (var reply in _answers.Skip(1)) _client.Receive(reply, true);
            }
            if (fault) Assert.Equal("survey", Assert.Single(faults).Message);
            else Assert.Empty(faults);
            string reason = fault ? "Measurement failed. Check the world log." : "The selection changed.";
            Assert.Equal("ERROR  " + reason + " Select the parent with /sy measure parent.", Assert.Single(_lines));
            Assert.Null(_client.From);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(MeasureFailure.Access, false, "Access denied.")]
        [InlineData(MeasureFailure.Unavailable, false, "Session closed.")]
        [InlineData(MeasureFailure.Support, true, "Try Fixed.")]
        [InlineData(MeasureFailure.ParentLost, false, "The parent changed. Use /sy measure parent again.")]
        public void ChatKeepsApplicableAdvice(MeasureFailure code, bool retained, string detail)
        {
            StartDelivery();
            Deliver("measure parent");
            _lines.Clear();
            Type("measure");
            var q = MeasureWire.Read(_sent.Last(), Connection);
            var failure = new MeasureResult { Error = detail, Failure = code, Generation = retained ? q.Generation : 0 };
            _client.Receive(MeasureWire.Reply(q, failure), true);
            Assert.Equal(retained, _client.From != null);
            Assert.Equal("ERROR  " + detail, Assert.Single(_lines));
        }

        [Fact]
        public void ChatReservesSpaceForParentRecovery()
        {
            StartDelivery();
            Deliver("measure parent");
            _lines.Clear();
            Type("measure");
            var q = MeasureWire.Read(_sent.Last(), Connection);
            const string suffix = " /sy measure parent";
            int count = (CommandWire.MostLineBytes - suffix.Length) / 3;
            var failure = new MeasureResult { Error = new string('€', count) + suffix, Failure = MeasureFailure.Other };
            _client.Receive(MeasureWire.Reply(q, failure), true);
            string line = Assert.Single(_lines);
            Assert.StartsWith("ERROR  €", line);
            Assert.EndsWith("… Select the parent with /sy measure parent.", line);
            Assert.InRange(Encoding.UTF8.GetByteCount(line), 1981, 1983);
        }

        [Theory]
        [InlineData(false, 600)]
        [InlineData(true, 1200)]
        public void BrokenFocusCannotStallChatDeadlines(bool preview, int ticks)
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            if (preview) Deliver("measure fixed"); else Type("measure fixed");
            _lines.Clear();
            new ToolControls(_client, () => throw new InvalidOperationException("focus"));
            for (int i = 0; i < ticks; i++)
            {
                Assert.Equal(preview, _client.Last != null);
                Assert.Equal(preview ? ToolPending.None : ToolPending.Chat, _client.Pending);
                Assert.Equal("focus", Assert.Throws<InvalidOperationException>(_client.Update).Message);
            }
            Assert.Null(_client.Last);
            Assert.Equal(ToolPending.None, _client.Pending);
            if (preview) Assert.Empty(_lines);
            else Assert.Equal("ERROR  Measurement timed out. Repeat the command.", Assert.Single(_lines));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ChatLossDoesNotConsultToolFocus(bool pending)
        {
            StartDelivery();
            Deliver("measure parent");
            var from = MeasureWire.Read(_sent.Single(), Connection);
            if (pending) Type("measure");
            _lines.Clear();
            new ToolControls(_client, () => throw new InvalidOperationException("focus"));
            _client.Receive(MeasureWire.Loss(Connection, from.Id, _client.Generation, SelectionLoss.Split), true);
            Assert.Null(_client.From);
            Assert.True(_client.Uncertain);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Contains("Parent lost (Split). Select the parent with /sy measure parent.", Assert.Single(_lines));
        }

        [Fact]
        public void AccessAndLossAreBoundToOneSession()
        {
            StartDelivery();
            _world.Denied = true;
            Deliver("measure parent");
            Assert.Equal("ERROR  " + CommandChat.AdminsOnly, Assert.Single(_lines));
            Type("measure");
            _server.Receive(9, false, 7, _sent.Last());
            Assert.Single(_answers);
            Assert.Equal(0, _world.Reads);
            _world.Denied = false;
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var old = ReplyTo("measure fixed");
            _world.Watches.Last().Current = false;
            _service.Sweep();
            _client.Receive(_answers.Last(), true);
            Assert.Null(_client.From);
            _client.Receive(old, true);
            Assert.Empty(_copies);
            var replaced = ReplyTo("measure parent");
            _world.Watches.Last().Current = false;
            _service.Sweep();
            var loss = _answers.Last();
            _client.Receive(loss, true);
            _client.Receive(replaced, true);
            Assert.Null(_client.From);
            Deliver("measure parent");
            _client.Receive(loss, true);
            Assert.NotNull(_client.From);
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _client.Update();
            Assert.Null(_client.From);
            _client.Receive(old, true);
            Assert.Empty(_copies);
        }

        [Fact]
        public void ThrowingInvalidationCannotStrandAnotherWatch()
        {
            StartDelivery();
            Type("measure parent");
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            Assert.Null(_service.From(_local, _ray).Failure);
            Assert.Equal(2, _service.Count);
            _service.Invalidated += (id, generation, loss) => throw new InvalidOperationException();
            Assert.Throws<InvalidOperationException>(_service.Unload);
            Assert.Equal(0, _service.Count);
            Assert.Null(_service.Invalidated);
            Assert.All(_world.Watches, w => Assert.Equal(1, w.Stops));
        }

        [Fact]
        public void RecheckPeerAndPlayerBeforeWorldWork()
        {
            StartDelivery();
            Type("measure parent");
            var data = _sent.Last();
            _server.Receive(9, true, 7, data);
            _server.Receive(0, false, 7, data);
            _server.Receive(9, false, 9, data);
            Assert.Equal(0, _server.Waiting);
            _server.Receive(9, false, 7, data);
            Assert.Equal(1, _server.Waiting);
            _world.Visitor = new object();
            _server.Update();
            Assert.Equal(0, _world.Reads);
            _server.Receive(9, false, 7, data);
            Assert.Equal(0, _server.Waiting);
            for (int n = 0; n < 15; n++) _server.Update();
            Type("measure parent");
            _server.Receive(9, false, 7, _sent.Last());
            _world.Denied = true;
            _server.Update();
            Assert.Equal(0, _world.Reads);
            Assert.Empty(_answers);
        }

        [Fact]
        public void BusySupersedesAndClearCancelsWithoutPicking()
        {
            StartDelivery();
            for (int j = 0; j < 5; j++)
            {
                Type("measure parent");
                _server.Receive(9, false, 7, _sent.Last());
            }
            Assert.Single(_answers);
            Assert.Equal(0, _server.Waiting);
            Type("measure clear");
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            _client.Receive(_answers.Last(), true);
            Assert.Contains("cleared", _lines.Last());
            Assert.Equal(0, _world.Reads);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ObservedDemotionRetiresQueuedPickAndParentBeforeNextSweep(bool onReceive)
        {
            StartDelivery();
            Deliver("measure parent");
            Assert.Equal(1, _service.Count);
            _world.Target = SupportTests.Grid(2);
            Type("measure fixed");
            var queued = _sent.Last();
            _server.Receive(9, false, 7, queued);
            Assert.Equal(1, _server.Waiting);
            int reads = _world.Reads;
            _world.Denied = true;
            if (onReceive) _server.Receive(9, false, 7, MeasureWire.AccessCheck(Connection));
            else _server.Update();
            _world.Denied = false;
            Assert.Equal(0, _service.Count);
            Assert.Equal(0, _server.Waiting);
            Assert.Equal(1, _world.Watches.Single().Stops);
            _server.Update();
            _server.Receive(9, false, 7, queued);
            Assert.Equal(0, _server.Waiting);
            for (int j = 0; j < 15; j++) _server.Update();
            Deliver("measure fixed");
            Assert.Empty(_copies);
            Assert.Equal(reads, _world.Reads);
            Assert.Null(_client.From);
            Deliver("measure parent");
            Assert.NotNull(_client.From);
        }

        [Fact]
        public void SweepCannotLeaveAReplacementWaitingForPromotion()
        {
            var peers = new Dictionary<ulong, ReportPeer>
            {
                [8] = new ReportPeer(Guid.NewGuid()), [9] = new ReportPeer(Guid.NewGuid())
            };
            bool denied = false;
            var access = new SelectionAccess(() => 0, () => true, id => peers[id], id => id != 9 || !denied, id => peers[id]);
            var world = new World(access);
            var service = new SelectionService(world, _content, new Scrapyard.Engine.Tracking.ClusterTable());
            var server = new MeasureServer(service, id => peers[id], id => id != 9 || !denied, id => false,
                access.Guest, (id, bytes) => true, ex => throw ex);
            void Queue(ulong id, int number)
            {
                var request = Ticket(MeasureAction.From);
                request.Connection = peers[id].Key;
                request.Number = number;
                server.Receive(id, false, 0, MeasureWire.Request(request));
            }
            Queue(9, 1);
            for (int j = 0; j < 15; j++) server.Update();
            Queue(8, 1);
            Queue(9, 2);
            Assert.Equal(2, server.Waiting);
            server.Update();
            Assert.Equal(2, service.Count);
            denied = true;
            service.Sweep();
            denied = false;
            Assert.Equal(0, server.Waiting);
            server.Update();
            Assert.Equal(1, service.Count);
            Assert.Equal(2, world.Reads);
            Queue(9, 2);
            Assert.Equal(0, server.Waiting);
        }

        [Fact]
        public void FailedOlderCopyCannotEraseAReentrantResult()
        {
            StartDelivery(true);
            Type("measure parent");
            _world.Target = SupportTests.Grid(2);
            _beforeCopy = () =>
            {
                _beforeCopy = null;
                Type("measure ground");
                throw new Exception();
            };
            Type("measure fixed");
            Assert.Equal(PinMode.Ground, _client.Last.Values.Mode);
            Assert.Single(_copies);
            Assert.DoesNotContain(_lines, line => line.Contains("Clipboard failed"));
        }

        [Fact]
        public void ClipboardExceptionRequiresFreshCommandAndNewId()
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            _clipboardError = true;
            Deliver("measure fixed");
            Assert.Contains("Clipboard failed", _lines.Last());
            Assert.Null(_client.Last);
            Assert.NotNull(_client.From);
            Assert.Empty(_notifications);
            _clipboardError = false;
            _client.Receive(_answers.Last(), true);
            Assert.Empty(_copies);
            var id = MeasureWire.Read(_sent.Last(), Connection).Id;
            Deliver("measure fixed");
            Assert.NotEqual(id, MeasureWire.Read(_sent.Last(), Connection).Id);
            Assert.Single(_copies);
            Assert.Single(_notifications);
        }
    }
}
