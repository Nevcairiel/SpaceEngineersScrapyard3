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

        private const char Break = '\n';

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

        /// <summary>A ticket nobody else is likely to guess.</summary>
        public static string NewTicket(Random random)
        {
            return random.Next().ToString("x8") + random.Next().ToString("x8");
        }
    }
}
