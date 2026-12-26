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
        public const string LexicalRules = "Use /sy as a separate first word. The prefix and keywords ignore case. Keywords must be unquoted. "
            + "Double quotes group a value, including a GPS entry. Content IDs retain their case.";
        public const string Coordinates = "Three finite numbers x y z separated by spaces. Use decimal points. Exponents are allowed.";
        public const string Gps = "GPS:<name>:<x>:<y>:<z>: with uppercase GPS and an optional suffix. "
            + "The name can contain spaces. Coordinates use digits, decimal point and minus only and retain full precision.";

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
                    "Case-sensitive ID or Mod/Id. Quote spaces and reserved words such as seed, here and at.", null, CommandValue.ContentId));
            var seed = new CommandGroup("seed", "Draw a random seed",
                new CommandArgument(CommandField.Seed, "seed", "n", "Signed whole number. A leading plus is allowed.", null, CommandValue.Int32));
            var here = new CommandArgument(CommandField.Here, "here", null, "Place ahead of the controlled character or seat.", null, CommandValue.Flag);
            var at = new CommandArgument(CommandField.At, PlaceWord, "place",
                "Use world coordinates or a pasted GPS entry.", "m", CommandValue.Coordinates, CommandValue.Gps);
            var ahead = new CommandGroup("placement", "Ahead of the player", here, at);
            var spawn = new[] { id, seed, ahead };

            yield return new CommandDefinition(CommandKind.Theme, "theme", 1, "Place a cluster from a theme.",
                "Plans and spawns the theme's grids.", spawn,
                new[] { "/sy theme Farm", "/sy theme ScrapyardExample/Farm seed +110 here",
                    "/sy theme Farm at 1.5 -2 3e3 seed -7", "/sy theme Farm at GPS:My Base:1:2:3:" }, anyOptionOrder: true);
            yield return new CommandDefinition(CommandKind.Structure, "structure", 2, "Place a structure and its slots.",
                "Spawns a cluster using the structure's slots and its mod's owner and loot defaults.", spawn,
                new[] { "/sy structure \"(NPC-SY) Hangar #01\"", "/sy structure Shed here seed 5",
                    "/sy structure Shed at 1 2 3", "/sy structure Shed seed 0 at GPS:Site:1:2:3:" }, anyOptionOrder: true);

            string range = ClusterList.DefaultWithin.ToString(CultureInfo.InvariantCulture) + " m";
            yield return new CommandDefinition(CommandKind.Clusters, "clusters", 4, "List live clusters and totals.",
                "Shows the nearest clusters first. Without a player position, shows the oldest first and ignores the range.",
                new[] { new CommandGroup("range", range, new CommandArgument(CommandField.Within, "within", "metres",
                    "Finite distance greater than zero.", "m", CommandValue.Double)) },
                new[] { "/sy clusters", "/sy clusters within 2500.5" }, "default " + range);
            yield return new CommandDefinition(CommandKind.Repeat, "repeat", 3, "Repeat a live cluster.",
                "Spawns its theme or structure again with the original seed.",
                new[] { new CommandGroup("cluster", null, new CommandArgument(CommandField.ClusterId, null,
                    "cluster id", "Positive decimal digits without a sign. Use a live ID from /sy clusters.", null, CommandValue.Int64)),
                    new CommandGroup("placement", "Original site", here, at) },
                new[] { "/sy repeat 7", "/sy repeat 7 here", "/sy repeat 7 at 1 2 3", "/sy repeat 7 at GPS:Site:1:2:3:" });
            yield return new CommandDefinition(CommandKind.Director, "director", 5, "Inspect or switch automatic placement.",
                "Shows the job count and your own status. Switching leaves the saved world setting unchanged.",
                new[] { new CommandGroup("state", "Show status",
                    new CommandArgument(CommandField.On, "on", null, "Enable the director until restart.", null, CommandValue.Flag),
                    new CommandArgument(CommandField.Off, "off", null, "Disable the director until restart.", null, CommandValue.Flag)) },
                new[] { "/sy director", "/sy director on", "/sy director off" }, "until restart");
            var key = new CommandGroup("key", null, new CommandArgument(CommandField.Key, null, "key",
                "Full world setting key, case insensitive.", null, CommandValue.SettingKey));
            var group = new CommandGroup("group", "All groups", new CommandArgument(CommandField.Group, null, "group",
                "World settings group, case insensitive.", null, CommandValue.SettingsGroup));
            var value = new CommandGroup("value", "Show setting", new CommandArgument(CommandField.Value, null, "value",
                "Use the key's XML type, units and limits from SettingsCatalogue.", null, CommandValue.SettingValue));
            var reset = new CommandGroup("reset", null, new CommandArgument(CommandField.Reset, "reset", null,
                "Remove the explicit world override.", null, CommandValue.Flag));
            yield return new CommandDefinition(CommandKind.Settings, "settings", 6, "List or edit admin world settings.",
                "List and query read current values. A value saves an override. Reset restores the built-in default.",
                new[] { group }, new[] { "/sy settings", "/sy settings Director", "/sy settings Director.Enabled",
                    "/sy settings Spawn.SamplesPerTick 497", "/sy settings reset Director.Enabled" },
                alternatives: new[] { new CommandForm(key, value), new CommandForm(reset, key) }, copy: true);
            yield return Report(CommandKind.Diagnostics, "diagnostics", 7, "Copy a snapshot of the running server.", "diag");
            yield return Report(CommandKind.Content, "content", 8, "Copy loaded and rejected content in load order.");
            yield return Report(CommandKind.Errors, "errors", 9, "Copy load errors and warnings when present.");
            var theme = Keyword(CommandField.Theme, "theme", "A theme.");
            var structure = Keyword(CommandField.Structure, "structure", "A structure.");
            var slot = new CommandGroup("slot", null, Keyword(CommandField.Slot, "slot", "Inspect a slot of its owner."));
            var number = new CommandArgument(CommandField.Number, null, "number", "One-based resolved slot number.", null, CommandValue.SlotNumber);
            yield return new CommandDefinition(CommandKind.Show, "show", 11, "Inspect a definition or slot.",
                "Copy resolved values, sources, overrides and owned slots.",
                new[] { new CommandGroup("kind", null, theme, structure, Keyword(CommandField.Pool, "pool", "A named pool.")), id },
                new[] { "/sy show theme Farm", "/sy show structure Shed", "/sy show pool Clutter",
                    "/sy show slot theme Farm anchor", "/sy show slot theme Farm 1", "/sy show slot structure Shed 1" },
                alternatives: new[] {
                    new CommandForm(true, slot, new CommandGroup("owner", null, theme), id,
                        new CommandGroup("index", null, Keyword(CommandField.Anchor, "anchor", "The theme anchor."), number)),
                    new CommandForm(true, slot, new CommandGroup("owner", null, structure), id, new CommandGroup("index", null, number))
                }, copy: true, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Debug, "debug", 10, "Switch detailed logging.",
                "Saves Logging.Debug and applies immediately.", new[] { new CommandGroup("state", null,
                    Keyword(CommandField.On, "on", "Enable detailed logging."), Keyword(CommandField.Off, "off", "Disable detailed logging.")) },
                new[] { "/sy debug on", "/sy debug off" }, "more detail in the log, saved");
            var use = new CommandGroup("frame", "Use the tracked definition or the live build",
                new CommandArgument(CommandField.As, "as", "structure", "Apply this structure's frame overrides.", null, CommandValue.ContentId));
            var mode = new CommandGroup("placement", "Check static grids and support",
                Keyword(CommandField.Ground, "ground", "Measure on the ground map."),
                Keyword(CommandField.Fixed, "fixed", "Keep the exact relative pose."));
            yield return new CommandDefinition(CommandKind.Measure, "measure", 13, "Measure from a selected parent.",
                "Select a parent, measure a child or clear. Copy one pin only when both roles are exportable.",
                new[] { new CommandGroup("select", null, Keyword(CommandField.From, "parent", "Select the parent.")), use },
                new[] { "/sy measure parent", "/sy measure", "/sy measure fixed as A/B", "/sy measure ground", "/sy measure clear" },
                alternatives: new[] { new CommandForm(true, mode, use),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Forget the parent."))) }, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Tool, "tool", 12, "Get the SY Authoring Tool.",
                "Add one tool to your character inventory.", new CommandGroup[0], new[] { "/sy tool" },
                "then G > Character Tools. Reload changes the tool, and the screen shows its buttons", forAuthors: true);
            yield return new CommandDefinition(CommandKind.Ground, "ground", 14, "Inspect a terrain placement.",
                "Preview an absolute offset, verify and copy GroundOffset, or clear this trial.",
                new[] { new CommandGroup("offset", "Use the effective ground offset",
                    new CommandArgument(CommandField.Offset, null, "metres", "Absolute ground offset.", "m", CommandValue.Double)) },
                new[] { "/sy ground", "/sy ground -1.75", "/sy ground copy", "/sy ground clear" },
                alternatives: new[] {
                    new CommandForm(true, new CommandGroup("copy", null, Keyword(CommandField.Copy, "copy", "Verify and copy the displayed offset."))),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Forget the Ground trial."))) }, forAuthors: true);
            var rules = new CommandGroup("rules", "Use the tracked grid's effective set",
                new CommandArgument(CommandField.ContentId, null, "rules", "Loot rule set for a paste.", null, CommandValue.ContentId));
            yield return new CommandDefinition(CommandKind.Loot, "loot", 15, "Inspect inventory blocks and preview loot rules.",
                "Copy a selector, show initial rule matches or clear your preview. Never fills inventories.",
                new[] { new CommandGroup("inspect", null, Keyword(CommandField.Inspect, "inspect", "Copy a selector for the aimed block.")) },
                new[] { "/sy loot inspect", "/sy loot preview A/B", "/sy loot overlaps", "/sy loot clear" },
                alternatives: new[] {
                    new CommandForm(new CommandGroup("preview", null, Keyword(CommandField.Preview, "preview", "Show all candidates.")), rules),
                    new CommandForm(new CommandGroup("overlaps", null, Keyword(CommandField.Overlaps, "overlaps", "Show multiple matches.")), rules),
                    new CommandForm(new CommandGroup("clear", null, Keyword(CommandField.Clear, "clear", "Forget the Loot preview."))) },
                copy: true, forAuthors: true);
            yield return new CommandDefinition(CommandKind.Help, "help", 0, "List command syntax.",
                "Shows the private command reference.", new CommandGroup[0], new[] { "/sy", "/sy help" }, bare: true);
        }
    }
}
