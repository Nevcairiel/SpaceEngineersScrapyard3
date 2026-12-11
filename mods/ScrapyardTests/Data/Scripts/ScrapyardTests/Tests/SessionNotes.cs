using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Sandbox.ModAPI;

namespace Scrapyard.Tests
{
    /// <summary>
    /// What a case of the first session notes for a case of the second: a file in the testing
    /// mod's local storage, which is outside the world and so says nothing about what the
    /// world saved. <c>Run-Tests.ps1</c> deletes it before a run.
    /// </summary>
    public static class SessionNotes
    {
        public const string FileName = "ScrapyardTestNotes.txt";

        /// <summary>
        /// Notes a value under a name. Throws for a name that is empty or has a line break
        /// or '=': it would come back as another note or none.
        /// </summary>
        public static void Set(string name, string value)
        {
            if (!IsName(name))
                throw new ArgumentException("not a name for a note: '" + name + "'", "name");

            Dictionary<string, string> notes = Read();
            notes[name] = value;
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FileName, typeof(SessionNotes)))
                writer.Write(Format(notes));
        }

        /// <summary>The value noted under a name; null when there is none.</summary>
        public static string Get(string name)
        {
            string value;
            return Read().TryGetValue(name, out value) ? value : null;
        }

        /// <summary>Whether a note can have this name.</summary>
        public static bool IsName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.IndexOfAny(new[] { '=', '\n', '\r' }) < 0;
        }

        private static Dictionary<string, string> Read()
        {
            if (!MyAPIGateway.Utilities.FileExistsInLocalStorage(FileName, typeof(SessionNotes)))
                return new Dictionary<string, string>();
            using (TextReader reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(FileName, typeof(SessionNotes)))
                return Parse(reader.ReadToEnd());
        }

        /// <summary>The notes as the text of the file: one line "name=value" per note.</summary>
        public static string Format(Dictionary<string, string> notes)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, string> note in notes)
            {
                // '%' first, so that the two escapes below are not escaped again.
                string value = (note.Value ?? "").Replace("%", "%25").Replace("\n", "%0A").Replace("\r", "%0D");
                text.Append(note.Key).Append('=').Append(value).Append('\n');
            }
            return text.ToString();
        }

        /// <summary>The notes in the text of the file. A line without '=' is skipped.</summary>
        public static Dictionary<string, string> Parse(string text)
        {
            var notes = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text))
                return notes;

            foreach (string line in text.Split('\n'))
            {
                int split = line.IndexOf('=');
                if (split < 0)
                    continue;
                // '%25' last: what it gives is a value's own '%', not the start of an escape.
                string value = line.Substring(split + 1).Replace("%0A", "\n").Replace("%0D", "\r").Replace("%25", "%");
                notes[line.Substring(0, split)] = value;
            }
            return notes;
        }
    }
}
