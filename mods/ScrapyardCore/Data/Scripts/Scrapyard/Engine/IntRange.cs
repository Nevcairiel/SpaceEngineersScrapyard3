using System;
using System.Globalization;

namespace Scrapyard.Engine
{
    /// <summary>
    /// A whole number or a range of whole numbers, written "3" or "4-6" in content files.
    /// Both ends are included. Values are never negative, so "-" is always the separator.
    /// </summary>
    public struct IntRange
    {
        public readonly int Min;
        public readonly int Max;

        public IntRange(int min, int max)
        {
            if (min < 0)
                throw new ArgumentException("A range can't start below 0 (" + min + ").");
            if (min > max)
                throw new ArgumentException("A range can't start (" + min + ") above its end (" + max + ").");
            Min = min;
            Max = max;
        }

        /// <summary>
        /// Reads "3" or "4-6". Never throws; on failure <paramref name="error"/> says why, for
        /// the content loader's messages.
        /// </summary>
        public static bool TryParse(string text, out IntRange range, out string error)
        {
            range = default(IntRange);

            if (string.IsNullOrWhiteSpace(text))
            {
                error = "A number or a range like 4-6 is expected, but the text is empty.";
                return false;
            }

            if (text.TrimStart().StartsWith("-", StringComparison.Ordinal))
            {
                error = "'" + text + "' is below 0; a whole number from 0 on or a range like 4-6 is expected.";
                return false;
            }

            string[] parts = text.Split('-');
            int min;
            int max;
            if (parts.Length > 2
                || !TryParseNumber(parts[0], out min)
                || !TryParseNumber(parts[parts.Length - 1], out max))
            {
                error = "'" + text + "' is not a whole number or a range like 4-6.";
                return false;
            }

            if (min > max)
            {
                error = "The range '" + text + "' starts above its end.";
                return false;
            }

            range = new IntRange(min, max);
            error = null;
            return true;
        }

        /// <summary>A random value from the range, both ends included.</summary>
        public int Roll(Random random)
        {
            // Random.Next excludes its upper bound, and Max + 1 can overflow an int.
            long width = (long)Max - Min + 1;
            return (int)(Min + (long)(random.NextDouble() * width));
        }

        private static bool TryParseNumber(string text, out int value)
        {
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }
    }
}
