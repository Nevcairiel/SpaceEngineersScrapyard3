using System;
using System.Globalization;

namespace Scrapyard.Engine
{
    /// <summary>
    /// A number or a range of numbers, written "10" or "2.5-4" in content files, always with a
    /// decimal point. Both ends are included. Values are never negative, so "-" is always
    /// the separator.
    /// </summary>
    public struct FloatRange
    {
        public readonly double Min;
        public readonly double Max;

        public FloatRange(double min, double max)
        {
            if (!IsFinite(min) || !IsFinite(max))
                throw new ArgumentException("A range needs finite numbers (" + min + ", " + max + ").");
            if (min < 0)
                throw new ArgumentException("A range can't start below 0 (" + min + ").");
            if (min > max)
                throw new ArgumentException("A range can't start (" + min + ") above its end (" + max + ").");
            Min = min;
            Max = max;
        }

        /// <summary>
        /// Reads "10" or "2.5-4". Never throws; on failure <paramref name="error"/> says why,
        /// for the content loader's messages.
        /// </summary>
        public static bool TryParse(string text, out FloatRange range, out string error)
        {
            range = default(FloatRange);

            if (string.IsNullOrWhiteSpace(text))
            {
                error = "A number or a range like 2.5-4 is expected, but the text is empty.";
                return false;
            }

            string[] parts = text.Split('-');
            double min;
            double max;
            if (parts.Length > 2
                || !TryParseNumber(parts[0], out min)
                || !TryParseNumber(parts[parts.Length - 1], out max))
            {
                error = "'" + text + "' is not a number or a range like 2.5-4.";
                return false;
            }

            if (min > max)
            {
                error = "The range '" + text + "' starts above its end.";
                return false;
            }

            range = new FloatRange(min, max);
            error = null;
            return true;
        }

        /// <summary>A random value from the range.</summary>
        public double Roll(Random random)
        {
            return Min + random.NextDouble() * (Max - Min);
        }

        private static bool TryParseNumber(string text, out double value)
        {
            // AllowDecimalPoint alone still accepts the words "NaN" and "Infinity".
            return double.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
                && IsFinite(value);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
