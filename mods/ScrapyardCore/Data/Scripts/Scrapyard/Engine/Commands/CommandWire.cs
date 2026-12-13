using System;
using System.Text;

namespace Scrapyard.Engine.Commands
{
    /// <summary>
    /// What a command and its replies look like on the way between a client and the
    /// server: a ticket, a line break, the text, as UTF-8.
    /// </summary>
    /// <remarks>
    /// The ticket is a number the client makes up and the server sends back with every line
    /// of its answer. A client shows only lines with its own ticket: the game hands a
    /// client everything the server passes on as coming from the server, also what another
    /// client has broadcast under the engine's message id.
    /// </remarks>
    public static class CommandWire
    {
        /// <summary>A message is a line of chat: longer data is not one.</summary>
        public const int MostBytes = 2000;

        /// <summary>The length of the tickets that <see cref="NewTicket"/> makes.</summary>
        public const int TicketLength = 16;

        /// <summary>
        /// The most bytes of UTF-8 in a line of answer: what a message holds besides the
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
