using System;
using System.Collections.Generic;
using System.Globalization;

namespace Scrapyard.Engine.Commands
{
    /// <summary>Definitions in diagnostic order. Help has its own display order.</summary>
    public sealed class CommandCatalogue
    {
        public const string Prefix = "/sy";
        public const string PlaceWord = "at";
        public const string GpsStart = "GPS:";
        public const int MostGpsName = 32;
        public const string LexicalRules = "Leave a space after /sy. Upper and lower case don't matter in the words of a command, but they matter in ids. "
            + "Put a value with spaces in double quotes. A word in quotes is always a value, never a word of the command.";
        public const string Coordinates = "Three numbers x y z with spaces between them. They can have a decimal point and an exponent, such as 3e3.";
        public const string Gps = "A GPS entry as the game copies it: GPS:name:x:y:z: with GPS in capitals. "
            + "The name can have spaces. The numbers can't have an exponent. The colour at the end isn't needed.";

        public static readonly CommandCatalogue Default = new CommandCatalogue();

        private readonly List<CommandDefinition> _commands;

        public CommandCatalogue() : this(Definitions())
        {
        }

        public CommandCatalogue(IEnumerable<CommandDefinition> commands)
        {
            _commands = new List<CommandDefinition>(commands);
        }

        public IEnumerable<CommandDefinition> All
        {
            get { foreach (var command in _commands) yield return command; }
        }

        // Null denotes the prefix on its own. A quoted or empty word is never a bare request.
        public CommandDefinition Find(string name)
        {
            foreach (var command in _commands)
                if (name == null ? command.Bare : string.Equals(command.Name, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(command.Alias, name, StringComparison.OrdinalIgnoreCase))
                    return command;
            return null;
        }

        public string Names()
        {
            var names = new List<string>();
            foreach (var command in _commands)
                names.Add(command.Name);
            if (names.Count < 2)
                return string.Join("", names);
            string last = names[names.Count - 1];
            names.RemoveAt(names.Count - 1);
            return string.Join(", ", names) + " or " + last;
        }

        public string HelpTopic
        {
            get { return "Commands (" + Find(null).FirstSyntax + ")"; }
        }

        public IEnumerable<string> HelpLines()
        {
            var ordered = new List<CommandDefinition>(_commands);
            ordered.Sort((a, b) => a.HelpRank.CompareTo(b.HelpRank));
            bool ids = false, places = false, repeat = false, authors = false;
            foreach (var command in ordered)
            {
                if (command.Bare)
                    continue;
                if (command.ForAuthors && !authors)
                {
                    authors = true;
                    yield return "For authors of content:";
                }
                foreach (var form in command.Forms)
                {
                    string note = form.Copy ? (command.Kind == CommandKind.Measure
                        ? "clipboard, if it gives a pin" : "clipboard") : command.HelpNote;
                    if (command.Alias != null)
                        note = (note == null ? "" : note + ", ") + "or " + Prefix + " " + command.Alias;
                    yield return command.Syntax(form) + (note == null ? "" : " (" + note + ")");
                    foreach (var group in form.Groups)
                        foreach (var choice in group.Choices)
                        {
                            ids |= choice.Field == CommandField.ContentId;
                            places |= choice.Field == CommandField.At;
                            repeat |= choice.Field == CommandField.ClusterId;
                        }
                }
            }

            if (ids || places)
                yield return "How to write it:";
            if (ids)
            {
                yield return "<id> is in the list of /sy content. Write Mod/Id if two mods have the same one.";
                yield return "Put it in \"quotes\" if it has a space or is a word such as here, seed or at.";
            }
            if (places)
                yield return "<place> is x y z, or a GPS that you copied in the game.";
            if (places && repeat)
                yield return "Without a place: ahead of you, like here. /sy repeat uses the old place, even if the cluster still stands there.";
        }

        // Run explicitly in checks. Neither client nor server validates or parses examples on startup.
        public IEnumerable<string> Problems()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var kinds = new HashSet<CommandKind>();
            var ranks = new HashSet<int>();
            int bare = 0;
            foreach (var command in _commands)
            {
                if (!ValidWord(command.Name) || !names.Add(command.Name))
                    yield return "Invalid or duplicate name: " + command.Name;
                if (command.Alias != null && (!ValidWord(command.Alias) || !names.Add(command.Alias)))
                    yield return "Invalid or duplicate alias: " + command.Alias;
                if (!kinds.Add(command.Kind))
                    yield return "Duplicate kind: " + command.Name;
                if (!ranks.Add(command.HelpRank))
                    yield return "Duplicate help rank: " + command.Name;
                if (command.Bare)
                    bare++;
                if (command.Bare != (command.Kind == CommandKind.Help))
                    yield return "Only help accepts the bare prefix: " + command.Name;
                var forms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var form in command.Forms)
                {
                    if (!forms.Add(command.Syntax(form)))
                        yield return "Duplicate syntax: " + command.Name;
                    var keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var fields = new HashSet<CommandField>();
                    foreach (var group in form.Groups)
                    {
                        bool found = false;
                        foreach (var choice in group.Choices)
                        {
                            found = true;
                            if (choice.Field == CommandField.None || !fields.Add(choice.Field))
                                yield return "Invalid or duplicate field: " + command.Name;
                            if (choice.Keyword != null && (!ValidWord(choice.Keyword) || !keywords.Add(choice.Keyword)))
                                yield return "Invalid or duplicate option: " + command.Name;
                            if (choice.Field == CommandField.At && choice.Keyword != PlaceWord)
                                yield return "Location keyword must match the GPS tokenizer: " + command.Name;
                        }
                        if (!found)
                            yield return "Empty group: " + command.Name;
                    }
                }
            }
            if (bare != 1)
                yield return "Expected one bare prefix alias";
        }

        private static bool ValidWord(string word)
        {
            if (string.IsNullOrEmpty(word))
                return false;
            foreach (char c in word)
                if (char.IsWhiteSpace(c) || c == '"')
                    return false;
            return true;
        }

        private static CommandArgument Keyword(CommandField field, string word, string description)
        {
            return new CommandArgument(field, word, null, description, null, CommandValue.Flag);
        }

        private static CommandDefinition Report(CommandKind kind, string name, int rank, string purpose, string alias = null)
        {
            string example = Prefix + " " + name;
            var examples = alias == null ? new[] { example } : new[] { example, Prefix + " " + alias };
            return new CommandDefinition(kind, name, rank, purpose, purpose, new CommandGroup[0], examples, copy: true, alias: alias);
        }

        private static IEnumerable<CommandDefinition> Definitions()
        {
            var id = new CommandGroup("content ID", null,
                new CommandArgument(CommandField.ContentId, null, "id",
                    "The id from the list of /sy content. The part after the / is enough, unless two mods have the same id. "
                        + "Put it in double quotes if it has a space or is a word that the commands use, such as seed, here or at.", null, CommandValue.ContentId));
            var seed = new CommandGroup("seed", "the choices are new each time",
                new CommandArgument(CommandField.Seed, "seed", "n", "Repeats the random choices, such as which shed spawns and where. A whole number, which can be negative.", null, CommandValue.Int32));
            var here = new CommandArgument(CommandField.Here, "here", null, "Ahead of you, in the direction your character or your seat faces.", null, CommandValue.Flag);
            var at = new CommandArgument(CommandField.At, PlaceWord, "place",
                "A place on a planet: three numbers, or a GPS entry that you copied in the game.", "m", CommandValue.Coordinates, CommandValue.Gps);
            var ahead = new CommandGroup("placement", "ahead of you, the same as here", here, at);
            var spawn = new[] { id, seed, ahead };

            yield return new CommandDefinition(CommandKind.Spawn, "spawn", 1, "Places a cluster around a random player, as the director would.",
                "Nobody has to travel or wait for it, and it also works while the director is off. You only get an answer if something goes wrong.",
                new CommandGroup[0], new[] { "/sy spawn" });
            yield return new CommandDefinition(CommandKind.Theme, "theme", 2, "Places a whole cluster from a theme.",
                "The answer has everything you need to place the same cluster again.", spawn,
                new[] { "/sy theme Farm", "/sy theme ScrapyardExample/Farm seed +110 here",
                    "/sy theme Farm at 1.5 -2 3e3 seed -7", "/sy theme Farm at GPS:Field:1:2:3:" }, anyOptionOrder: true);
            yield return new CommandDefinition(CommandKind.Structure, "structure", 3, "Places a single structure with everything that belongs to it.",
                "Its owner is the faction in Defaults of its mod.", spawn,
                new[] { "/sy structure \"(NPC-SY) Hangar #01\"", "/sy structure Shed here seed 5",
                    "/sy structure Shed at 1 2 3", "/sy structure Shed seed 0 at GPS:Site:1:2:3:" }, anyOptionOrder: true);

            string range = ClusterList.DefaultWithin.ToString(CultureInfo.InvariantCulture) + " m";
            yield return new CommandDefinition(CommandKind.Clusters, "clusters", 5, "Lists the clusters around you, the nearest first and at most ten.",
                "The first line counts all clusters within this distance. If you have no position in the world, for example while you are dead, you get the oldest ones without distances.",
                new[] { new CommandGroup("range", range, new CommandArgument(CommandField.Within, "within", "metres",
                    "How far to look. More than 0.", "m", CommandValue.Double)) },
                new[] { "/sy clusters", "/sy clusters within 2500.5" }, "default " + range);
            yield return new CommandDefinition(CommandKind.Repeat, "repeat", 4, "Places a cluster from the list again.",
                "It uses the same theme or structure and the same seed. The loot is random each time.",
                new[] { new CommandGroup("cluster", null, new CommandArgument(CommandField.ClusterId, null,
                    "cluster id", "The number of the cluster in /sy clusters, without the #.", null, CommandValue.Int64)),
                    new CommandGroup("placement", "the place of the old cluster, even if that is still there", here, at) },
                new[] { "/sy repeat 7", "/sy repeat 7 here", "/sy repeat 7 at 1 2 3", "/sy repeat 7 at GPS:Site:1:2:3:" });
            yield return new CommandDefinition(CommandKind.Director, "director", 6, "Shows your status with the director, or switches it on or off.",
                "The switch counts until the next restart. The saved setting Director.Enabled doesn't change.",
                new[] { new CommandGroup("state", "it shows the status",
                    new CommandArgument(CommandField.On, "on", null, "Switches the director on until the next restart.", null, CommandValue.Flag),
                    new CommandArgument(CommandField.Off, "off", null, "Switches the director off until the next restart.", null, CommandValue.Flag)) },
                new[] { "/sy director", "/sy director on", "/sy director off" }, "until restart");
            var key = new CommandGroup("key", null, new CommandArgument(CommandField.Key, null, "key",
                "The full name of a setting, such as Director.Enabled. Upper and lower case don't matter.", null, CommandValue.SettingKey));
            var group = new CommandGroup("group", "all groups", new CommandArgument(CommandField.Group, null, "group",
                "A group of settings, such as Director. Upper and lower case don't matter.", null, CommandValue.SettingsGroup));
            var value = new CommandGroup("value", "it shows the setting", new CommandArgument(CommandField.Value, null, "value",
                "The new value. The setting says what it accepts.", null, CommandValue.SettingValue));
            var reset = new CommandGroup("reset", null, new CommandArgument(CommandField.Reset, "reset", null,
                "Takes the setting out of the file, so that its default is used again.", null, CommandValue.Flag));
            yield return new CommandDefinition(CommandKind.Settings, "settings", 7, "Shows the settings of the world, or changes one.",
                "The answer tells you from when a new value counts.",
                new[] { group }, new[] { "/sy settings", "/sy settings Director", "/sy settings Director.Enabled",
                    "/sy settings Spawn.SamplesPerTick 497", "/sy settings reset Director.Enabled" },
                alternatives: new[] { new CommandForm(key, value), new CommandForm(reset, key) }, copy: true);
            yield return Report(CommandKind.Diagnostics, "diagnostics", 8, "Copies a report on the running server, with all players and themes.", "diag");
            yield return Report(CommandKind.Content, "content", 9, "Copies a list of the content mods, with the ids of everything they define. What isn't used because of a mistake is marked with REJECTED.");
            yield return Report(CommandKind.Errors, "errors", 10, "Copies what is wrong with the content and the settings, if there is anything.");
            var theme = Keyword(CommandField.Theme, "theme", "A theme.");
            var structure = Keyword(CommandField.Structure, "structure", "A structure.");
            var slot = new CommandGroup("slot", null, Keyword(CommandField.Slot, "slot", "A single slot of a theme or a structure."));
            var number = new CommandArgument(CommandField.Number, null, "number", "The number of the slot. The first slot is 1. Only slots that are in use are counted.", null, CommandValue.SlotNumber);
            yield return new CommandDefinition(CommandKind.Show, "show", 12, "Copies a theme, a structure, a pool or a single slot, as Scrapyard uses it.",
                "The report has all its values, and where each value is from.",
                new[] { new CommandGroup("kind", null, theme, structure, Keyword(CommandField.Pool, "pool", "A named pool.")), id },
                new[] { "/sy show theme Farm", "/sy show structure Shed", "/sy show pool Clutter",
                    "/sy show slot theme Farm anchor", "/sy show slot theme Farm 1", "/sy show slot structure Shed 1" },
                alternatives: new[] {
                    new CommandForm(true, slot, new CommandGroup("owner", null, theme), id,
                        new CommandGroup("index", null, Keyword(CommandField.Anchor, "anchor", "The anchor of the theme."), number)),
                    new CommandForm(true, slot, new CommandGroup("owner", null, structure), id, new CommandGroup("index", null, number))
                }, copy: true, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Debug, "debug", 11, "Switches more detail in the log on or off.",
                "It works at once and is saved as Logging.Debug.", new[] { new CommandGroup("state", null,
                    Keyword(CommandField.On, "on", "Writes more detail into the log."), Keyword(CommandField.Off, "off", "Goes back to the normal log.")) },
                new[] { "/sy debug on", "/sy debug off" }, "more detail in the log, saved");
            var use = new CommandGroup("frame", "a grid that Scrapyard has placed uses its own structure. Any other build is measured as it stands",
                new CommandArgument(CommandField.As, "as", "structure", "Uses the pivot and the facing of this structure.", null, CommandValue.ContentId));
            var mode = new CommandGroup("placement", "it depends on what the build stands on",
                Keyword(CommandField.Ground, "ground", "Gives a pin to the ground."),
                Keyword(CommandField.Fixed, "fixed", "Gives a plain pin with the full position. A tilt of up to 1 degree is left out."));
            yield return new CommandDefinition(CommandKind.Measure, "measure", 14, "Measures where one build stands beside another.",
                "First aim at the parent and select it. Then aim at the other build and measure it. If a pin is possible, it is copied.",
                new[] { new CommandGroup("select", null, Keyword(CommandField.From, "parent", "Selects the build you aim at as the parent.")), use },
                new[] { "/sy measure parent", "/sy measure", "/sy measure fixed as A/B", "/sy measure ground", "/sy measure clear" },
                alternatives: new[] { new CommandForm(true, mode, use),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Forgets the parent."))) }, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Tool, "tool", 13, "Gives you the SY Authoring Tool.",
                "It is put into the inventory of your character, which needs room for it.", new CommandGroup[0], new[] { "/sy tool" },
                "then G > Character Tools. Reload changes the tool, and the screen shows its buttons", forAuthors: true);
            yield return new CommandDefinition(CommandKind.Ground, "ground", 15, "Shows how a grid would stand on the ground with another GroundOffset.",
                "Aim at the grid. Nothing in the world changes.",
                new[] { new CommandGroup("offset", "the offset in use now",
                    new CommandArgument(CommandField.Offset, null, "metres", "The GroundOffset to try.", "m", CommandValue.Double)) },
                new[] { "/sy ground", "/sy ground -1.75", "/sy ground copy", "/sy ground clear" },
                alternatives: new[] {
                    new CommandForm(true, new CommandGroup("copy", null, Keyword(CommandField.Copy, "copy", "Checks the offset you see and copies it."))),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Ends the preview."))) }, forAuthors: true);
            var rules = new CommandGroup("rules", "a grid that Scrapyard has placed uses its own rules. For any other build you must name a set",
                new CommandArgument(CommandField.ContentId, null, "rules", "The id of a set of loot rules. Only for a build that Scrapyard hasn't placed.", null, CommandValue.ContentId));
            yield return new CommandDefinition(CommandKind.Loot, "loot", 16, "Shows which blocks loot rules would fill.",
                "Aim at the build. The inventories don't change.",
                new[] { new CommandGroup("inspect", null, Keyword(CommandField.Inspect, "inspect", "Copies the Block element for the block you aim at.")) },
                new[] { "/sy loot inspect", "/sy loot preview A/B", "/sy loot overlaps", "/sy loot clear" },
                alternatives: new[] {
                    new CommandForm(new CommandGroup("preview", null, Keyword(CommandField.Preview, "preview", "Shows all blocks with an inventory, and which rules match them.")), rules),
                    new CommandForm(new CommandGroup("overlaps", null, Keyword(CommandField.Overlaps, "overlaps", "Shows only the blocks that two or more rules match.")), rules),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Ends the preview."))) },
                copy: true, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Help, "help", 0, "Lists all commands.",
                "Only you see the list.", new CommandGroup[0], new[] { "/sy", "/sy help" }, bare: true);
        }
    }
}
