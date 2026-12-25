using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed class GroundWireTests : SelectionTestBase
    {
        private readonly Guid _key = Guid.NewGuid(), _id = Guid.NewGuid();
        private GroundTicket Inspect => new(_key, _id, new GroundRequest
        {
            Number = 1, Ray = _ray, Offset = -0.5f
        });

        [Theory]
        [InlineData(GroundAction.Inspect, 100)]
        [InlineData(GroundAction.Refresh, 67)]
        [InlineData(GroundAction.Adjust, 67)]
        [InlineData(GroundAction.Copy, 67)]
        [InlineData(GroundAction.Clear, 47)]
        [InlineData(GroundAction.Cancel, 55)]
        public void RequestsAreExactAndPrivate(GroundAction action, int length)
        {
            var q = new GroundRequest { Action = action, Number = 9 };
            if (action == GroundAction.Inspect) q.Ray = _ray;
            else if (action == GroundAction.Cancel) q.CancelNumber = 5;
            else if (action != GroundAction.Clear) { q.Trial = 2; q.Revision = 3; }
            if (action <= GroundAction.Copy) q.Offset = -0.25f;
            var bytes = GroundWire.Request(new GroundTicket(_key, _id, q));
            Assert.Equal(length, bytes.Length);
            Assert.False(MeasureWire.Family(bytes));
            Assert.False(ReportWire.Family(bytes));
            var round = GroundWire.Read(bytes, _key);
            Assert.Equal(q, round.Request);
            Assert.Equal(_id, round.Id);
            Assert.Null(GroundWire.Read(bytes, Guid.NewGuid()));
            foreach (var bad in Damaged(bytes)) Assert.Null(GroundWire.Read(bad, _key));
            bytes[46] = 255;
            Assert.Null(GroundWire.Read(bytes, _key));
        }

        private static IEnumerable<byte[]> Damaged(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++) yield return bytes.Take(i).ToArray();
            yield return bytes.Concat(new byte[] { 0 }).ToArray();
            yield return bytes.Concat(new byte[4097]).ToArray();
        }

        internal static LiveGroup PacketGroup(int grids, int labels, int tyres = 0)
        {
            var group = SupportTests.Grid(1, 20);
            var main = group.Grids[0];
            main.Data.Static = main.Data.Large = true;
            main.Name = new string('界', labels);
            for (int i = 1; i < grids; i++)
            {
                var member = SupportTests.Grid(i + 1, 1).Grids.Single();
                member.World = MatrixD.CreateTranslation(i % 8, 5, i / 8);
                if (i <= tyres)
                {
                    member.Data.Blocks[0].Type = "Wheel";
                    member.Wheels.Add(Vector3I.Zero);
                }
                group.Grids.Add(member);
            }
            return group;
        }

        private GroundReply Fit(int grids, int labels, int tyres = 0)
        {
            _world.Parent = _world.Target = PacketGroup(grids, labels, tyres);
            var planet = new PlanetGround { Id = 91, Centre = new Vector3D(0, -60000, 0), Terrain = new FlatTerrain(5) };
            GroundReply answer = null;
            var service = new GroundService(_service, _ => planet, new WorldSettings())
            {
                Completed = (_, r) => answer = r, Fault = ex => throw ex
            };
            Assert.Equal(GroundStatus.Queued, service.Submit(_local, Inspect.Request).Status);
            for (int i = 0; i < 600 && answer == null; i++) service.Update();
            Assert.Equal(GroundStatus.Ready, answer.Status);
            Assert.Equal(grids - 1, answer.Fit.Count);
            Assert.Equal(64, answer.Trace.Count);
            return answer;
        }

        private static List<T> List<T>(WheelReading mark, string name) =>
            (List<T>)typeof(WheelReading).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mark);

        internal static void Surfaces(GroundReply reply, int count)
        {
            var survey = reply.Wheels;
            Assert.Equal(8, survey.Readings.Count);
            survey.Incomplete = false;
            survey.Samples = 8 * count;
            survey.Casts = survey.Samples * 3;
            foreach (var mark in survey.Readings)
            {
                var hits = List<SurfaceHit>(mark, "Surfaces");
                var poses = List<MatrixD>(mark, "SupportWorlds");
                hits.Clear(); poses.Clear();
                for (int i = 0; i < count; i++)
                {
                    hits.Add(new SurfaceHit { Kind = SurfaceKind.Grid, Id = 900 + i, Point = mark.Hub - Vector3D.Up });
                    poses.Add(MatrixD.Identity);
                }
                mark.Hit = count == 1 ? hits[0] : null;
                mark.Gap = count == 1 ? null : 0.25;
            }
        }

        [Theory]
        [InlineData(1, 1, 0, 0, 1394, 64, true)]
        [InlineData(64, 1, 0, 0, 3725, 64, true)]
        [InlineData(64, 40, 0, 0, 4076, 64, true)]
        [InlineData(64, 128, 0, 0, 3102, 64, false)]
        [InlineData(64, 128, 8, 1, 4086, 42, false)]
        [InlineData(64, 128, 8, 3, 113, 0, false)]
        [InlineData(9, 1, 8, 3, 4094, 31, true)]
        // A single extra character in the three labels leaves room for
        // only six dots. C must switch to B, and B must refuse.
        [InlineData(9, 33, 8, 3, 4094, 7, true)]
        [InlineData(9, 34, 8, 3, 4093, 25, false)]
        [InlineData(64, 86, 8, 2, 4096, 7, false)]
        [InlineData(64, 87, 8, 2, 113, 0, false)]
        public void ProductionPacketBudget(int grids, int labels, int tyres, int surfaces, int size, int dots, bool local)
        {
            var source = Fit(grids, labels, tyres);
            if (tyres > 0) Surfaces(source, surfaces);
            var packet = GroundWire.Reply(Inspect, source);
            Assert.InRange(packet.Length, 1, ReportWire.MaxPacket);
            var decoded = GroundWire.ReadReply(packet, Inspect);
            Assert.NotNull(decoded);
            Assert.Equal(size, packet.Length);
            if (dots == 0)
            {
                Assert.Equal(GroundStatus.Budget, decoded.Status);
                Assert.False(decoded.Reusable);
                Assert.Null(decoded.Identity);
                Assert.Null(decoded.Fit);
                return;
            }
            Assert.Equal(GroundStatus.Ready, decoded.Status);
            Assert.True(decoded.Reusable);
            Assert.Equal(local, decoded.Fit != null);
            Assert.Equal(source.Identity.Name, decoded.Identity.Name);
            Assert.Equal(grids, decoded.Identity.Count);
            Assert.Equal(tyres, decoded.Wheels.Readings.Count);
            Assert.All(decoded.Wheels.Readings, mark =>
            {
                Assert.Equal(surfaces, List<SurfaceHit>(mark, "Surfaces").Count);
                Assert.Equal(surfaces, List<MatrixD>(mark, "SupportWorlds").Count);
                Assert.Equal(surfaces == 1, mark.Hit.HasValue);
            });
            Assert.Equal(dots, decoded.Trace.Count);
            Assert.Equal(source.Trace.Total, decoded.Trace.Total);
            Assert.Equal(source.Trace.Low, decoded.Trace.Low);
            Assert.Equal(source.Trace.High, decoded.Trace.High);
            for (int i = 0; i < 7; i++)
                Assert.InRange(Vector3D.Distance(source.Trace.Points[i], decoded.Trace.Points[i]), 0, 0.0001);
            if (!local) return;
            Assert.Equal(grids - 1, decoded.Fit.Count);
            foreach (float offset in new[] { -12f, -1.75f, -0.5f, 0, 2 })
            {
                var old = source.Fit.Evaluate(offset, out var a);
                var fresh = decoded.Fit.Evaluate(offset, out var b);
                Assert.Equal(old, fresh);
                Assert.Equal(a.HasValue, b.HasValue);
                if (a.HasValue) Assert.InRange(Vector3D.Distance(a.Value, b.Value), 0, 0.0001);
            }
        }

        [Theory]
        [InlineData("chassis")]
        [InlineData("casts")]
        [InlineData("missing")]
        [InlineData("distant")]
        public void ConfirmedCoverageRequiresMatchingWheelsAndPhysicalHits(string fault)
        {
            var source = Fit(9, 1, 8);
            Surfaces(source, 1);
            var survey = source.Wheels;
            var mark = survey.Readings[0];
            switch (fault)
            {
                case "chassis":
                    mark.Grid = source.Identity.Reference;
                    mark.Cell = new Vector3I(123, 456, 789);
                    break;
                case "casts": survey.Casts = 8; break;
                case "missing":
                    survey.Readings.Clear();
                    survey.Total = survey.Samples = survey.Casts = 0;
                    break;
                case "distant":
                    var surfaces = List<SurfaceHit>(mark, "Surfaces");
                    var hit = surfaces[0];
                    hit.Point += Vector3D.Up * 5000000;
                    surfaces[0] = hit;
                    break;
            }
            Assert.Null(GroundWire.ReadReply(GroundWire.Reply(Inspect, source), Inspect));
        }

        [Fact]
        public void CorruptFitAndDuplicateWheelDoNotFallBackToServerMode()
        {
            var source = Fit(9, 1, 8);
            Surfaces(source, 1);
            var first = source.Wheels.Readings[0];
            var second = source.Wheels.Readings[1];
            long other = second.Grid;
            second.Grid = first.Grid;
            Assert.Null(GroundWire.ReadReply(GroundWire.Reply(Inspect, source), Inspect));
            second.Grid = other;
            source.Wheels.Casts = 73;
            Assert.Null(GroundWire.ReadReply(GroundWire.Reply(Inspect, source), Inspect));
            source.Wheels.Casts = 24;
            var bytes = GroundWire.Reply(Inspect, source);
            Assert.NotNull(GroundWire.ReadReply(bytes, Inspect));
            // Six survey bytes plus eight wheel records with one support pose each.
            int lastCheck = bytes.Length - 6 - 8 * (51 + 21 + 72) - 28;
            foreach (int i in new[] { 0, 4, 12, 16 })
            {
                var malformed = bytes.ToArray();
                for (int j = 0; j < (i == 4 ? 8 : 4); j++) malformed[lastCheck + i + j] = 255;
                Assert.Null(GroundWire.ReadReply(malformed, Inspect));
            }
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(160, false)]
        public void TrackedChecksBeyondTheLiveGroupAndEarlyCopyFailure(int count, bool local)
        {
            var service = Warehouse();
            _world.Parent = _world.Target = Member(10);
            // The component at the live reference is the only replicated
            // member. All other components still matter to a fresh spawn.
            _shed.Grids.RemoveAt(1);
            for (int i = 0; i < count; i++)
                _shed.Grids.Add(new GridMeasure
                {
                    Blocks = 1, BlocksInFile = 1, Large = false,
                    Box = new BoundingBox(new Vector3(0, _shed.Box.Min.Y + 1, 0), new Vector3(2, 5, 2))
                });
            _shed.Components = Enumerable.Range(0, count + 1).ToArray();
            var planet = new PlanetGround { Id = 91, Centre = new Vector3D(0, -60000, 0), Terrain = new FlatTerrain(5) };
            GroundReply answer = null;
            var ground = new GroundService(service, _ => planet, new WorldSettings())
            {
                Completed = (_, r) => answer = r, Fault = ex => throw ex
            };
            GroundReply Run(GroundTicket ticket)
            {
                answer = null;
                var admission = ground.Submit(_local, ticket.Request);
                Assert.True(admission.Status == GroundStatus.Queued, admission.Error);
                for (int i = 0; i < 600 && answer == null; i++) ground.Update();
                Assert.Equal(GroundStatus.Ready, answer.Status);
                return GroundWire.ReadReply(GroundWire.Reply(ticket, answer), ticket);
            }
            var first = Run(Inspect);
            Assert.Equal(count, answer.Fit.Count);
            Assert.Equal(FrameSource.Tracked, first.Identity.Source);
            Assert.Equal(FrameNotice.OtherGroupsRespawn, first.Identity.Notice);
            Assert.Equal(local, first.Fit != null);
            Assert.True(first.Reusable);
            var copy = new GroundTicket(_key, Guid.NewGuid(), new GroundRequest
            {
                Number = 2, Action = GroundAction.Copy, Trial = first.Trial, Revision = first.Revision, Offset = -2
            });
            var failed = Run(copy);
            Assert.Equal(GroundDecision.Rejected, failed.Decision);
            Assert.Equal(StandingFailure.SmallGrid, failed.Standing.Code);
            Assert.Equal(1, failed.Standing.CheckedGrids);
            Assert.NotNull(failed.Obstruction);
            Assert.False(failed.Reusable);
            Assert.Null(failed.Fit);
        }

        [Fact]
        public void PosesAreCarriedForATrackedPieceOnly()
        {
            // The flags stand after the ticket and what the trial is: see Writer.Snapshot.
            foreach (bool tracked in new[] { true, false })
            {
                var source = tracked ? TrackedFit() : Fit(9, 1);
                var bytes = GroundWire.Reply(Inspect, source);
                var read = GroundWire.ReadReply(bytes, Inspect);
                Assert.Equal(tracked, read.Identity.HasPoses);
                Assert.Equal(tracked, source.Identity.HasPoses);
                if (tracked) continue;
                int flags = Array.IndexOf(bytes, (byte)FrameSource.Live, 22);
                while (!(bytes[flags + 1] == (byte)FrameNotice.LiveHelpers && BitConverter.ToInt64(bytes, flags + 2) == source.Identity.Hit)) flags++;
                bytes[flags - 1] |= 16;
                Assert.Null(GroundWire.ReadReply(bytes, Inspect));
            }
        }

        private GroundReply TrackedFit()
        {
            var service = Warehouse();
            Tips("Shed");
            _world.Parent = _world.Target = Member(10);
            var planet = new PlanetGround { Id = 91, Centre = new Vector3D(0, -60000, 0), Terrain = new FlatTerrain(5) };
            GroundReply answer = null;
            var ground = new GroundService(service, _ => planet, new WorldSettings())
            {
                Completed = (_, r) => answer = r, Fault = ex => throw ex
            };
            Assert.Equal(GroundStatus.Queued, ground.Submit(_local, Inspect.Request).Status);
            for (int i = 0; i < 600 && answer == null; i++) ground.Update();
            return answer;
        }

        [Fact]
        public void IncompletePassingCheckPrefixesAreRejectedWithoutThrowing()
        {
            var bytes = GroundWire.Reply(Inspect, Fit(9, 1));
            Assert.Equal(8, GroundWire.ReadReply(bytes, Inspect).Fit.Count);
            for (int count = 0; count < 8; count++)
                Assert.Null(GroundWire.ReadReply(ShortenChecks(bytes, count), Inspect));
        }

        // Eight 28-byte checks followed by the empty six-byte wheel survey.
        internal static byte[] ShortenChecks(byte[] bytes, int count)
        {
            int start = bytes.Length - 6 - 8 * 28;
            Assert.Equal(8, bytes[start - 2]);
            var shortened = bytes.Take(start + count * 28).Concat(bytes.Skip(bytes.Length - 6)).ToArray();
            shortened[start - 2] = (byte)count;
            return shortened;
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(9, 1)]
        [InlineData(9, 3)]
        [InlineData(20, 0)]
        public void MutatingReplyBytesNeverEscapesTheDecoder(int grids, int surfaces)
        {
            var source = Fit(grids, 1, surfaces == 0 ? 0 : 8);
            if (surfaces != 0) Surfaces(source, surfaces);
            var ticket = Inspect;
            var bytes = GroundWire.Reply(ticket, source);
            Assert.NotNull(GroundWire.ReadReply(bytes, ticket));
            // Some mutations are still valid values. Every mutation must
            // either decode or return null, including changed prefix counts.
            for (int i = 22; i < bytes.Length; i++)
            {
                byte original = bytes[i];
                bytes[i] ^= 0xff;
                GroundWire.ReadReply(bytes, ticket);
                bytes[i] = original;
            }
        }

        [Fact]
        public void NonReusableReplyOmitsEvenASmallFit()
        {
            var source = Fit(1, 1);
            typeof(GroundReply).GetProperty(nameof(GroundReply.Reusable)).SetValue(source, false);
            var result = GroundWire.ReadReply(GroundWire.Reply(Inspect, source), Inspect);
            Assert.False(result.Reusable);
            Assert.Null(result.Fit);
            Assert.Equal(source.Standing, result.Standing);
        }

        [Fact]
        public void TruncatedTrailingMismatchedAndNonFiniteResultsHaveNoAuthority()
        {
            var result = Fit(1, 1);
            var bytes = GroundWire.Reply(Inspect, result);
            Assert.DoesNotContain("GroundOffset", Encoding.UTF8.GetString(bytes));
            Assert.NotNull(GroundWire.ReadReply(bytes, Inspect));
            foreach (var bad in Damaged(bytes)) Assert.Null(GroundWire.ReadReply(bad, Inspect));
            Assert.Null(GroundWire.ReadReply(bytes, new GroundTicket(Guid.NewGuid(), _id, Inspect.Request)));
            Assert.Null(GroundWire.ReadReply(bytes, new GroundTicket(_key, Guid.NewGuid(), Inspect.Request)));
            foreach (int i in new[] { 4, 5, 38, 46, 47, 80, 81 })
            {
                var bad = bytes.ToArray();
                bad[i] = 255;
                Assert.Null(GroundWire.ReadReply(bad, Inspect));
            }
            BitConverter.GetBytes(float.NaN).CopyTo(bytes, 72);
            Assert.Null(GroundWire.ReadReply(bytes, Inspect));
        }
    }
}
