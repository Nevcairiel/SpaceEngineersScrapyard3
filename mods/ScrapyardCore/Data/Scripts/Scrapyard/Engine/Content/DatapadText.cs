using System.Collections.Generic;
using System.Text;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content
{
    /// <summary>Turns a datapad's text as written in a content file into the text a player reads.</summary>
    public static class DatapadText
    {
        /// <summary>
        /// The longest body a datapad of ours may have, in UTF-16 units. The game's data
        /// keeps 1000 (MyObjectBuilder_Datapad.DATA_CHAR_LIMIT), but its edit screen writes
        /// at most DATA_CHAR_LIMIT - 1 as it opens and saves that on OK (read,
        /// MyGuiDatapadEditScreen.MultilineTextChanged). A line break is one unit.
        /// <para>
        /// Today <see cref="MaxBytes"/> is reached first, so no body fails this check alone.
        /// It is kept on purpose, for the day the byte limit is raised: do not take it out
        /// as dead.
        /// </para>
        /// </summary>
        public const int MaxBodyLength = 999;

        /// <summary>
        /// The longest title a datapad keeps, in UTF-16 units: the game cuts a longer one
        /// (MyObjectBuilder_Datapad.NAME_CHAR_LIMIT), and its edit screen's text box has the
        /// same limit.
        /// </summary>
        public const int MaxTitleLength = 250;

        /// <summary>
        /// The most bytes of UTF-8 a datapad's title and body may have together. The game
        /// sends a new item to the clients that have its grid in one state packet, never
        /// divided, and holds back every later change of that inventory while one does not
        /// fit; with nothing else in the packet about 1000 bytes of the two texts fit (read,
        /// not seen in a run). This leaves about 100 of room.
        /// </summary>
        public const int MaxBytes = 900;

        /// <summary>
        /// Removes the file's indentation and the empty lines at the start and end, and keeps
        /// the blank lines between paragraphs. Doubled braces become single ones. Returns
        /// false with the reason when the text is empty or holds a placeholder: {…} is
        /// reserved, and this version knows none.
        /// </summary>
        public static bool Clean(string written, out string text, out string problem)
        {
            text = null;
            problem = null;

            if (!ContentRules.Body.Accepts(written))
            {
                problem = "the datapad has no text";
                return false;
            }

            var lines = new List<string>(written.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
            for (int i = 0; i < lines.Count; i++)
                lines[i] = lines[i].TrimEnd();

            // Text that starts right behind the opening tag has no indentation of its own and
            // says nothing about that of the lines below it.
            bool startsOnTagLine = lines[0].Trim().Length > 0;
            if (startsOnTagLine)
                lines[0] = lines[0].TrimStart();
            while (lines.Count > 0 && lines[0].Length == 0)
                lines.RemoveAt(0);
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
                lines.RemoveAt(lines.Count - 1);

            int indent = int.MaxValue;
            for (int i = startsOnTagLine ? 1 : 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.Length == 0)
                    continue;
                int leading = 0;
                while (leading < line.Length && (line[leading] == ' ' || line[leading] == '\t'))
                    leading++;
                if (leading < indent)
                    indent = leading;
            }

            var result = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0)
                    result.Append('\n');
                string line = lines[i].Length == 0 || (i == 0 && startsOnTagLine) ? lines[i] : lines[i].Substring(indent);
                for (int c = 0; c < line.Length; c++)
                {
                    char ch = line[c];
                    if (ch != '{' && ch != '}')
                    {
                        result.Append(ch);
                        continue;
                    }

                    if (c + 1 < line.Length && line[c + 1] == ch)
                    {
                        result.Append(ch);
                        c++;
                        continue;
                    }

                    problem = ch == '{'
                        ? "'{' starts a placeholder such as {GPS}, and this version knows none; write {{ for a brace in the text"
                        : "a single '}' in the text; write }} for a brace";
                    return false;
                }
            }

            text = result.ToString();
            return true;
        }

        /// <summary>
        /// Whether the text holds any surrogate code unit, paired or alone. A character
        /// outside the Basic Multilingual Plane, such as an emoji, is a pair of them. The
        /// game's network writer encodes a string in chunks of UTF-16 units and breaks a pair
        /// that falls on a chunk's edge (read, BitStream.WritePrefixLengthString), and the
        /// XML sector file loses such a character.
        /// </summary>
        public static bool HasSurrogate(string text)
        {
            foreach (char ch in text)
            {
                if (char.IsSurrogate(ch))
                    return true;
            }
            return false;
        }
    }
}
