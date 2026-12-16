using System;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Settings;

namespace Scrapyard.Engine.Reports
{
    public enum ReportOperation : byte { Diagnostics = 1, Content, Errors, Settings, Theme, Structure, Pool, ThemeSlot, StructureSlot }
    public enum ReportPacket : byte { Ready = 1, Silent, Notice, Denied, Request, Part, Problem, Empty }

    public sealed class ReportRequest
    {
        public Guid Connection, Id;
        public long Number;
        public ReportOperation Operation;
        public string Name;
        public int Slot;

        public static ReportRequest Create(AdminCommand command, Guid key, long number)
        {
            if (command == null || !command.Copy) return null;
            var r = new ReportRequest { Connection = key, Id = Guid.NewGuid(), Number = number };
            switch (command.Kind)
            {
                case CommandKind.Diagnostics: r.Operation = ReportOperation.Diagnostics; break;
                case CommandKind.Content: r.Operation = ReportOperation.Content; break;
                case CommandKind.Errors: r.Operation = ReportOperation.Errors; break;
                case CommandKind.Settings:
                    if (command.Setting != null || command.Reset || command.SettingValue != null) return null;
                    r.Operation = ReportOperation.Settings;
                    r.Name = command.SettingsGroup;
                    break;
                case CommandKind.Show:
                    r.Name = command.Id;
                    r.Slot = command.Slot ?? 0;
                    if (command.Inspect == CommandField.Theme)
                        r.Operation = command.Slot.HasValue ? ReportOperation.ThemeSlot : ReportOperation.Theme;
                    else if (command.Inspect == CommandField.Structure)
                        r.Operation = command.Slot.HasValue ? ReportOperation.StructureSlot : ReportOperation.Structure;
                    else if (command.Inspect == CommandField.Pool && !command.Slot.HasValue)
                        r.Operation = ReportOperation.Pool;
                    else return null;
                    break;
                default: return null;
            }
            return r;
        }

        internal bool Valid()
        {
            if (Number <= 0 || Id == Guid.Empty || Connection == Guid.Empty || Slot < 0) return false;
            if (Operation != ReportOperation.ThemeSlot && Operation != ReportOperation.StructureSlot && Slot != 0) return false;
            if (Name != null && (string.IsNullOrWhiteSpace(Name) || Name.IndexOf('\0') >= 0)) return false;
            switch (Operation)
            {
                case ReportOperation.Diagnostics:
                case ReportOperation.Content:
                case ReportOperation.Errors: return Name == null;
                case ReportOperation.Settings:
                    if (Name == null) return true;
                    foreach (var field in SettingsCatalogue.All)
                        if (Name == field.Group) return true;
                    return false;
                case ReportOperation.StructureSlot: return Name != null && Slot > 0;
                case ReportOperation.ThemeSlot:
                case ReportOperation.Theme:
                case ReportOperation.Structure:
                case ReportOperation.Pool: return Name != null;
                default: return false;
            }
        }
    }

    // Little-endian. Control messages stop at the key. All replies to decoded
    // requests echo the full tuple. Only requests carry a selector.
    public static class ReportWire
    {
        public const ushort Channel = 21341;
        public const int Payload = 3840, MaxParts = 64, MaxPacket = 4096;
        public const int Prefix = 22, Ticket = Prefix + 25, Header = Ticket + 6;
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static void Put(byte[] data, int at, long n, int bytes)
        {
            for (int i = 0; i < bytes; i++) data[at + i] = (byte)(n >> (8 * i));
        }

        internal static long Get(byte[] data, int at, int bytes)
        {
            long n = 0;
            for (int i = 0; i < bytes; i++) n |= (long)data[at + i] << (8 * i);
            return n;
        }

        private static Guid Key(byte[] data, int at)
        {
            var bytes = new byte[16];
            Buffer.BlockCopy(data, at, bytes, 0, bytes.Length);
            return new Guid(bytes);
        }

        private static byte[] Packet(ReportPacket kind, Guid key, int length)
        {
            var bytes = new byte[length];
            bytes[0] = (byte)'S';
            bytes[1] = (byte)'Y';
            bytes[2] = (byte)'R';
            bytes[3] = (byte)'P';
            bytes[4] = 1;
            bytes[5] = (byte)kind;
            key.ToByteArray().CopyTo(bytes, 6);
            return bytes;
        }

        public static byte[] Control(ReportPacket kind, Guid key) => Packet(kind, key, Prefix);

        public static bool Is(byte[] bytes, ReportPacket kind)
        {
            return HasPrefix(bytes, kind) && bytes.Length <= MaxPacket;
        }

        internal static bool HasPrefix(byte[] bytes, ReportPacket kind)
        {
            return Family(bytes) && bytes[5] == (byte)kind;
        }

        public static bool Family(byte[] bytes)
        {
            return bytes != null && bytes.Length >= Prefix &&
                bytes[0] == 'S' && bytes[1] == 'Y' && bytes[2] == 'R' && bytes[3] == 'P' &&
                bytes[4] == 1;
        }

        public static bool ControlMatches(byte[] data, ReportPacket kind, Guid key)
        {
            return key != Guid.Empty && Is(data, kind) && data.Length == Prefix && Key(data, 6) == key;
        }

        private static byte[] Envelope(ReportPacket kind, ReportRequest request, int length)
        {
            var data = Packet(kind, request.Connection, length);
            request.Id.ToByteArray().CopyTo(data, Prefix);
            Put(data, Prefix + 16, request.Number, 8);
            data[Ticket - 1] = (byte)request.Operation;
            return data;
        }

        public static byte[] Request(ReportRequest request)
        {
            if (request == null || !request.Valid()) return null;
            string name = request.Name ?? "";
            if (name.Length > MaxPacket) return null;
            var selector = Utf8.GetBytes(name);
            if (selector.Length > MaxPacket - Ticket - 4) return null;
            var data = Envelope(ReportPacket.Request, request, Ticket + 4 + selector.Length);
            Put(data, Ticket, request.Slot, 4);
            selector.CopyTo(data, Ticket + 4);
            return data;
        }

        public static ReportRequest Read(byte[] data, Guid key)
        {
            if (!Is(data, ReportPacket.Request) || data.Length < Ticket + 4 || Key(data, 6) != key) return null;
            try
            {
                var r = new ReportRequest
                {
                    Connection = key, Id = Key(data, Prefix), Number = Get(data, Prefix + 16, 8),
                    Operation = (ReportOperation)data[Ticket - 1], Slot = (int)Get(data, Ticket, 4),
                    Name = data.Length == Ticket + 4 ? null : Utf8.GetString(data, Ticket + 4, data.Length - Ticket - 4)
                };
                return r.Valid() ? r : null;
            }
            catch (ArgumentException) { return null; }
        }

        internal static bool Matches(byte[] data, ReportRequest r)
        {
            return data.Length >= Ticket && Key(data, 6) == r.Connection && Key(data, Prefix) == r.Id &&
                Get(data, Prefix + 16, 8) == r.Number && data[Ticket - 1] == (byte)r.Operation;
        }

        public static byte[] Empty(ReportRequest request) => Envelope(ReportPacket.Empty, request, Ticket);

        public static byte[] Problem(ReportRequest request, string text)
        {
            var body = Utf8.GetBytes(CommandWire.Fit(ReportText.Safe(text), CommandWire.MostLineBytes));
            var data = Envelope(ReportPacket.Problem, request, Ticket + body.Length);
            body.CopyTo(data, Ticket);
            return data;
        }

        public static byte[] Part(ReportRequest request, byte[] body, int index)
        {
            int offset = index * Payload;
            int count = Math.Min(Payload, body.Length - offset);
            var data = Envelope(ReportPacket.Part, request, Header + count);
            Put(data, Ticket, body.Length, 4);
            data[Ticket + 4] = (byte)((body.Length + Payload - 1) / Payload);
            data[Ticket + 5] = (byte)index;
            Buffer.BlockCopy(body, offset, data, Header, count);
            return data;
        }
    }
}
