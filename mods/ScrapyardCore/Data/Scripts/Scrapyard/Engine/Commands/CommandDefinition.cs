using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Commands
{
    public enum CommandKind { Help, Theme, Structure, Clusters, Repeat, Director, Settings, Diagnostics, Content, Errors, Show, Debug, Measure, Tool, Ground, Loot, Spawn }

    /// <summary>How the parser reads an argument, independently of its spelling.</summary>
    public enum CommandField { None, ContentId, ClusterId, Seed, Here, At, Within, On, Off, Group, Theme, Structure, Pool, Slot, Number, Anchor, Key, Value, Reset, From, Fixed, Ground, As, Clear, Offset, Copy, Inspect, Preview, Overlaps }

    public enum CommandValue { Flag, ContentId, Int32, Int64, Double, Coordinates, Gps, SettingsGroup, SlotNumber, SettingKey, SettingValue }

    /// <summary>A positional value (no keyword), flag (no value), or keyword with a value.</summary>
    public sealed class CommandArgument
    {
        public readonly CommandField Field;
        public readonly string Keyword, Placeholder, Units, Description;
        private readonly List<CommandValue> _types;

        public CommandArgument(CommandField field, string keyword, string placeholder,
            string description, string units, params CommandValue[] types)
        {
            Field = field;
            Keyword = keyword;
            Placeholder = placeholder;
            _types = new List<CommandValue>(types);
            Description = description;
            Units = units;
        }

        public IEnumerable<CommandValue> ValueTypes
        {
            get { foreach (var type in _types) yield return type; }
        }

        public string Syntax
        {
            get
            {
                if (Placeholder == null)
                    return Keyword;
                string value = "<" + Placeholder + ">";
                return Keyword == null ? value : Keyword + " " + value;
            }
        }
    }

    /// <summary>Choose one alternative. An optional group records what omission means.</summary>
    public sealed class CommandGroup
    {
        public readonly string Name, Default;
        private readonly List<CommandArgument> _choices;

        public CommandGroup(string name, string whenOmitted, params CommandArgument[] choices)
        {
            Name = name;
            Default = whenOmitted;
            _choices = new List<CommandArgument>(choices);
        }

        public bool Optional { get { return Default != null; } }

        internal CommandField Option(string word)
        {
            foreach (var choice in _choices)
                if (choice.Keyword != null && string.Equals(choice.Keyword, word, StringComparison.OrdinalIgnoreCase))
                    return choice.Field;
            return CommandField.None;
        }

        public IEnumerable<CommandArgument> Choices
        {
            get { foreach (var choice in _choices) yield return choice; }
        }

        public string Syntax
        {
            get
            {
                var parts = new List<string>();
                foreach (var choice in _choices)
                    parts.Add(choice.Syntax);
                string text = string.Join(" | ", parts);
                // Optional standalone values already have brackets, e.g. [group].
                if (Optional && parts.Count == 1 && text.StartsWith("<", StringComparison.Ordinal))
                    text = text.Substring(1, text.Length - 2);
                return Optional ? "[" + text + "]" : parts.Count > 1 ? "(" + text + ")" : text;
            }
        }
    }

    /// <summary>One synopsis. Alternative forms share a command name and permission.</summary>
    public sealed class CommandForm
    {
        private readonly List<CommandGroup> _groups;

        public readonly bool Copy;

        public CommandForm(params CommandGroup[] groups) : this(false, groups) { }

        public CommandForm(bool copy, params CommandGroup[] groups)
        {
            Copy = copy;
            _groups = new List<CommandGroup>(groups);
        }

        public IEnumerable<CommandGroup> Groups
        {
            get { foreach (var group in _groups) yield return group; }
        }
    }

    /// <summary>Reference data shared by command dispatch, compact help and documentation.</summary>
    public sealed class CommandDefinition
    {
        public readonly CommandKind Kind;
        public readonly string Name, Purpose, Effect, HelpNote, Alias;
        public readonly int HelpRank;
        public readonly bool Bare, AnyOptionOrder, ForAuthors;
        private readonly List<CommandForm> _forms;
        private readonly List<string> _examples;

        public CommandDefinition(CommandKind kind, string name, int helpRank, string purpose, string effect,
            CommandGroup[] groups, string[] examples, string helpNote = null, bool bare = false, bool anyOptionOrder = false,
            CommandForm[] alternatives = null, bool copy = false, string alias = null, bool forAuthors = false)
        {
            Kind = kind;
            Name = name;
            Alias = alias;
            HelpRank = helpRank;
            Purpose = purpose;
            Effect = effect;
            _forms = new List<CommandForm> { new CommandForm(copy, groups) };
            if (alternatives != null) _forms.AddRange(alternatives);
            _examples = new List<string>(examples);
            HelpNote = helpNote;
            Bare = bare;
            AnyOptionOrder = anyOptionOrder;
            ForAuthors = forAuthors;
        }

        public string Permission { get { return "Server admin"; } }

        public CommandForm Form(int index) => _forms[index];

        public IEnumerable<CommandForm> Forms
        {
            get { foreach (var form in _forms) yield return form; }
        }

        public IEnumerable<string> Examples
        {
            get { foreach (string example in _examples) yield return example; }
        }

        public CommandField Option(string word)
        {
            foreach (var form in _forms)
            foreach (var group in form.Groups)
            {
                CommandField field = group.Option(word);
                if (field != CommandField.None)
                    return field;
            }
            return CommandField.None;
        }

        public string Syntax(CommandForm form)
        {
            string text = CommandCatalogue.Prefix + " " + (Bare ? "[" + Name + "]" : Name);
            foreach (var group in form.Groups)
                text += " " + group.Syntax;
            return text;
        }

        public string FirstSyntax => Syntax(_forms[0]);
    }
}
