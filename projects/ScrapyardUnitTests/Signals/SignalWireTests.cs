using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Signals;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalWireTests
    {
        private static readonly Guid Key = new Guid("03020100-0504-0706-0809-0a0b0c0d0e0f");
        private static readonly SignalDisplay Display = new SignalDisplay(new SignalSettings());

        internal static List<SignalMarker> Markers(int count, string label = "Salvage")
        {
            return Enumerable.Range(1, count).Select(i => new SignalMarker
            {
                Id = i, Centre = new Vector3D(1, -2, 0), Colour = 0xffc341, Label = label
            }).ToList();
        }

        private static byte[] Packet(string label = "Salvage")
        {
            return Assert.Single(SignalWire.Pack(Key, 1, Display, Markers(1, label)));
        }

        [Fact]
        public void VersionOneHasExactBytesForAllFields()
        {
            byte[] request = { 83, 89, 83, 71, 1, 1, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };
            Assert.Equal(request, SignalWire.Register(Key));
            Assert.True(SignalWire.ReadRegistration(request, out Guid read));
            Assert.Equal(Key, read);
            request[5] = 2;
            Assert.Equal(request.Concat(new byte[] { 1 }), SignalWire.Acknowledge(Key, true));
            request[5] = 3;
            byte[] body =
            {
                1,0,0,0,0,0,0,0, 0,0, 1,0, 1,0,0,0, 1,0,
                0,0,0,0,0,0x40,0xbf,0x40, 15,0,0,0, 3,0,0,0,
                1,0,0,0,0,0,0,0, 0,0,0,0,0,0,0xf0,0x3f,
                0,0,0,0,0,0,0,0xc0, 0,0,0,0,0,0,0,0,
                0xff,0xc3,0x41, 3,0xe2,0x82,0xac
            };
            Assert.Equal(request.Concat(body), Packet("€"));
            SignalReply reply = SignalWire.ReadReply(request.Concat(body).ToArray(), Key);
            Assert.True(Display.Same(reply.Display));
            Assert.Equal(Markers(1, "€")[0], Assert.Single(reply.Markers));
            request[5] = 4;
            byte[] unavailable = request.Concat(new byte[] { 9,0,0,0,0,0,0,0 }).ToArray();
            Assert.Equal(SignalKind.Unavailable, SignalWire.ReadReply(unavailable, Key).Kind);
            Assert.Equal(9, SignalWire.ReadReply(unavailable, Key).Sequence);
        }

        [Theory]
        [InlineData(0, 7, 1)]
        [InlineData(40, 64, 1)]
        [InlineData(41, 64, 2)]
        [InlineData(93, 7, 1)]
        [InlineData(94, 7, 2)]
        [InlineData(109, 1, 1)]
        [InlineData(2560, 64, 64)]
        [InlineData(6015, 7, 64)]
        [InlineData(6976, 1, 64)]
        public void WholeRecordsFillPartsInOrder(int count, int length, int parts)
        {
            var markers = Markers(count, length == 7 ? "Salvage" : new string('x', length));
            byte[][] packets = SignalWire.Pack(Key, long.MaxValue, Display, markers);
            Assert.Equal(parts, packets.Length);
            var all = new List<SignalMarker>();
            for (int i = 0; i < parts; i++)
            {
                Assert.InRange(packets[i].Length, 40, 4096);
                SignalReply part = SignalWire.ReadReply(packets[i], Key);
                Assert.Equal(long.MaxValue, part.Sequence);
                Assert.Equal(parts, part.Parts);
                Assert.Equal(i, part.Index);
                Assert.Equal(count, part.Total);
                all.AddRange(part.Markers);
            }
            Assert.Equal(markers, all);
        }

        [Theory]
        [InlineData(2561, 64)]
        [InlineData(6016, 7)]
        [InlineData(6977, 1)]
        public void ExcessProducesOnlyUnavailable(int count, int length)
        {
            var bytes = Assert.Single(SignalWire.Pack(Key, 7, Display, Markers(count, new string('w', length))));
            Assert.Equal(30, bytes.Length);
            Assert.Equal(SignalKind.Unavailable, SignalWire.ReadReply(bytes, Key).Kind);
        }

        [Fact]
        public void ExactFitAndOneByteTooMany()
        {
            var markers = Markers(40, new string('é', 32));
            markers.Add(new SignalMarker { Id = long.MinValue, Label = "ABCD" });
            var bytes = Assert.Single(SignalWire.Pack(Key, 1, Display, markers));
            Assert.Equal(4096, bytes.Length);
            Assert.Equal(markers, SignalWire.ReadReply(bytes, Key).Markers);
            // Extend the last label and its length together. Only the packet budget rejects this.
            byte[] oversized = bytes.Concat(new[] { (byte)'E' }).ToArray();
            oversized[bytes.Length - 5] = 5;
            Assert.Null(SignalWire.ReadReply(oversized, Key));
            markers[40] = new SignalMarker { Id = long.MinValue, Label = "ABCDE" };
            var parts = SignalWire.Pack(Key, 2, Display, markers);
            Assert.Equal(2, parts.Length);
            Assert.Equal(long.MinValue, Assert.Single(SignalWire.ReadReply(parts[1], Key).Markers).Id);
        }

        [Fact]
        public void AllTruncationsAndTrailingBytesAreRejected()
        {
            byte[] request = SignalWire.Register(Key);
            for (int i = 0; i < request.Length; i++)
                Assert.False(SignalWire.ReadRegistration(request.Take(i).ToArray(), out _));
            Assert.False(SignalWire.ReadRegistration(request.Concat(new byte[1]).ToArray(), out _));
            Assert.False(SignalWire.ReadRegistration(SignalWire.Register(Guid.Empty), out _));
            Assert.Null(SignalWire.ReadReply(null, Key));
            Assert.Null(SignalWire.ReadReply(Packet(), Guid.NewGuid()));
            var cases = SignalWire.Pack(Key, 1, Display, Markers(94)).Concat(new[]
            {
                SignalWire.Acknowledge(Key, true),
                SignalWire.Pack(Key, 2, Display, Markers(6977, "a"))[0]
            });
            foreach (byte[] bytes in cases)
            {
                for (int i = 0; i < bytes.Length; i++)
                    Assert.Null(SignalWire.ReadReply(bytes.Take(i).ToArray(), Key));
                Assert.Null(SignalWire.ReadReply(bytes.Concat(new byte[1]).ToArray(), Key));
            }
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(4, 2)]
        [InlineData(5, 0)]
        [InlineData(22, 0)]
        [InlineData(29, 128)]
        [InlineData(30, 1)]
        [InlineData(32, 0)]
        [InlineData(32, 65)]
        [InlineData(32, 2)]
        [InlineData(34, 2)]
        [InlineData(37, 255)]
        [InlineData(38, 0)]
        [InlineData(39, 255)]
        [InlineData(47, 255)]
        [InlineData(48, 0)]
        [InlineData(52, 16)]
        [InlineData(52, 0)]
        [InlineData(71, 127)]
        [InlineData(91, 0)]
        [InlineData(91, 65)]
        [InlineData(92, 0)]
        [InlineData(92, 32)]
        [InlineData(98, 32)]
        [InlineData(92, 195)]
        public void DamagedFieldsAreRefused(int offset, byte value)
        {
            byte[] bytes = Packet();
            bytes[offset] = value;
            Assert.Null(SignalWire.ReadReply(bytes, Key));
        }

        [Fact]
        public void EnforceSinglePartEmptyAndUniqueIds()
        {
            byte[] empty = SignalWire.Pack(Key, 1, Display, Markers(0))[0];
            empty[32] = 2;
            empty[34] = 1;
            Assert.Null(SignalWire.ReadReply(empty, Key));
            byte[] two = SignalWire.Pack(Key, 2, Display, Markers(2))[0];
            two[56 + 43] = 1;
            Assert.Null(SignalWire.ReadReply(two, Key));
            byte[] ack = SignalWire.Acknowledge(Key, false);
            ack[22] = 2;
            Assert.Null(SignalWire.ReadReply(ack, Key));
            Assert.Equal("\uFFFD", SignalWire.ReadReply(Packet("\uFFFD"), Key).Markers[0].Label);
        }

        [Fact]
        public void BadLocalDataProducesNoPart()
        {
            var markers = Markers(94);
            foreach (string label in new[] { null, "", "\n", " space", "x\u200B", "\uD800", new string('x', 65) })
            {
                markers[93] = new SignalMarker { Id = 94, Label = label };
                Assert.Null(SignalWire.Pack(Key, 1, Display, markers));
            }
            markers[93] = markers[0];
            Assert.Null(SignalWire.Pack(Key, 1, Display, markers));
            markers[93] = new SignalMarker { Id = 94, Label = "A", Colour = 0x1000000 };
            Assert.Null(SignalWire.Pack(Key, 1, Display, markers));
            markers[93] = new SignalMarker { Id = 94, Label = "A", Centre = new Vector3D(double.NaN) };
            Assert.Null(SignalWire.Pack(Key, 1, Display, markers));
            foreach (double range in new[] { double.NaN, 0, -1, double.MaxValue, double.PositiveInfinity })
            {
                var display = Display;
                display.Range = range;
                Assert.Null(SignalWire.Pack(Key, 1, display, Markers(0)));
            }
        }
    }
}
