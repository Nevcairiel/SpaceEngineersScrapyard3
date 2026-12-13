using Scrapyard.SignalProbe;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.SignalProbe
{
    public class ProbePacketTests
    {
        private static ProbePacket Reply(Test test)
        {
            return new ProbePacket
            {
                Test = test, Join = 7, Nonce = long.MinValue + 513, Sequence = 42,
                Vector = new Vector3D(1.75, -80000.625, 14.001)
            };
        }

        [Theory]
        [InlineData("Join", 0, 44)]
        [InlineData("Show", 0, 44)]
        [InlineData("Clear", 0, 44)]
        [InlineData("Large", 0, 4096)]
        [InlineData("Split", 0, 2048)]
        [InlineData("Split", 1, 2048)]
        public void RoundTrip(string name, int part, int size)
        {
            var sent = Reply((Test)System.Enum.Parse(typeof(Test), name));
            byte[] data = sent.Pack(part);
            Assert.Equal(size, data.Length);
            var received = ProbePacket.Read(data, out int actual);
            Assert.NotNull(received);
            Assert.Equal(part, actual);
            Assert.Equal(sent.Test, received.Test);
            Assert.Equal(sent.Join, received.Join);
            Assert.Equal(sent.Nonce, received.Nonce);
            Assert.Equal(sent.Sequence, received.Sequence);
            Assert.Equal(sent.Vector, received.Vector);
        }

        [Fact]
        public void RejectsTruncatedAndDamagedPayloads()
        {
            var large = Reply(Test.Large).Pack(0);
            large[4095] ^= 1;
            Assert.Null(ProbePacket.Read(large, out _));
            var split = Reply(Test.Split).Pack(1);
            split[3] = 0;
            Assert.Null(ProbePacket.Read(split, out _));
            System.Array.Resize(ref split, 2047);
            Assert.Null(ProbePacket.Read(split, out _));
            Assert.Null(ProbePacket.Read(null, out _));
            Assert.Null(ProbePacket.Read(new byte[4097], out _));
        }

        [Fact]
        public void RejectsInvalidHeaders()
        {
            var reply = Reply(Test.Show);
            var data = reply.Pack(0);
            data[0] ^= 1;
            Assert.Null(ProbePacket.Read(data, out _));
            data = reply.Pack(0);
            data[1] ^= 1;
            Assert.Null(ProbePacket.Read(data, out _));
            data = reply.Pack(0);
            data[2] = 255;
            Assert.Null(ProbePacket.Read(data, out _));
            Assert.Null(ProbePacket.Read(Reply(Test.Split).Pack(2), out _));
            reply.Join = -1;
            Assert.Null(ProbePacket.Read(reply.Pack(0), out _));
            reply.Join = 7;
            reply.Sequence = 0;
            Assert.Null(ProbePacket.Read(reply.Pack(0), out _));
            reply.Sequence = -1;
            Assert.Null(ProbePacket.Read(reply.Pack(0), out _));
        }

        [Fact]
        public void RequestsAreShortAndCannotBeSplit()
        {
            var request = Reply(Test.Split);
            request.Join = 0;
            Assert.Equal(44, request.Pack(0).Length);
            Assert.NotNull(ProbePacket.Read(request.Pack(0), out _));
            Assert.Null(ProbePacket.Read(request.Pack(1), out _));
            request.Vector.X = double.NaN;
            Assert.Null(ProbePacket.Read(request.Pack(0), out _));
        }
    }
}
