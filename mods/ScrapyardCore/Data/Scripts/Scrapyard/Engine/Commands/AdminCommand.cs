using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Settings;
using Scrapyard.Engine.Authoring;
using VRageMath;

namespace Scrapyard.Engine.Commands
{
    /// <summary>A line an admin typed for the engine, taken apart.</summary>
    public sealed class AdminCommand
    {
        public CommandKind Kind;

        /// <summary>The theme or structure as typed: an id, or "Mod/Id". Null for the other commands.</summary>
        public string Id;

        /// <summary>Null: a seed is to be drawn.</summary>
        public int? Seed;

        /// <summary>
        /// Null: where the one who typed it is, for a theme or a structure; the record's own
        /// site for a repeat, unless <see cref="Here"/>.
        /// </summary>
        public Vector3D? At;

        /// <summary>
        /// "here" was given: a few metres ahead of the one who typed it, with <see cref="At"/>
        /// null. For a theme or a structure that is where it is anyway.
        /// </summary>
        public bool Here;

        /// <summary>The cluster's id, for a repeat.</summary>
        public long? Cluster;

        /// <summary>How far from the one who typed it to list clusters, in metres. Null: the default.</summary>
        public double? Within;

        /// <summary>For the director: null for its status, true to switch it on, false to switch it off.</summary>
        public bool? Switch;

        // A missing Setting denotes a listing. A key alone is a read.
        public string SettingsGroup, SettingValue;
        public CommandForm Form;
        public bool Copy => Form != null && Form.Copy;
        public MeasureAction Measure;
        public GroundAction Ground;
        public LootOperation Loot;
        public float? Offset;
        public CommandField Inspect;
        // null for a whole definition, zero for an anchor, otherwise one-based.
        public int? Slot;
        public Setting Setting;
        public bool Reset;
    }

    /// <summary>Reads the engine's chat commands.</summary>
    public static class AdminCommands
    {
        /// <summary>What every line for the engine starts with, in any case.</summary>
        public const string Prefix = CommandCatalogue.Prefix;

        private const string SeeHelp = ". /sy help";

        /// <summary>The most UTF-16 units of a typed word an error repeats: at most 120 bytes of UTF-8.</summary>
        private const int MostEchoed = 40;

        /// <summary>How the game starts a GPS entry, in capitals only, as it reads one.</summary>
        private const string GpsStart = CommandCatalogue.GpsStart;

        /// <summary>The longest name of a GPS entry the game reads.</summary>
        private const int MostGpsName = CommandCatalogue.MostGpsName;

        private const string GpsExpected = "at needs a GPS entry as the game copies it, GPS:<name>:<x>:<y>:<z>:, or three numbers";

        private static readonly string[] Axes = { "x", "y", "z" };

        /// <summary>
        /// False with no error: the text is not for the engine. False with an error: it is,
        /// and is wrong; the error is a line for the one who typed it.
        /// </summary>
        public static bool TryParse(string text, out AdminCommand command, out string error)
        {
            return TryParse(CommandCatalogue.Default, text, out command, out error);
        }

        public static bool TryParse(CommandCatalogue catalogue, string text, out AdminCommand command, out string error)
        {
            CommandKind? route;
            return TryParse(catalogue, text, out command, out error, out route);
        }

        internal static bool TryParse(CommandCatalogue catalogue, string text, out AdminCommand command, out string error, out CommandKind? route)
        {
            route = null;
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
            if (words.Count != 0 && !words[0].Quoted) route = catalogue.Find(words[0].Text)?.Kind;
            if (error == null)
                command = Read(catalogue, words, out error);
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

            public CommandField Option(CommandDefinition definition)
            {
                return Quoted ? CommandField.None : definition.Option(Text);
            }
        }

        // Splits at white space; what stands in double quotes is one word, spaces and all. So
        // is a GPS entry after at, whose name may hold spaces and is pasted as the game
        // copies it, without quotes: as the game reads an entry, the name runs to the first
        // colon within 32 characters. The rest of the entry ends at white space, as a word
        // does; whether it is an entry is for Place to say.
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
                if (words.Count > 0 && !words[words.Count - 1].Quoted
                    && string.Equals(words[words.Count - 1].Text, CommandCatalogue.PlaceWord, System.StringComparison.OrdinalIgnoreCase)
                    && string.CompareOrdinal(text, i, GpsStart, 0, GpsStart.Length) == 0)
                {
                    int name = i + GpsStart.Length;
                    int colon = text.IndexOf(':', name);
                    if (colon >= 0 && colon - name <= MostGpsName)
                        i = colon + 1;
                }

                while (i < text.Length && !char.IsWhiteSpace(text[i]))
                    i++;
                words.Add(new Word { Text = text.Substring(start, i - start) });
            }
        }

        private static AdminCommand ReadMeasure(CommandDefinition definition, List<Word> words, AdminCommand command, out string error)
        {
            error = null;
            int i = 1;
            var option = words.Count > 1 ? words[1].Option(definition) : CommandField.None;
            command.Form = definition.Form(1);
            command.Measure = MeasureAction.Auto;
            switch (option)
            {
                case CommandField.Clear:
                    command.Form = definition.Form(2);
                    command.Measure = MeasureAction.Clear;
                    i++;
                    break;
                case CommandField.From:
                    command.Form = definition.Form(0);
                    command.Measure = MeasureAction.From;
                    i++;
                    break;
                case CommandField.Fixed: command.Measure = MeasureAction.Fixed; i++; break;
                case CommandField.Ground: command.Measure = MeasureAction.Ground; i++; break;
            }
            if (i == words.Count) return command;
            if (command.Measure != MeasureAction.Clear && words.Count == i + 2 && words[i].Option(definition) == CommandField.As &&
                words[i + 1].Option(definition) == CommandField.None && !string.IsNullOrWhiteSpace(words[i + 1].Text))
                command.Id = words[i + 1].Text;
            else error = "Use " + definition.Syntax(command.Form);
            return command;
        }

        private static AdminCommand Read(CommandCatalogue catalogue, List<Word> words, out string error)
        {
            error = null;
            CommandDefinition definition = words.Count > 0 && words[0].Quoted
                ? null : catalogue.Find(words.Count == 0 ? null : words[0].Text);
            if (definition == null)
            {
                string word = words.Count == 0 ? "" : words[0].Text;
                error = "'" + Echo(word) + "' is not understood: " + catalogue.Names();
                return null;
            }

            var command = new AdminCommand { Kind = definition.Kind, Form = definition.Form(0) };
            switch (definition.Kind)
            {
                case CommandKind.Help:
                    if (words.Count > 1)
                        error = "'" + Echo(words[1].Text) + "' after " + definition.Name + " is not understood";
                    return command;
                case CommandKind.Spawn:
                    if (words.Count > 1)
                        error = "'" + Echo(words[1].Text) + "' is invalid. Use " + definition.FirstSyntax;
                    return command;
                case CommandKind.Tool:
                case CommandKind.Content:
                case CommandKind.Diagnostics:
                case CommandKind.Errors:
                    if (words.Count != 1) error = "Use " + definition.FirstSyntax;
                    return command;
                case CommandKind.Debug:
                    var state = words.Count == 2 ? words[1].Option(definition) : CommandField.None;
                    if (state != CommandField.On && state != CommandField.Off) error = "Use " + definition.FirstSyntax;
                    command.Setting = SettingsCatalogue.Find("Logging.Debug");
                    command.SettingValue = state == CommandField.On ? "true" : "false";
                    return command;
                case CommandKind.Loot:
                    var action = words.Count > 1 ? words[1].Option(definition) : CommandField.None;
                    if (action == CommandField.Inspect || action == CommandField.Clear)
                    {
                        command.Loot = action == CommandField.Inspect ? LootOperation.Inspect : LootOperation.Clear;
                        command.Form = definition.Form(action == CommandField.Inspect ? 0 : 3);
                        if (words.Count == 2) return command;
                    }
                    else if (action == CommandField.Preview || action == CommandField.Overlaps)
                    {
                        command.Loot = action == CommandField.Preview ? LootOperation.Preview : LootOperation.Overlaps;
                        command.Form = definition.Form(action == CommandField.Preview ? 1 : 2);
                        if (words.Count == 2) return command;
                        if (words.Count == 3 && !string.IsNullOrWhiteSpace(words[2].Text))
                        {
                            command.Id = words[2].Text;
                            return command;
                        }
                    }
                    error = "Use /sy loot inspect, preview [rules], overlaps [rules] or clear";
                    return null;
                case CommandKind.Ground:
                    if (words.Count == 1) return command;
                    if (words.Count == 2 && !words[1].Quoted)
                    {
                        var field = words[1].Option(definition);
                        float offset;
                        if (field == CommandField.Copy || field == CommandField.Clear)
                        {
                            command.Ground = field == CommandField.Copy ? GroundAction.Copy : GroundAction.Clear;
                            command.Form = definition.Form(field == CommandField.Copy ? 1 : 2);
                            return command;
                        }
                        if (GroundOffset.TryRead(words[1].Text, out offset))
                        {
                            command.Offset = offset;
                            return command;
                        }
                    }
                    error = "Use " + definition.FirstSyntax + ", copy or clear";
                    return null;
                case CommandKind.Measure:
                    return ReadMeasure(definition, words, command, out error);
                case CommandKind.Show:
                    return Inspect(definition, words, command, out error);
                case CommandKind.Settings:
                    return SettingsCommand(definition, words, command, out error);
                case CommandKind.Clusters:
                    return Clusters(definition, words, command, out error);
                case CommandKind.Repeat:
                    return Repeat(definition, words, command, out error);
                case CommandKind.Director:
                    return Director(definition, words, command, out error);
                case CommandKind.Theme:
                case CommandKind.Structure:
                    break;
                default:
                    error = "unsupported command";
                    return null;
            }

            if (words.Count < 2 || words[1].Text.Length == 0 || words[1].Option(definition) != CommandField.None)
            {
                error = definition.Name + " needs the id of a " + definition.Name + " after it";
                return command;
            }

            command.Id = words[1].Text;
            for (int i = 2; i < words.Count && error == null;)
            {
                CommandField field = words[i].Option(definition);
                if (field == CommandField.Seed)
                {
                    int seed;
                    string given = i + 1 < words.Count ? words[i + 1].Text : null;
                    if (command.Seed != null)
                        error = "seed is given twice";
                    else if (given == null || !int.TryParse(given, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out seed))
                        error = "seed needs a whole number after it, from " + int.MinValue + " to " + int.MaxValue + (given == null ? "" : ", not '" + Echo(given) + "'");
                    else
                        command.Seed = seed;

                    i += 2;
                }
                else if (!PlaceOption(field, words, ref i, command, out error))
                {
                    error = "'" + Echo(words[i].Text) + "' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or here";
                }
            }

            return command;
        }

        // Reads "at <place>" or "here" at words[i] into the command and moves i past it.
        // False, with i where it was, when the word is neither.
        private static bool PlaceOption(CommandField field, List<Word> words, ref int i, AdminCommand command, out string error)
        {
            error = null;
            bool at = field == CommandField.At;
            if (!at && field != CommandField.Here)
                return false;

            if (command.Here && at || command.At != null && !at)
                error = "here and at are both given: the place is one or the other";
            else if (command.Here)
                error = "here is given twice";
            else if (command.At != null)
                error = "at is given twice";

            int used = 0;
            if (error == null && at)
                command.At = Place(words, i + 1, out used, out error);
            else if (error == null)
                command.Here = true;

            i += 1 + used;
            return true;
        }

        private static AdminCommand SettingsCommand(CommandDefinition definition, List<Word> words,
            AdminCommand command, out string error)
        {
            error = null;
            if (words.Count == 1) return command;
            command.Reset = words[1].Option(definition) == CommandField.Reset;
            if (command.Reset && words.Count != 3)
            {
                error = "Use /sy settings reset <key>";
                return command;
            }

            string name = words[command.Reset ? 2 : 1].Text;
            command.Setting = SettingsCatalogue.Find(name, true);
            if (command.Setting != null)
            {
                command.Form = definition.Form(command.Reset ? 2 : 1);
                if (words.Count > 3)
                    error = "Give one setting value";
                else if (!command.Reset && words.Count == 3)
                {
                    command.SettingValue = words[2].Text;
                    if (string.IsNullOrWhiteSpace(command.SettingValue)) error = "Empty setting value";
                }
                return command;
            }
            if (command.Reset)
            {
                error = "Reset needs a full world key";
                return command;
            }
            foreach (var field in SettingsCatalogue.All)
            {
                if (string.Equals(name, field.Group, System.StringComparison.OrdinalIgnoreCase))
                {
                    command.SettingsGroup = field.Group;
                    break;
                }
            }

            if (command.SettingsGroup == null || words.Count != 2)
                error = "Use /sy settings [group] to copy a list, or give a full key";
            return command;
        }

        private static AdminCommand Inspect(CommandDefinition definition, List<Word> words, AdminCommand command, out string error)
        {
            error = "Use " + definition.FirstSyntax + " or /sy show slot theme|structure <id> <number>";
            bool slot = words.Count > 1 && words[1].Option(definition) == CommandField.Slot;
            if (words.Count != (slot ? 5 : 3)) return command;
            command.Inspect = words[slot ? 2 : 1].Option(definition);
            bool theme = command.Inspect == CommandField.Theme;
            if (!theme && command.Inspect != CommandField.Structure && (slot || command.Inspect != CommandField.Pool))
                return command;
            command.Id = words[slot ? 3 : 2].Text;
            if (string.IsNullOrWhiteSpace(command.Id) || command.Id.IndexOf('\0') >= 0) return command;
            if (slot)
            {
                command.Form = definition.Form(theme ? 1 : 2);
                int number;
                if (theme && words[4].Option(definition) == CommandField.Anchor) command.Slot = 0;
                else if (words[4].Quoted || words[4].Text.IndexOf('\0') >= 0 ||
                    !int.TryParse(words[4].Text, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1)
                {
                    error = "Give a positive slot number" + (theme ? " or anchor" : "");
                    return command;
                }
                else command.Slot = number;
            }
            error = null;
            return command;
        }

        private static AdminCommand Clusters(CommandDefinition definition, List<Word> words, AdminCommand command, out string error)
        {
            error = null;
            for (int i = 1; i < words.Count && error == null; i += 2)
            {
                if (words[i].Option(definition) != CommandField.Within)
                {
                    error = "'" + Echo(words[i].Text) + "' is not understood: within <metres>";
                    break;
                }

                double within;
                string given = i + 1 < words.Count ? words[i + 1].Text : null;
                if (command.Within != null)
                    error = "within is given twice";
                else if (given == null || !double.TryParse(given, NumberStyles.Float, CultureInfo.InvariantCulture, out within) || !(within > 0) || double.IsInfinity(within))
                    error = "within needs a distance in metres after it, a number above 0" + (given == null ? "" : ", not '" + Echo(given) + "'");
                else
                    command.Within = within;
            }

            return command;
        }

        private static AdminCommand Repeat(CommandDefinition definition, List<Word> words, AdminCommand command, out string error)
        {
            error = null;
            long id;
            string given = words.Count > 1 && words[1].Option(definition) == CommandField.None ? words[1].Text : null;
            if (given == null || !long.TryParse(given, NumberStyles.None, CultureInfo.InvariantCulture, out id) || id < 1)
            {
                // Ids are given from 1 up.
                error = "repeat needs the id of a cluster after it: a whole number from 1 up, as /sy clusters lists them" + (given == null ? "" : ", not '" + Echo(given) + "'");
                return command;
            }

            command.Cluster = id;

            // No seed: the record's is the one that gives the same cluster again.
            for (int i = 2; i < words.Count && error == null;)
            {
                if (!PlaceOption(words[i].Option(definition), words, ref i, command, out error))
                    error = "'" + Echo(words[i].Text) + "' is not understood: at <x> <y> <z>, at <GPS entry> or here";
            }

            return command;
        }

        // "director", "director on" or "director off", and nothing after.
        private static AdminCommand Director(CommandDefinition definition, List<Word> words, AdminCommand command, out string error)
        {
            error = null;
            CommandField field = words.Count > 1 ? words[1].Option(definition) : CommandField.None;
            if (field == CommandField.On)
                command.Switch = true;
            else if (field == CommandField.Off)
                command.Switch = false;

            int understood = command.Switch == null ? 1 : 2;
            if (words.Count > understood)
                error = "'" + Echo(words[understood].Text) + "' is invalid. Use " + definition.FirstSyntax;
            return command;
        }

        // A word as an error repeats it: at most MostEchoed units, cut before a surrogate pair
        // rather than within it, and then an ellipsis. A message up to the wire's limit can
        // hold a word that long; repeated whole with the error around it and the ticket, the
        // answer would be longer than the client takes, and it would drop it without a word.
        // Every error of the parser that repeats a typed word repeats it through this.
        private static string Echo(string word)
        {
            if (word.Length <= MostEchoed)
                return word;

            int end = MostEchoed;
            if (char.IsHighSurrogate(word[end - 1]))
                end--;
            return word.Substring(0, end) + "\u2026";
        }

        // The place after at: a GPS entry in one word, or three numbers. used: how many words
        // it took, also when they are no place.
        private static Vector3D? Place(List<Word> words, int first, out int used, out string error)
        {
            error = null;
            if (first < words.Count && words[first].Text.StartsWith(GpsStart, System.StringComparison.Ordinal))
            {
                used = 1;
                return Gps(words[first].Text, out error);
            }

            used = 3;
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

                error = "at needs three numbers after it, x, y and z, or a GPS entry as the game copies it: GPS:<name>:<x>:<y>:<z>:";
                if (given != null && given.IndexOf(',') >= 0)
                    error += ". '" + Echo(given) + "' is none: the numbers are set apart by spaces, and decimals are written with a point";
                return null;
            }

            return new Vector3D(numbers[0], numbers[1], numbers[2]);
        }

        // A GPS entry as the game reads one when it is pasted or sent in the chat
        // (MyGpsCollection.ScanText): "GPS:", a name of up to 32 characters without a colon,
        // and x, y and z of digits, points and minus signs, each ended by a colon, read in the
        // invariant culture. What the game writes after the z, its colour as #AARRGGBB and a
        // colon, or more in other versions, is not read, as the game reads an entry without it
        // too. Unlike the game, the place is not rounded to two decimals: it is used as written.
        private static Vector3D? Gps(string entry, out string error)
        {
            error = null;
            int start = GpsStart.Length;
            int colon = entry.IndexOf(':', start);
            // The word may be cut off at a space in such a name, so it is not quoted.
            if (colon < 0 || colon - start > MostGpsName)
            {
                error = GpsExpected + ". Its name, after GPS:, runs past " + MostGpsName + " characters or has no colon after it";
                return null;
            }

            var numbers = new double[3];
            for (int n = 0; n < 3; n++)
            {
                start = colon + 1;
                colon = entry.IndexOf(':', start);
                if (colon < 0)
                {
                    error = GpsExpected + ". '" + Echo(entry) + "' ends before the colon after its " + Axes[n];
                    return null;
                }

                string given = entry.Substring(start, colon - start);
                if (!GpsNumber(given, out numbers[n]))
                {
                    error = GpsExpected + ". Its " + Axes[n] + ", '" + Echo(given) + "', is no number";
                    return null;
                }
            }

            return new Vector3D(numbers[0], numbers[1], numbers[2]);
        }

        // The game takes a coordinate of the characters [\d\.-] and parses it with
        // double.Parse(text, CultureInfo.InvariantCulture), whose styles are Float and
        // AllowThousands; an entry whose numbers don't parse is not read. Its \d is any
        // Unicode digit, which that parse refuses, so only 0 to 9 are taken here.
        private static bool GpsNumber(string given, out double number)
        {
            number = 0;
            foreach (char c in given)
            {
                if ((c < '0' || c > '9') && c != '.' && c != '-')
                    return false;
            }

            // A number too large for a double is refused here: on .NET Framework, which the
            // game runs on, TryParse gives false for it.
            return double.TryParse(given, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out number);
        }
    }
}
