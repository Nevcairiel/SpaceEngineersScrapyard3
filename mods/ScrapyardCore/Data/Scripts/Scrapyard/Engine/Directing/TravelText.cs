using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// The players' travel records as one string, as they are saved with the world, and back.
    /// <para>
    /// In the manner of the cluster table's text: lines end with a line feed, fields are set
    /// apart by '|', numbers are in the invariant culture, and the text never holds a carriage
    /// return.
    /// </para>
    /// <code>
    /// scrapyard-travel|1
    /// player|IdentityId|HasPoint|x|y|z|Planet|FirstUsed|Open
    /// </code>
    /// <para>
    /// Only what <see cref="PlayerTravel"/> marks as saved is written; the point is written
    /// also when there is none. The records given to <see cref="Write"/> have an identity id
    /// each, as the director keeps them: a text with an id twice is refused. A number -0 comes
    /// back as 0.
    /// </para>
    /// </summary>
    public static class TravelText
    {
        public const int Version = 1;

        private const string Header = "scrapyard-travel";

        public static string Write(IEnumerable<PlayerTravel> records)
        {
            var text = new StringBuilder();
            text.Append(Header).Append('|').Append(Whole(Version)).Append('\n');
            foreach (PlayerTravel record in records)
            {
                text.Append("player|").Append(Whole(record.Id))
                    .Append('|').Append(record.HasPoint ? '1' : '0')
                    .Append('|').Append(Point(record.Point))
                    .Append('|').Append(Whole(record.Planet))
                    .Append('|').Append(record.FirstUsed ? '1' : '0')
                    .Append('|').Append(record.Open ? '1' : '0')
                    .Append('\n');
            }
            return text.ToString();
        }

        /// <summary>
        /// The records of a text, in its order. Null with an error that names the line: the
        /// text is not travel records this engine reads. Never throws.
        /// </summary>
        public static List<PlayerTravel> Read(string text, out string error)
        {
            if (string.IsNullOrEmpty(text))
            {
                error = At(1, "the text is empty");
                return null;
            }

            // Every line ends with a line feed, so the last part is empty in a whole text.
            string[] lines = text.Split('\n');
            int count = lines.Length - 1;
            if (lines[count].Length > 0)
            {
                error = At(lines.Length, "the text ends in the middle of the line");
                return null;
            }

            string[] fields = lines[0].Split('|');
            int version;
            if (count < 1 || fields.Length != 2 || fields[0] != Header || !Int(fields[1], out version) || version < 1)
            {
                error = At(1, "the text does not start as travel records do");
                return null;
            }
            if (version > Version)
            {
                error = At(1, "the text is from a newer engine (version " + Whole(version) + ", this engine reads version " + Whole(Version) + ")");
                return null;
            }

            var records = new List<PlayerTravel>();
            var ids = new HashSet<long>();
            for (int i = 1; i < count; i++)
            {
                fields = lines[i].Split('|');
                string problem = fields[0] == "player" ? ReadPlayer(fields, records, ids) : "a line of an unknown kind";
                if (problem != null)
                {
                    error = At(i + 1, problem);
                    return null;
                }
            }

            error = null;
            return records;
        }

        private static string ReadPlayer(string[] fields, List<PlayerTravel> records, HashSet<long> ids)
        {
            if (fields.Length != 9)
                return "a player line has 9 fields, this one has " + Whole(fields.Length);

            var record = new PlayerTravel();
            int hasPoint, firstUsed, open;
            if (!Long(fields[1], out record.Id))
                return "'" + Shown(fields[1]) + "' is not an identity id";
            if (!Flag(fields[2], out hasPoint))
                return "'" + Shown(fields[2]) + "' is neither 0 nor 1";
            if (!Point(fields, 3, out record.Point))
                return "the travel point is not three numbers";
            if (!Long(fields[6], out record.Planet))
                return "'" + Shown(fields[6]) + "' is not a planet's entity id";
            if (!Flag(fields[7], out firstUsed))
                return "'" + Shown(fields[7]) + "' is neither 0 nor 1";
            if (!Flag(fields[8], out open))
                return "'" + Shown(fields[8]) + "' is neither 0 nor 1";
            if (!ids.Add(record.Id))
                return "player " + Whole(record.Id) + " is in the text twice";

            record.HasPoint = hasPoint == 1;
            record.FirstUsed = firstUsed == 1;
            record.Open = open == 1;
            records.Add(record);
            return null;
        }

        // A field in a message: one that is damaged can be as long as the text.
        private static string Shown(string field)
        {
            return field.Length <= 40 ? field : field.Substring(0, 40) + "...";
        }

        private static string At(int line, string problem)
        {
            return "line " + Whole(line) + ": " + problem;
        }

        private static string Whole(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        // G17 gives a double back bit for bit, but for -0 (0) and a NaN of another pattern (double.NaN).
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static string Point(Vector3D point)
        {
            return Number(point.X) + "|" + Number(point.Y) + "|" + Number(point.Z);
        }

        private static bool Long(string field, out long value)
        {
            return long.TryParse(field, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private static bool Int(string field, out int value)
        {
            return int.TryParse(field, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private static bool Flag(string field, out int value)
        {
            value = field == "1" ? 1 : 0;
            return field == "1" || field == "0";
        }

        private static bool Number(string field, out double value)
        {
            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
            return double.TryParse(field, style, CultureInfo.InvariantCulture, out value);
        }

        private static bool Point(string[] fields, int first, out Vector3D point)
        {
            point = default(Vector3D);
            return Number(fields[first], out point.X) && Number(fields[first + 1], out point.Y) && Number(fields[first + 2], out point.Z);
        }
    }
}
