using System;
using System.Collections.Generic;
using System.Text;

namespace Scrapyard.Engine.Commands
{
    public enum ReplySeverity { Normal, Warning, Error }

    /// <summary>
    /// What a command and its replies look like on the way between a client and the
    /// server: a ticket, a line break, the text, as UTF-8.
    /// </summary>
    /// <remarks>
    /// The ticket is a number the client makes up and the server sends back with every message
    /// of its answer. A client shows only messages with its own ticket: the game hands a
    /// client everything the server passes on as coming from the server, also what another
    /// client has broadcast under the engine's message id.
    /// </remarks>
    public static class CommandWire
    {
        /// <summary>Maximum bytes per packet, including the ticket.</summary>
        public const int MostBytes = 2000;

        /// <summary>The length of the tickets that <see cref="NewTicket"/> makes.</summary>
        public const int TicketLength = 16;

        /// <summary>
        /// The most bytes of UTF-8 in a reply body: what a message holds besides the
        /// ticket of the engine's client and the line break after it, 2000 - 16 - 1 = 1983.
        /// A client drops a longer message without a word.
        /// </summary>
        public const int MostLineBytes = MostBytes - TicketLength - 1;

        private const char Break = '\n';

        private const string Cut = "\u2026";

        public static byte[] Pack(string ticket, string text)
        {
            return Encoding.UTF8.GetBytes(ticket + Break + text);
        }

        /// <summary>False: the data is none of the engine's messages.</summary>
        public static bool TryUnpack(byte[] data, out string ticket, out string text)
        {
            ticket = null;
            text = null;
            if (data == null || data.Length > MostBytes)
                return false;

            string all = Encoding.UTF8.GetString(data);
            int at = all.IndexOf(Break);
            if (at <= 0)
                return false;

            ticket = all.Substring(0, at);
            text = all.Substring(at + 1);
            return true;
        }

        /// <summary>
        /// A line of at most <paramref name="most"/> bytes of UTF-8: a longer one is cut at a
        /// character, never within a surrogate pair, and ends in an ellipsis. What is cut is
        /// the line's end. With <see cref="MostLineBytes"/> a line of answer reaches the
        /// client.
        /// </summary>
        /// <param name="most">
        /// At least 3, the ellipsis's bytes. A limit above <see cref="MostLineBytes"/> is the
        /// caller's to answer for: the line is fitted to it as given.
        /// </param>
        public static string Fit(string line, int most)
        {
            if (Encoding.UTF8.GetByteCount(line) <= most)
                return line;

            int room = most - Encoding.UTF8.GetByteCount(Cut);
            int bytes = 0;
            int end = 0;
            while (end < line.Length)
            {
                int units = char.IsSurrogatePair(line, end) ? 2 : 1;
                int size = Encoding.UTF8.GetByteCount(line.ToCharArray(end, units));
                if (bytes + size > room)
                    break;
                bytes += size;
                end += units;
            }

            return line.Substring(0, end) + Cut;
        }

        private const string ErrorTag = "ERROR  ";
        private const string WarningTag = "WARNING  ";

        // Only decode a validated reply, never a request, a chat input or a report body.
        public static ReplySeverity Severity(string body)
        {
            if (body.StartsWith(ErrorTag, StringComparison.Ordinal)) return ReplySeverity.Error;
            if (body.StartsWith(WarningTag, StringComparison.Ordinal)) return ReplySeverity.Warning;
            return ReplySeverity.Normal;
        }

        public static string Error(string text, string hint = "")
        {
            return ErrorTag + Fit(text, MostLineBytes - ErrorTag.Length - Encoding.UTF8.GetByteCount(hint)) + hint;
        }

        // A data-derived first row (including on a continuation) cannot set the alert.
        public static string FirstRow(string text, ReplySeverity severity = ReplySeverity.Normal)
        {
            string tag = severity == ReplySeverity.Error ? ErrorTag : severity == ReplySeverity.Warning ? WarningTag :
                Severity(text) == ReplySeverity.Normal ? "" : "Info  ";
            return tag + Fit(text, MostLineBytes - tag.Length);
        }

        // Pack whole rows. Only the first packet carries the severity. Optional
        // headings fit in spare space and never displace a detail or the label.
        public static void SendLines(IEnumerable<string> lines, string topic, Action<string> send, bool addTopic = false,
            ReplySeverity severity = ReplySeverity.Normal)
        {
            var body = new StringBuilder();
            int rows = 0;
            int bytes = 0;
            foreach (string line in lines)
            {
                int size = Encoding.UTF8.GetByteCount(line);
                if (rows > 0 && size > MostLineBytes - bytes - 1)
                {
                    Emit(body, bytes, rows, addTopic ? topic : null, send);
                    body.Clear();
                    rows = bytes = 0;
                    severity = ReplySeverity.Normal;
                    addTopic = true;
                }
                if (rows == 0)
                {
                    string first = FirstRow(line, severity);
                    bytes = Encoding.UTF8.GetByteCount(first);
                    body.Append(first);
                }
                else
                {
                    body.Append(Break).Append(line);
                    bytes += 1 + size;
                }
                rows++;
            }
            Emit(body, bytes, rows, addTopic ? topic : null, send);
        }

        private static void Emit(StringBuilder body, int bytes, int rows, string topic, Action<string> send)
        {
            if (bytes == 0) return;
            string text = body.ToString();
            if (topic != null && rows > 1 && Severity(text) == ReplySeverity.Normal &&
                Severity(topic) == ReplySeverity.Normal && Encoding.UTF8.GetByteCount(topic) <= MostLineBytes - bytes - 1)
                text = topic + Break + text;
            send(text);
        }

        /// <summary>A ticket nobody else is likely to guess.</summary>
        public static string NewTicket(Random random)
        {
            // Random.Next is below 2^31: eight hex digits hold it, and the ticket is two
            // eight-digit groups.
            string digits = "x" + TicketLength / 2;
            return random.Next().ToString(digits) + random.Next().ToString(digits);
        }
    }
}
