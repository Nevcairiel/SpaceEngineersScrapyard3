using System.Collections.Generic;
using System.Globalization;
using VRageMath;

namespace Scrapyard.Engine.Commands
{
    public enum CommandKind
    {
        Help,
        Theme,
        Structure,
    }

    /// <summary>A line an admin typed for the engine, taken apart.</summary>
    public sealed class AdminCommand
    {
        public CommandKind Kind;

        /// <summary>The theme or structure as typed: an id, or "Mod/Id". Null for help.</summary>
        public string Id;

        /// <summary>Null: a seed is to be drawn.</summary>
        public int? Seed;

        /// <summary>Null: where the one who typed it is.</summary>
        public Vector3D? At;
    }

    /// <summary>Reads the engine's chat commands.</summary>
    public static class AdminCommands
    {
        /// <summary>What every line for the engine starts with, in any case.</summary>
        public const string Prefix = "/sy";

        public const string Help = "/sy theme <id> [seed <number>] [at <x> <y> <z>]: plans and spawns a cluster of the theme, a few metres ahead of you or at the place given\n"
            + "/sy structure <id> [seed <number>] [at <x> <y> <z>]: the same for one structure with what its own slots bring\n"
            + "An id with spaces goes in quotes; Mod/Id tells apart what two mods both have. A spawn's reply names its seed and place: with both it comes the same again";

        private const string SeeHelp = ". /sy help shows how";

        /// <summary>
        /// False with no error: the text is not for the engine. False with an error: it is,
        /// and is wrong; the error is a line for the one who typed it.
        /// </summary>
        public static bool TryParse(string text, out AdminCommand command, out string error)
        {
            command = null;
            error = null;
            if (text == null)
                return false;

            // The prefix is a word of its own: "/system" is someone else's.
            string trimmed = text.Trim();
            if (!trimmed.StartsWith(Prefix, System.StringComparison.OrdinalIgnoreCase)
                || trimmed.Length > Prefix.Length && !char.IsWhiteSpace(trimmed[Prefix.Length]))
            {
                return false;
            }

            List<Word> words = Words(trimmed.Substring(Prefix.Length), out error);
            if (error == null)
                command = Read(words, out error);
            if (error == null)
                return true;

            command = null;
            error += SeeHelp;
            return false;
        }

        private struct Word
        {
            public string Text;
            public bool Quoted;

            /// <summary>Whether it is this word of the syntax: unquoted, in any case.</summary>
            public bool Is(string word)
            {
                return !Quoted && string.Equals(Text, word, System.StringComparison.OrdinalIgnoreCase);
            }
        }

        // Splits at white space; what stands in double quotes is one word, spaces and all.
        private static List<Word> Words(string text, out string error)
        {
            error = null;
            var words = new List<Word>();
            int i = 0;
            while (true)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                    i++;
                if (i == text.Length)
                    return words;

                if (text[i] == '"')
                {
                    int close = text.IndexOf('"', i + 1);
                    if (close < 0)
                    {
                        error = "a quote is opened and not closed";
                        return words;
                    }

                    words.Add(new Word { Text = text.Substring(i + 1, close - i - 1), Quoted = true });
                    i = close + 1;
                    continue;
                }

                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]))
                    i++;
                words.Add(new Word { Text = text.Substring(start, i - start) });
            }
        }

        private static AdminCommand Read(List<Word> words, out string error)
        {
            error = null;
            if (words.Count == 0 || words[0].Is("help"))
            {
                if (words.Count > 1)
                    error = "'" + words[1].Text + "' after help is not understood";
                return new AdminCommand { Kind = CommandKind.Help };
            }

            var command = new AdminCommand();
            string what;
            if (words[0].Is("theme"))
            {
                command.Kind = CommandKind.Theme;
                what = "theme";
            }
            else if (words[0].Is("structure"))
            {
                command.Kind = CommandKind.Structure;
                what = "structure";
            }
            else
            {
                error = "'" + words[0].Text + "' is not understood: theme, structure or help";
                return command;
            }

            if (words.Count < 2 || words[1].Text.Length == 0 || words[1].Is("seed") || words[1].Is("at"))
            {
                error = what + " needs the id of a " + what + " after it";
                return command;
            }

            command.Id = words[1].Text;
            for (int i = 2; i < words.Count;)
            {
                if (words[i].Is("seed"))
                {
                    int seed;
                    string given = i + 1 < words.Count ? words[i + 1].Text : null;
                    if (command.Seed != null)
                        error = "seed is given twice";
                    else if (given == null || !int.TryParse(given, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out seed))
                        error = "seed needs a whole number after it, from " + int.MinValue + " to " + int.MaxValue + (given == null ? "" : ", not '" + given + "'");
                    else
                        command.Seed = seed;

                    i += 2;
                }
                else if (words[i].Is("at"))
                {
                    if (command.At != null)
                        error = "at is given twice";
                    else
                        command.At = Place(words, i + 1, out error);

                    i += 4;
                }
                else
                {
                    error = "'" + words[i].Text + "' is not understood: seed <number> or at <x> <y> <z>";
                }

                if (error != null)
                    break;
            }

            return command;
        }

        private static Vector3D? Place(List<Word> words, int first, out string error)
        {
            error = null;
            var numbers = new double[3];
            for (int n = 0; n < 3; n++)
            {
                string given = first + n < words.Count ? words[first + n].Text : null;
                double number = 0;
                bool isNumber = given != null && double.TryParse(given, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    && !double.IsNaN(number) && !double.IsInfinity(number);
                if (isNumber)
                {
                    numbers[n] = number;
                    continue;
                }

                error = "at needs three numbers after it: x, y and z";
                if (given != null && given.IndexOf(',') >= 0)
                    error += ". '" + given + "' is none: the numbers are set apart by spaces, and decimals are written with a point";
                return null;
            }

            return new Vector3D(numbers[0], numbers[1], numbers[2]);
        }
    }
}
