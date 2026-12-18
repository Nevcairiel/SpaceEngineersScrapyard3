using System;
using System.Globalization;

namespace Scrapyard.Engine
{
    /// <summary>The small pieces of text that the log lines, reports and saved texts share.</summary>
    internal static class Wording
    {
        /// <summary>An exception's whole text, for an error line. Never throws.</summary>
        public static string TextOf(Exception e)
        {
            try
            {
                return e.ToString();
            }
            catch (Exception)
            {
                return e.GetType().Name + " (its text could not be read)";
            }
        }

        /// <summary>A text as one line: its line breaks become spaces. Null stays null.</summary>
        public static string OneLine(string text)
        {
            if (text == null)
                return null;
            return text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        /// <summary>A whole number in the invariant culture.</summary>
        public static string Whole(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
