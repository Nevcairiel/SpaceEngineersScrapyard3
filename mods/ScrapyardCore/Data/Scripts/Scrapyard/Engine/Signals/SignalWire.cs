using System;
using System.Collections.Generic;
using System.Text;
using Scrapyard.Engine.Content;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
    /// <summary>The three world settings needed to draw a set. No server state is shared.</summary>
    public struct SignalDisplay
    {
        public double Range;
        public int IntervalSeconds;
        public int VisibleSeconds;

        public SignalDisplay(SignalSettings settings)
        {
            Range = settings.VisibleRange;
            IntervalSeconds = settings.IntervalSeconds;
            VisibleSeconds = settings.VisibleSeconds;
        }

        public double DeliveryLimitSquared
        {
            get { return (2 * Range) * (2 * Range); }
        }

        public bool Valid
        {
            get
            {
                return Range > 0 && !double.IsInfinity(DeliveryLimitSquared)
                    && VisibleSeconds > 0 && VisibleSeconds <= IntervalSeconds;
            }
        }

        public bool Same(SignalDisplay other)
        {
            return Range == other.Range && IntervalSeconds == other.IntervalSeconds && VisibleSeconds == other.VisibleSeconds;
        }
    }

    public enum SignalKind : byte
    {
        Register = 1, State = 2, Part = 3, Unavailable = 4, Confirm = 5
    }

    /// <summary>One checked reply. Only part zero carries the display settings.</summary>
    public sealed class SignalReply
    {
        public SignalKind Kind;
        public bool Enabled;
        public long Revision, Sequence;
        public int Index, Parts, Total;
        public SignalDisplay Display;
        public SignalMarker[] Markers;
    }

    /// <summary>Version 2. Little endian, whole records, one connection GUID on every message.</summary>
    public static class SignalWire
    {
        public const ushort Channel = 21338;
        public const int MaxBytes = 4096;
        public const int MaxParts = 64;
        private const int Prefix = 22;
        private const byte Version = 2;
        private const int SequenceOffset = Prefix + 8;
        private const int IndexOffset = SequenceOffset + 8;
        private const int PartsOffset = IndexOffset + 2;
        private const int TotalOffset = PartsOffset + 2;
        private const int CountOffset = TotalOffset + 4;
        private const int Header = CountOffset + 2;
        private const int SettingsBytes = 16;
        private const int FixedMarkerBytes = 36;
        internal const int MaxRecords = (MaxBytes - Header) / (FixedMarkerBytes + 1);
        internal const int FirstRecords = (MaxBytes - Header - SettingsBytes) / (FixedMarkerBytes + 1);
        public const int MaxMarkers = FirstRecords + MaxRecords * (MaxParts - 1);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static byte[] Message(Guid key, SignalKind kind, int size)
        {
            var bytes = new byte[size];
            bytes[0] = (byte)'S';
            bytes[1] = (byte)'Y';
            bytes[2] = (byte)'S';
            bytes[3] = (byte)'G';
            bytes[4] = Version;
            bytes[5] = (byte)kind;
            key.ToByteArray().CopyTo(bytes, 6);
            return bytes;
        }

        internal static bool WrongVersion(byte[] bytes)
        {
            return bytes != null && bytes.Length >= Prefix && bytes.Length <= MaxBytes &&
                bytes[0] == 'S' && bytes[1] == 'Y' && bytes[2] == 'S' && bytes[3] == 'G' && bytes[4] != Version;
        }

        private static bool ReadKey(byte[] bytes, out Guid key)
        {
            key = Guid.Empty;
            if (bytes == null || bytes.Length < Prefix || bytes.Length > MaxBytes ||
                bytes[0] != 'S' || bytes[1] != 'Y' || bytes[2] != 'S' || bytes[3] != 'G' || bytes[4] != Version)
                return false;

            var id = new byte[16];
            Buffer.BlockCopy(bytes, 6, id, 0, 16);
            key = new Guid(id);
            return key != Guid.Empty;
        }

        public static byte[] Register(Guid key)
        {
            return Message(key, SignalKind.Register, Prefix);
        }

        public static bool ReadRegistration(byte[] bytes, out Guid key)
        {
            return ReadKey(bytes, out key) && bytes.Length == Prefix && bytes[5] == (byte)SignalKind.Register;
        }

        public static byte[] State(Guid key, long revision, bool enabled)
        {
            var bytes = Message(key, SignalKind.State, Prefix + 9);
            Put(bytes, Prefix, revision);
            bytes[Prefix + 8] = enabled ? (byte)1 : (byte)0;
            return bytes;
        }

        public static byte[] Confirm(Guid key, long revision)
        {
            var bytes = Message(key, SignalKind.Confirm, Prefix + 8);
            Put(bytes, Prefix, revision);
            return bytes;
        }

        public static bool ReadConfirmation(byte[] bytes, out Guid key, out long revision)
        {
            revision = 0;
            if (!ReadKey(bytes, out key) || bytes.Length != Prefix + 8 || bytes[5] != (byte)SignalKind.Confirm)
                return false;
            revision = Get(bytes, Prefix);
            return revision > 0;
        }

        // All integer fields and IEEE double bits use the same byte order.
        private static void Put(byte[] bytes, int at, long value, int width = 8)
        {
            for (int i = 0; i < width; i++)
            {
                bytes[at + i] = (byte)value;
                value >>= 8;
            }
        }

        private static long Get(byte[] bytes, int at, int width = 8)
        {
            long value = 0;
            for (int i = width - 1; i >= 0; i--)
                value = (value << 8) | bytes[at + i];
            return value;
        }

        /// <summary>Null for invalid local data. Overflow returns one unavailable message, never a partial set.</summary>
        public static byte[][] Pack(Guid key, long revision, long sequence, SignalDisplay display, List<SignalMarker> markers)
        {
            if (key == Guid.Empty || revision <= 0 || sequence <= 0 || !display.Valid)
                return null;

            // Finish sizing before allocating packet buffers. A persistently oversized set
            // needs only a small status message, even when it nearly fills 64 parts.
            var ends = new List<int>();
            var sizes = new List<int>();
            var ids = new HashSet<long>();
            int size = Header + SettingsBytes;
            try
            {
                for (int i = 0; i < markers.Count; i++)
                {
                    SignalMarker marker = markers[i];
                    if (!ids.Add(marker.Id) || !marker.Centre.IsValid() || marker.Colour < 0 || marker.Colour > 0xffffff ||
                        marker.Label == null || DefinitionBuilder.SignalLabel(marker.Label) != marker.Label)
                        return null;

                    int length = FixedMarkerBytes + Utf8.GetByteCount(marker.Label);
                    if (size + length > MaxBytes)
                    {
                        if (ends.Count == MaxParts - 1)
                        {
                            var unavailable = Message(key, SignalKind.Unavailable, SequenceOffset + 8);
                            Put(unavailable, Prefix, revision);
                            Put(unavailable, SequenceOffset, sequence);
                            return new[] { unavailable };
                        }
                        ends.Add(i);
                        sizes.Add(size);
                        size = Header;
                    }
                    size += length;
                }
                ends.Add(markers.Count);
                sizes.Add(size);
                var packets = new byte[ends.Count][];
                for (int i = 0; i < packets.Length; i++)
                {
                    int first = i == 0 ? 0 : ends[i - 1];
                    packets[i] = Part(key, revision, sequence, i, sizes[i], display, markers, first, ends[i]);
                    Put(packets[i], PartsOffset, packets.Length, 2);
                }
                return packets;
            }
            catch (EncoderFallbackException)
            {
                return null;
            }
        }

        private static byte[] Part(Guid key, long revision, long sequence, int index, int size, SignalDisplay display,
            List<SignalMarker> markers, int first, int end)
        {
            var bytes = Message(key, SignalKind.Part, size);
            Put(bytes, Prefix, revision);
            Put(bytes, SequenceOffset, sequence);
            Put(bytes, IndexOffset, index, 2);
            // The caller fills in the final part count.
            Put(bytes, TotalOffset, markers.Count, 4);
            Put(bytes, CountOffset, end - first, 2);
            int at = Header;
            if (index == 0)
            {
                Put(bytes, at, BitConverter.DoubleToInt64Bits(display.Range));
                Put(bytes, at + 8, display.IntervalSeconds, 4);
                Put(bytes, at + 12, display.VisibleSeconds, 4);
                at += SettingsBytes;
            }

            for (int i = first; i < end; i++)
            {
                SignalMarker marker = markers[i];
                Put(bytes, at, marker.Id);
                Put(bytes, at + 8, BitConverter.DoubleToInt64Bits(marker.Centre.X));
                Put(bytes, at + 16, BitConverter.DoubleToInt64Bits(marker.Centre.Y));
                Put(bytes, at + 24, BitConverter.DoubleToInt64Bits(marker.Centre.Z));
                bytes[at + 32] = (byte)(marker.Colour >> 16);
                bytes[at + 33] = (byte)(marker.Colour >> 8);
                bytes[at + 34] = (byte)marker.Colour;
                int length = Utf8.GetBytes(marker.Label, 0, marker.Label.Length, bytes, at + FixedMarkerBytes);
                bytes[at + 35] = (byte)length;
                at += FixedMarkerBytes + length;
            }
            return bytes;
        }

        public static bool IsUnavailable(byte[][] packets)
        {
            return packets.Length == 1 && packets[0][5] == (byte)SignalKind.Unavailable;
        }

        /// <summary>Check the entire packet before it can affect the receiver's sequence.</summary>
        public static SignalReply ReadReply(byte[] bytes, Guid expected)
        {
            Guid key;
            if (!ReadKey(bytes, out key) || key != expected)
                return null;

            if (bytes.Length < Prefix + 8) return null;
            var reply = new SignalReply { Kind = (SignalKind)bytes[5], Revision = Get(bytes, Prefix) };
            if (reply.Revision <= 0) return null;
            if (reply.Kind == SignalKind.State)
            {
                if (bytes.Length != Prefix + 9 || bytes[Prefix + 8] > 1)
                    return null;
                reply.Enabled = bytes[Prefix + 8] == 1;
                return reply;
            }

            if (bytes.Length < SequenceOffset + 8)
                return null;
            reply.Sequence = Get(bytes, SequenceOffset);
            if (reply.Sequence <= 0)
                return null;
            if (reply.Kind == SignalKind.Unavailable)
                return bytes.Length == SequenceOffset + 8 ? reply : null;
            if (reply.Kind != SignalKind.Part || bytes.Length < Header)
                return null;

            reply.Index = (int)Get(bytes, IndexOffset, 2);
            reply.Parts = (int)Get(bytes, PartsOffset, 2);
            long total = Get(bytes, TotalOffset, 4);
            int count = (int)Get(bytes, CountOffset, 2);
            int others = reply.Parts - 1;
            if (reply.Parts < 1 || reply.Parts > MaxParts || reply.Index >= reply.Parts ||
                count > (reply.Index == 0 ? FirstRecords : MaxRecords) || (count == 0 && others != 0) ||
                total < count + others || total > count + others * MaxRecords - (reply.Index == 0 ? 0 : MaxRecords - FirstRecords))
                return null;

            reply.Total = (int)total;
            int at = Header;
            if (reply.Index == 0)
            {
                if (bytes.Length < Header + SettingsBytes)
                    return null;
                reply.Display = new SignalDisplay
                {
                    Range = BitConverter.Int64BitsToDouble(Get(bytes, at)),
                    IntervalSeconds = (int)Get(bytes, at + 8, 4),
                    VisibleSeconds = (int)Get(bytes, at + 12, 4)
                };
                if (!reply.Display.Valid)
                    return null;
                at += SettingsBytes;
            }

            if (bytes.Length - at < count * (FixedMarkerBytes + 1))
                return null;
            reply.Markers = new SignalMarker[count];
            var ids = new HashSet<long>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (bytes.Length - at < FixedMarkerBytes)
                        return null;
                    long id = Get(bytes, at);
                    var centre = new Vector3D(BitConverter.Int64BitsToDouble(Get(bytes, at + 8)),
                        BitConverter.Int64BitsToDouble(Get(bytes, at + 16)), BitConverter.Int64BitsToDouble(Get(bytes, at + 24)));
                    int colour = (bytes[at + 32] << 16) | (bytes[at + 33] << 8) | bytes[at + 34];
                    int length = bytes[at + 35];
                    at += FixedMarkerBytes;
                    if (!ids.Add(id) || !centre.IsValid() || length < 1 || length > DefinitionBuilder.MaxLabelBytes ||
                        length > bytes.Length - at)
                        return null;
                    string label = Utf8.GetString(bytes, at, length);
                    if (DefinitionBuilder.SignalLabel(label) != label)
                        return null;
                    reply.Markers[i] = new SignalMarker { Id = id, Centre = centre, Colour = colour, Label = label };
                    at += length;
                }
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
            return at == bytes.Length ? reply : null;
        }
    }
}
