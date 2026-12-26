using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VRageMath;

namespace Scrapyard.Engine.Tracking
{
    /// <summary>
    /// The cluster table as one string, as it is saved with the world, and back.
    /// <para>
    /// Lines end with a line feed, fields are set apart by '|', numbers are in the invariant
    /// culture. The text never holds a carriage return: the game's save loses them.
    /// </para>
    /// <code>
    /// scrapyard-table|2
    /// now|Now|NextId
    /// cluster|Id|Theme|Structure|Seed|Site x|y|z|Centre x|y|z|Radius|Spawned|OnlyUnownable|Discovered
    /// grid|EntityId|Piece|Grid|Structure|Ownable
    /// ended|Centre x|y|z|Radius|Ended
    /// </code>
    /// <para>
    /// A grid line belongs to the cluster line before it. What is not saved, that a cluster
    /// is being placed and that a grid is claimed or owned, is not set in a table that was
    /// read. The tracker asks the grids of the loaded world for the last two.
    /// </para>
    /// <para>
    /// Whatever table <see cref="Write"/> is given, <see cref="Read"/> reads its text: a
    /// text that is refused costs the world its clusters. Two things do not come back as
    /// they were: a key that is the empty string comes back as none, and a number -0 as 0.
    /// </para>
    /// </summary>
    public static class TableText
    {
        public const int Version = 2;

        private const string Header = "scrapyard-table";

        public static string Write(ClusterTable table)
        {
            var text = new StringBuilder();
            text.Append(Header).Append('|').Append(Wording.Whole(Version)).Append('\n');
            text.Append("now|").Append(Wording.Whole(table.Now)).Append('|').Append(Wording.Whole(table.NextId)).Append('\n');
            foreach (ClusterRecord record in table.Live)
            {
                text.Append("cluster|").Append(Wording.Whole(record.Id))
                    .Append('|').Append(Escape(record.Theme))
                    .Append('|').Append(Escape(record.Structure))
                    .Append('|').Append(Wording.Whole(record.Seed))
                    .Append('|').Append(Point(record.Site))
                    .Append('|').Append(Point(record.Centre))
                    .Append('|').Append(Number(record.Radius))
                    .Append('|').Append(Wording.Whole(record.Spawned))
                    .Append('|').Append(record.OnlyUnownable ? '1' : '0')
                    .Append('|').Append(record.Discovered ? '1' : '0')
                    .Append('\n');
                foreach (TrackedGrid grid in record.Grids)
                {
                    text.Append("grid|").Append(Wording.Whole(grid.EntityId))
                        .Append('|').Append(Wording.Whole(grid.Piece))
                        .Append('|').Append(Wording.Whole(grid.Grid))
                        .Append('|').Append(Escape(grid.Structure))
                        .Append('|').Append(grid.Ownable ? '1' : '0')
                        .Append('\n');
                }
            }

            foreach (EndedCluster ended in table.Ended)
            {
                text.Append("ended|").Append(Point(ended.Centre))
                    .Append('|').Append(Number(ended.Radius))
                    .Append('|').Append(Wording.Whole(ended.Ended))
                    .Append('\n');
            }
            return text.ToString();
        }

        /// <summary>
        /// The table of a text. Null with an error that names the line: the text is not a
        /// table this engine reads. Never throws.
        /// </summary>
        public static ClusterTable Read(string text, out string error)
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
                error = At(1, "the text does not start as a cluster table does");
                return null;
            }
            if (version != Version)
            {
                string source = version < Version ? "an older" : "a newer";
                error = At(1, "the text is from " + source + " engine (version " + Wording.Whole(version) + ", this engine reads version " + Wording.Whole(Version) + ")");
                return null;
            }

            long now = 0, nextId = 0;
            fields = count < 2 ? new string[0] : lines[1].Split('|');
            if (fields.Length != 3 || fields[0] != "now" || !Long(fields[1], out now) || !Long(fields[2], out nextId) || now < 0 || nextId < 1)
            {
                error = At(2, "expected the line 'now' with the tick and the next cluster id");
                return null;
            }

            var records = new List<ClusterRecord>();
            var ended = new List<EndedCluster>();
            var clusterIds = new HashSet<long>();
            var entityIds = new HashSet<long>();
            for (int i = 2; i < count; i++)
            {
                fields = lines[i].Split('|');
                string problem;
                switch (fields[0])
                {
                    case "cluster":
                        problem = ReadCluster(fields, records, clusterIds, now);
                        break;
                    case "grid":
                        problem = ReadGrid(fields, records, entityIds);
                        break;
                    case "ended":
                        problem = ReadEnded(fields, ended, now);
                        break;
                    default:
                        problem = "a line of an unknown kind";
                        break;
                }

                if (problem != null)
                {
                    error = At(i + 1, problem);
                    return null;
                }
            }

            error = null;
            return new ClusterTable(now, nextId, records, ended);
        }

        private static string ReadCluster(string[] fields, List<ClusterRecord> records, HashSet<long> ids, long now)
        {
            if (fields.Length != 15)
                return "a cluster line has 15 fields, this one has " + Wording.Whole(fields.Length);

            var record = new ClusterRecord();
            int onlyUnownable, discovered;
            if (!Long(fields[1], out record.Id))
                return "'" + Shown(fields[1]) + "' is not a cluster id";
            if (!Unescape(fields[2], out record.Theme))
                return "the theme's key can't be read";
            if (!Unescape(fields[3], out record.Structure))
                return "the structure's key can't be read";
            if (!Int(fields[4], out record.Seed))
                return "'" + Shown(fields[4]) + "' is not a seed";
            if (!Point(fields, 5, out record.Site))
                return "the site is not three numbers";
            if (!Point(fields, 8, out record.Centre))
                return "the centre is not three numbers";
            if (!Number(fields[11], out record.Radius))
                return "'" + Shown(fields[11]) + "' is not a radius";
            if (!Long(fields[12], out record.Spawned) || record.Spawned < 0 || record.Spawned > now)
                return "'" + Shown(fields[12]) + "' is not a tick up to now";
            if (!Flag(fields[13], out onlyUnownable))
                return "'" + Shown(fields[13]) + "' is neither 0 nor 1";
            if (!Flag(fields[14], out discovered))
                return "Discovered must be 0 or 1, got '" + Shown(fields[14]) + "'";
            if (!ids.Add(record.Id))
                return "cluster " + Wording.Whole(record.Id) + " is in the text twice";

            record.OnlyUnownable = onlyUnownable == 1;
            record.Discovered = discovered == 1;
            records.Add(record);
            return null;
        }

        private static string ReadGrid(string[] fields, List<ClusterRecord> records, HashSet<long> ids)
        {
            if (records.Count == 0)
                return "a grid line before any cluster line";
            if (fields.Length != 6)
                return "a grid line has 6 fields, this one has " + Wording.Whole(fields.Length);

            var grid = new TrackedGrid();
            int ownable;
            if (!Long(fields[1], out grid.EntityId))
                return "'" + Shown(fields[1]) + "' is not an entity id";
            if (!Int(fields[2], out grid.Piece))
                return "'" + Shown(fields[2]) + "' is not a structure's index";
            if (!Int(fields[3], out grid.Grid))
                return "'" + Shown(fields[3]) + "' is not a grid's index";
            if (!Unescape(fields[4], out grid.Structure))
                return "the structure's key can't be read";
            if (!Flag(fields[5], out ownable))
                return "'" + Shown(fields[5]) + "' is neither 0 nor 1";
            if (!ids.Add(grid.EntityId))
                return "grid " + Wording.Whole(grid.EntityId) + " is in the text twice";

            grid.Ownable = ownable == 1;
            records[records.Count - 1].Grids.Add(grid);
            return null;
        }

        private static string ReadEnded(string[] fields, List<EndedCluster> ended, long now)
        {
            if (fields.Length != 6)
                return "an ended line has 6 fields, this one has " + Wording.Whole(fields.Length);

            var entry = new EndedCluster();
            if (!Point(fields, 1, out entry.Centre))
                return "the centre is not three numbers";
            if (!Number(fields[4], out entry.Radius))
                return "'" + Shown(fields[4]) + "' is not a radius";
            // An entry of a tick that is yet to come would be kept past the memory, for ever
            // when it is far ahead; a negative tick far enough below 0 makes its age in Tick
            // overflow, and is kept for ever too. The engine writes neither.
            if (!Long(fields[5], out entry.Ended) || entry.Ended < 0 || entry.Ended > now)
                return "'" + Shown(fields[5]) + "' is not a tick up to now";

            ended.Add(entry);
            return null;
        }

        // A field in a message: one that is damaged can be as long as the text.
        private static string Shown(string field)
        {
            return field.Length <= 40 ? field : field.Substring(0, 40) + "...";
        }

        private static string At(int line, string problem)
        {
            return "line " + Wording.Whole(line) + ": " + problem;
        }

        // G17 gives a double back bit for bit, and names what is not a number as Read knows it.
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

        // A key may hold any character; a field may not hold the line breaks and the '|' of
        // the format, nor a carriage return, which the game's save loses.
        private static string Escape(string key)
        {
            if (key == null)
                return "";
            return key.Replace("%", "%25").Replace("|", "%7C").Replace("\n", "%0A").Replace("\r", "%0D");
        }

        // An empty field is no key. False: a '%' that Escape does not write.
        private static bool Unescape(string field, out string key)
        {
            key = null;
            if (field.Length == 0)
                return true;
            if (field.IndexOf('%') < 0)
            {
                key = field;
                return true;
            }

            var text = new StringBuilder(field.Length);
            for (int i = 0; i < field.Length; i++)
            {
                if (field[i] != '%')
                {
                    text.Append(field[i]);
                    continue;
                }

                string code = i + 3 <= field.Length ? field.Substring(i, 3) : "";
                if (code == "%25")
                    text.Append('%');
                else if (code == "%7C")
                    text.Append('|');
                else if (code == "%0A")
                    text.Append('\n');
                else if (code == "%0D")
                    text.Append('\r');
                else
                    return false;
                i += 2;
            }

            key = text.ToString();
            return true;
        }
    }
}
