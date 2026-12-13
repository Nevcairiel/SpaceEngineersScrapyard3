using System;
using VRageMath;

namespace Scrapyard.SignalProbe
{
    internal enum Test : byte
    {
        Join,
        Show,
        Large,
        Split,
        Clear
    }

    /// <summary>
    /// Test traffic only. A request has join number zero and carries a direction.
    /// Replies carry a point. Every long message has a known, nonconstant tail
    /// so a successful callback alone cannot pass the size check.
    /// </summary>
    internal sealed class ProbePacket
    {
        private const int Header = 44;

        public long Nonce;
        public int Sequence;
        public Test Test;
        public int Join;
        public Vector3D Vector;

        private int Size
        {
            get { return Join == 0 ? Header : Test == Test.Large ? 4096 : Test == Test.Split ? 2048 : Header; }
        }

        public byte[] Pack(int part)
        {
            var bytes = new byte[Size];
            bytes[0] = 0x53;
            bytes[1] = 0x31;
            bytes[2] = (byte)Test;
            bytes[3] = (byte)part;
            BitConverter.GetBytes(Nonce).CopyTo(bytes, 4);
            BitConverter.GetBytes(Sequence).CopyTo(bytes, 12);
            BitConverter.GetBytes(Join).CopyTo(bytes, 16);
            BitConverter.GetBytes(Vector.X).CopyTo(bytes, 20);
            BitConverter.GetBytes(Vector.Y).CopyTo(bytes, 28);
            BitConverter.GetBytes(Vector.Z).CopyTo(bytes, 36);
            for (int i = Header; i < bytes.Length; i++)
                bytes[i] = Pattern(i, part);
            return bytes;
        }

        private byte Pattern(int i, int part)
        {
            return unchecked((byte)(i * 31 + (i >> 8) + Sequence + part * 71));
        }

        public static ProbePacket Read(byte[] bytes, out int part)
        {
            part = 0;
            if (bytes == null || bytes.Length < Header || bytes.Length > 4096 ||
                bytes[0] != 0x53 || bytes[1] != 0x31 || bytes[2] > (byte)Test.Clear)
                return null;

            part = bytes[3];
            var packet = new ProbePacket
            {
                Test = (Test)bytes[2],
                Nonce = BitConverter.ToInt64(bytes, 4),
                Sequence = BitConverter.ToInt32(bytes, 12),
                Join = BitConverter.ToInt32(bytes, 16),
                Vector = new Vector3D(BitConverter.ToDouble(bytes, 20), BitConverter.ToDouble(bytes, 28),
                    BitConverter.ToDouble(bytes, 36))
            };
            if (bytes.Length != packet.Size || packet.Sequence <= 0 || packet.Join < 0 ||
                !packet.Vector.IsValid() || (part != 0 && !(part == 1 && packet.Test == Test.Split && packet.Join > 0)))
                return null;

            for (int i = Header; i < bytes.Length; i++)
                if (bytes[i] != packet.Pattern(i, part))
                    return null;
            return packet;
        }

        public string Description(int part)
        {
            return Test + " #" + Sequence + " join=" + Join + " part=" + (part + 1) + " bytes=" + Size;
        }
    }
}
