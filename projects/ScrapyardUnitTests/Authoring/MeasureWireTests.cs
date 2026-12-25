using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasureWireTests : SelectionTestBase
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MeasureWireUncertainBlockStillUsesConfirmedGrid(bool local)
        {
            StartDelivery(local);
            _world.Target.Cell = null;
            _world.Target.Block = null;
            if (local) Type("measure parent"); else Deliver("measure parent");
            Assert.Equal(1, _client.From.Hit);
            Assert.Null(_client.From.Cell);
            Assert.Null(_client.From.Block);
            _world.Target = SupportTests.Grid(2);
            _world.Target.Cell = null;
            _world.Target.Block = null;
            if (local) Type("measure fixed"); else Deliver("measure fixed");
            Assert.Single(_copies);
            Assert.Null(_client.Last.From.Cell);
            Assert.Null(_client.Last.Measured.Cell);
            Assert.Null(_client.Last.Measured.Block);
            Assert.Contains("grid2", _lines.Last());
            _client.Last.Measured.Block = "Invented";
            Assert.False(_client.Last.Measured.Valid());
            _client.Last.Measured.Block = null;
            _client.Last.Measured.Cell = Vector3I.Zero;
            Assert.False(_client.Last.Measured.Valid());
        }

        [Theory]
        [InlineData(MeasureAction.From, 0, MeasureFailure.SizeLimit)]
        [InlineData(MeasureAction.From, 1, MeasureFailure.Aim)]
        [InlineData(MeasureAction.Fixed, 0, MeasureFailure.Aim)]
        public void MeasureWireRejectsInvalidEmptyMiss(MeasureAction action, long generation, MeasureFailure code)
        {
            var q = Ticket(action, action == MeasureAction.Fixed ? 1 : 0);
            var reply = MeasureWire.Reply(q, new MeasureResult { Error = "Failed", Generation = generation, Failure = code });
            Assert.NotNull(MeasureWire.ReadReply(reply, q));
            reply[56] |= 128; // Empty From miss on the failure byte.
            Assert.Null(MeasureWire.ReadReply(reply, q));
        }

        [Theory]
        [InlineData(false, 0x85, "No target within 150 m.", "No clear target. Aim at a grid.")]
        [InlineData(true, 0x08, "Detached grid. Aim at the original section of T/M\u00fchle.", "Detached grid. Aim at the original section.")]
        public void MeasureWireVersionEightCarriesCodeAndExactPrivateDetail(bool detached, int flags, string detail, string caption)
        {
            var service = detached ? Warehouse() : _service;
            _world.Target = detached ? Member(20) : null;
            if (detached)
            {
                _record.Grids[2].Grid = -1;
                _record.Grids[2].Structure = "T/M\u00fchle";
            }
            var selection = service.From(_local, _ray);
            var result = MeasureResult.Capture(selection);
            var q = Ticket(MeasureAction.From);
            var bytes = Encoding.UTF8.GetBytes(detail);
            // Version 8 uses a one-byte failure (bit 7 is empty From), then
            // the two-byte little-endian UTF-8 count and the private explanation.
            var expected = Encoding.ASCII.GetBytes("SYME").Concat(new byte[] { 8, 2 })
                .Concat(q.Connection.ToByteArray()).Concat(q.Id.ToByteArray())
                .Concat(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 1, 0 }) // ticket 1, From, failed
                .Concat(new byte[8]) // no generation
                .Concat(new byte[] { (byte)flags, (byte)bytes.Length, 0 }).Concat(bytes).ToArray();
            Assert.Equal(expected, MeasureWire.Reply(q, result));
            var decoded = MeasureWire.ReadReply(expected, q);
            Assert.Equal(selection.Code, decoded.Failure);
            Assert.Equal(detail, decoded.Error);
            Assert.Equal(caption, MeasureError.Caption(decoded.Failure, q.Action));
            Assert.Equal(!detached, decoded.EmptyMiss);
        }

        [Fact]
        public void MeasureWireMissingTrackingMatchesLocalAndGuestFailures()
        {
            _world.Online = true;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            var server = new MeasureServer(null, id => _world.Peer, id => true, id => false, _world.Access.Guest,
                (id, reply) => { _answers.Add(reply); return true; }, ex => throw ex);
            var q = Ticket(MeasureAction.From);
            q.Connection = Guid.Empty;
            var local = server.Local(_local, q);
            q.Connection = Connection;
            server.Receive(9, false, 7, MeasureWire.Request(q));
            server.Update();
            var guest = MeasureWire.ReadReply(Assert.Single(_answers), q);
            Assert.Equal(MeasureFailure.Unavailable, local.Failure);
            Assert.Equal("Measurement needs active tracking.", local.Error);
            Assert.Equal(local.Failure, guest.Failure);
            Assert.Equal(local.Error, guest.Error);
            Assert.False(guest.EmptyMiss);
        }

        [Fact]
        public void MeasureWireStaleWatchCannotBecomeAnEmptyMiss()
        {
            Equip(false);
            Parent();
            _world.Watches.Last().Current = false;
            _world.Target = null;
            Press(Right);
            Press(Left);
            var request = MeasureWire.Read(_sent.Last(), Connection);
            var result = MeasureWire.ReadReply(Answer(), request);
            Assert.Equal(MeasureFailure.Aim, result.Failure);
            Assert.False(result.EmptyMiss);
        }

        [Fact]
        public void MeasureWireRequestHasOneBoundedShape()
        {
            var q = Ticket(MeasureAction.From);
            q.Use = "A/\u00c4";
            var bytes = MeasureWire.Request(q);
            Assert.Equal(q.Use, MeasureWire.Read(bytes, q.Connection).Use);
            for (int i = 0; i < bytes.Length; i++)
                Assert.Null(MeasureWire.Read(bytes.Take(i).ToArray(), q.Connection));
            Assert.Null(MeasureWire.Read(bytes.Concat(new byte[] { 0 }).ToArray(), q.Connection));
            Assert.Null(MeasureWire.Read(bytes, Guid.NewGuid()));
            bytes[bytes.Length - 9] = 0xff; // The last byte of the name. The expected grid follows it.
            Assert.Null(MeasureWire.Read(bytes, q.Connection));
            q.Use = new string('\u00c4', 512);
            Assert.NotNull(MeasureWire.Request(q));
            q.Use += "a";
            Assert.Null(MeasureWire.Request(q));
            q.Use = null;
            q.Ray = new SelectionRay(Vector3D.Zero, new Vector3D(0, double.NaN, 0));
            Assert.Null(MeasureWire.Request(q));
            q.Ray = _ray;
            q.Action = MeasureAction.Clear;
            Assert.Null(MeasureWire.Request(q));
            q.Ray = default;
            var clear = MeasureWire.Request(q);
            Assert.NotNull(MeasureWire.Read(clear, q.Connection));
            clear[clear.Length - 1] = 253;
            Assert.Null(MeasureWire.Read(clear, q.Connection));
        }

        [Theory]
        [InlineData(MeasureAction.From, 0)]
        [InlineData(MeasureAction.Auto, 3)]
        public void MeasureWireCarriesTheGridANamedDefinitionIsMeantFor(MeasureAction action, long generation)
        {
            var q = Ticket(action, generation);
            q.Use = "A/House";
            Assert.Equal(0, MeasureWire.Read(MeasureWire.Request(q), q.Connection).Expect);
            q.Expect = -8589934592123;
            var read = MeasureWire.Read(MeasureWire.Request(q), q.Connection);
            Assert.Equal(q.Expect, read.Expect);
            Assert.Equal(q.Use, read.Use);
            // The grid belongs to the name. Alone it would mean nothing.
            q.Use = null;
            Assert.False(q.Valid());
            Assert.Null(MeasureWire.Request(q));
        }

        [Fact]
        public void MeasureWireClearNamesNoGrid()
        {
            var q = Ticket(MeasureAction.Clear);
            q.Ray = default;
            Assert.True(q.Valid());
            q.Expect = 5;
            Assert.False(q.Valid());
        }

        [Theory]
        [InlineData(PinMode.Fixed)]
        [InlineData(PinMode.Ground)]
        public void MeasureWireValidatesEveryFieldBeforeCopy(PinMode mode)
        {
            var q = Ticket(mode == PinMode.Fixed ? MeasureAction.Fixed : MeasureAction.Ground, Select().Generation);
            var result = MeasureResult.Capture(_service.Measure(_local, _ray, mode));
            var b = MeasureWire.Reply(q, result);
            Assert.NotNull(MeasureWire.ReadReply(b, q));
            Assert.False(ReportWire.Family(b));
            for (int i = 0; i < b.Length; i++)
                Assert.Null(MeasureWire.ReadReply(b.Take(i).ToArray(), q));
            for (int i = 0; i < 47; i++)
            {
                b[i] ^= 0x7f;
                Assert.False(MeasureWire.Matches(b, q));
                b[i] ^= 0x7f;
            }
            Assert.Null(MeasureWire.ReadReply(b.Concat(new byte[1]).ToArray(), q));
            foreach (double value in new[] { double.NaN, double.PositiveInfinity, -23.2, 7.0 })
            {
                Buffer.BlockCopy(BitConverter.GetBytes(value), 0, b, b.Length - 2 * 128 - 8, 8);
                Assert.Null(MeasureWire.ReadReply(b, q));
            }
            result.Measured.Warning = "foo\0bar";
            Assert.Null(MeasureWire.Reply(q, result));
            result.Measured.Warning = new string('x', 1024);
            foreach (var role in new[] { result.From, result.Measured })
            {
                role.HitName = role.ReferenceName = role.Block = new string('a', 512);
                role.Warning = new string('z', 1024);
            }
            Assert.True(result.Valid(q));
            Assert.Null(MeasureWire.Reply(q, result));
        }

        [Theory]
        [InlineData("hit")]
        [InlineData("reference")]
        [InlineData("two bases")]
        public void MeasureWireContradictoryRolesNeverReachClipboard(string change)
        {
            StartDelivery(true, Warehouse());
            _world.Parent = _world.Target = Member(10);
            // Give the confirmed parent a distinct hit and reference for both cross-grid cases.
            Action<MeasureResult> prepare = result =>
            {
                if (change == "two bases") return;
                // Exercise the base reply independently of drawing membership checks.
                result.From.Drawing = null;
                if (result.Measured != null) result.Measured.Drawing = null;
                result.From.Hit = 15;
                result.From.Count = 2;
                result.From.Grids = 3;
            };
            _changing = prepare;
            Type("measure parent");
            _world.Target = Member(20);
            _changing = result =>
            {
                prepare(result);
                var other = result.Measured;
                if (change == "two bases")
                {
                    other.Piece = result.From.Piece;
                    other.Key = other.Owner = result.From.Owner;
                    other.Component = 1;
                    other.Grids = other.Groups = 2;
                    other.RequiresGround = true;
                    other.Notice = FrameNotice.OtherGroupsRespawn;
                    other.Warning = result.From.Warning;
                    result.Reason = MeasureReason.Static;
                }
                else
                {
                    other.Count = other.Grids = 2;
                    if (change == "hit") other.Hit = result.From.Reference;
                    else other.Reference = result.From.Hit;
                }
                Assert.True(other.Valid());
                Assert.True(result.From.Same(_client.From));
            };
            Type("measure ground");
            Assert.Contains("Invalid measurement", _lines.Last());
            Assert.Null(_client.Last);
            Assert.Empty(_copies);
            Assert.Empty(_notifications);
        }

        [Fact]
        public void MeasureWireRejectsChangedOutcomeAndRole()
        {
            var service = Warehouse();
            _world.Target = _world.Parent = Member(10);
            var selected = service.From(_local, _ray);
            _world.Target = Member(11);
            var q = Ticket(MeasureAction.Auto, selected.Generation);
            var result = MeasureResult.Capture(service.Measure(_local, _ray));
            var data = MeasureWire.Reply(q, result);
            Assert.NotNull(MeasureWire.ReadReply(data, q));
            data[47] = (byte)SelectionOutcome.Exportable;
            Assert.Null(MeasureWire.ReadReply(data, q));
            result.Measured.Key = "T/Truck";
            Assert.False(result.Valid(q));
        }

        // Both roles' drawings follow the roles in the packet and have tests of their own.
        private static readonly string[] SentApart = { "Drawing" };

        private static IEnumerable<FieldInfo> Fields(object o) =>
            o.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).Where(f => !SentApart.Contains(f.Name));

        private static void AssertSame(object sent, object read, ISet<string> filled)
        {
            foreach (var field in Fields(sent))
            {
                object value = field.GetValue(sent), other = field.GetValue(read);
                string name = sent.GetType().Name + "." + field.Name;
                if (value is FrameCheck)
                {
                    Assert.NotNull(other);
                    AssertSame(value, other, filled);
                }
                else Assert.True(Equals(value, other), name + ": sent " + value + ", read " + other);
                var type = field.FieldType;
                if (!Equals(value, type.IsValueType ? Activator.CreateInstance(type) : null)) filled.Add(name);
            }
        }

        [Fact]
        public void MeasureWireCarriesEveryFieldOfARole()
        {
            const string text = "Mühle";
            // No role may have every field at once, so each one is filled in one of these.
            var roles = new[]
            {
                new MeasureRole
                {
                    Source = FrameSource.Tracked, Notice = FrameNotice.OtherGroupsRespawn, Warning = text + 1,
                    Hit = 5, Reference = 6, Cluster = 99, Cell = new Vector3I(1, -2, 3), Block = text + 2,
                    Piece = 2, Component = 1, Count = 2, Grids = 4, Groups = 2, Owner = "T/Mill", Key = "T/Mill",
                    HitName = text + 3, ReferenceName = text + 4, Moving = true, RequiresGround = true, HasPoses = true
                },
                new MeasureRole
                {
                    Source = FrameSource.LiveOverride, Notice = FrameNotice.LiveHelpers, Warning = text + 5,
                    Hit = 7, Reference = 7, Component = -1, Count = 1, Key = "T/Truck",
                    HitName = text + 6, ReferenceName = text + 6, Problem = FrameProblem.Other,
                    Check = new FrameCheck { Excluded = 300, Groups = 3, Unknown = true, Metres = 1.25, Turn = 0.5, Lift = 2.5 }
                },
                new MeasureRole
                {
                    Source = FrameSource.Live, Notice = FrameNotice.LiveHelpers, Warning = text + 7,
                    Hit = 8, Reference = 8, Component = -1, Count = 1, HitName = text + 8, ReferenceName = text + 8,
                    Check = new FrameCheck { Suggestion = true, Hint = "T/Truck", Turn = 1 }
                }
            };
            var filled = new HashSet<string>();
            foreach (var role in roles)
            {
                var q = Ticket(MeasureAction.From);
                if (role.Source == FrameSource.LiveOverride) q.Use = role.Key;
                var result = new MeasureResult { Outcome = SelectionOutcome.Selected, Generation = 1, From = role };
                var bytes = MeasureWire.Reply(q, result);
                Assert.True(bytes != null, role.Source + " is not a valid role");
                AssertSame(role, MeasureWire.ReadReply(bytes, q).From, filled);
            }
            // A new field has to be given a value above, and then has to arrive.
            var all = new[] { typeof(MeasureRole), typeof(FrameCheck) }
                .SelectMany(t => Fields(Activator.CreateInstance(t)).Select(f => t.Name + "." + f.Name));
            Assert.Empty(all.Except(filled));
        }

        [Fact]
        public void MeasureWireMalformedMatchingReplyConsumesOnlyItsTicket()
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var data = ReplyTo("measure fixed");
            _client.Receive(data.Concat(new byte[4096]).ToArray(), true);
            _client.Receive(data, true);
            Assert.Empty(_copies);
            Assert.Null(_client.From);
            _world.Target = _world.Parent;
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var current = ReplyTo("measure fixed");
            _client.Receive(data, true);
            Assert.Empty(_copies);
            _client.Receive(current, true);
            Assert.Single(_copies);
        }

        [Fact]
        public void MeasureWireGuestQueueIsBoundedAndFair()
        {
            var peers = Enumerable.Range(1, 9).ToDictionary(n => (ulong)n, n => new ReportPeer(Guid.NewGuid()));
            var access = new SelectionAccess(() => 0, () => true, id => peers[id], id => true, id => peers[id]);
            var sent = new List<ulong>();
            var server = new MeasureServer(null, id => peers[id], id => true, id => false, access.Guest,
                (id, b) => { sent.Add(id); return true; }, ex => throw ex);
            for (ulong id = 1; id <= 9; id++)
            {
                var q = Ticket(MeasureAction.From);
                q.Connection = peers[id].Key;
                server.Receive(id, false, 0, MeasureWire.Request(q));
            }
            Assert.Equal(8, server.Waiting);
            Assert.Equal(9UL, Assert.Single(sent));
            for (int i = 1; i <= 8; i++)
            {
                server.Update();
                Assert.Equal(8 - i, server.Waiting);
                Assert.Equal((ulong)i, sent.Last());
            }
        }

        [Fact]
        public void MeasureWireRejectsUnconfirmedGenerationBeforeRefreshingParent()
        {
            StartDelivery();
            Deliver("measure parent");
            var q = Ticket(MeasureAction.Fixed, _client.Generation + 1);
            q.Connection = Connection;
            q.Number = 2;
            int reads = _world.Reads;
            _server.Receive(9, false, 7, MeasureWire.Request(q));
            _server.Update();
            Assert.Equal(reads, _world.Reads);
            Assert.Equal(SelectionOutcome.Failed, MeasureWire.ReadReply(_answers.Last(), q).Outcome);
        }

        [Fact]
        public void MeasureWireQuotedOverridesAndAutomaticGroundRetainNumbers()
        {
            StartDelivery(false, Warehouse());
            _world.Parent = _world.Target = Member(10);
            Deliver("MeAsUrE PaReNt As \"T/Shed\"");
            Assert.Equal("T/Shed", _client.From.Owner);
            _world.Target = Member(20);
            _world.SupportType = SurfaceKind.Terrain;
            Deliver("measure as Truck");
            Assert.Equal(PinMode.Ground, _client.Last.Values.Mode);
            Assert.Contains("Yaw", Assert.Single(_copies));
            _world.Target = Member(11);
            Deliver("measure parent as Truck");
            Assert.Equal("T/Shed", _client.From.Owner);
            Assert.Contains("Split", _lines.Last());
        }

        [Fact]
        public void MeasureWireHostReentryAndUnloadCannotDeliverStaleData()
        {
            StartDelivery(true);
            Type("measure parent");
            _world.Target = SupportTests.Grid(2);
            _changing = r => { _changing = null; Type("measure clear"); };
            Type("measure fixed");
            Assert.Null(_client.From);
            Assert.Empty(_copies);
            StartDelivery();
            _world.Target = _world.Parent;
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            var bytes = ReplyTo("measure fixed");
            _client.Unload();
            _server.Unload();
            _client.Receive(bytes, true);
            Assert.Null(_client.From);
            Assert.Empty(_copies);
        }
    }
}
