using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Commands
{
    public enum CommandKind { Help, Theme, Structure, Clusters, Repeat, Director }

    /// <summary>How the parser reads an argument, independently of its spelling.</summary>
    public enum CommandField { None, ContentId, ClusterId, Seed, Here, At, Within, On, Off }

    public enum CommandValue { Flag, ContentId, Int32, Int64, Double, Coordinates, Gps }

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
                return Optional ? "[" + text + "]" : text;
            }
        }
    }

    /// <summary>Reference data shared by command dispatch, compact help and documentation.</summary>
    public sealed class CommandDefinition
    {
        public readonly CommandKind Kind;
        public readonly string Name, Purpose, Effect, HelpNote;
        public readonly int HelpRank;
        public readonly bool Bare, AnyOptionOrder;
        private readonly List<CommandGroup> _groups;
        private readonly List<string> _examples;

        public CommandDefinition(CommandKind kind, string name, int helpRank, string purpose, string effect,
            CommandGroup[] groups, string[] examples, string helpNote = null, bool bare = false, bool anyOptionOrder = false)
        {
            Kind = kind;
            Name = name;
            HelpRank = helpRank;
            Purpose = purpose;
            Effect = effect;
            _groups = new List<CommandGroup>(groups);
            _examples = new List<string>(examples);
            HelpNote = helpNote;
            Bare = bare;
            AnyOptionOrder = anyOptionOrder;
        }

        public string Permission { get { return "Server admin"; } }

        public IEnumerable<CommandGroup> Groups
        {
            get { foreach (var group in _groups) yield return group; }
        }

        public IEnumerable<string> Examples
        {
            get { foreach (string example in _examples) yield return example; }
        }

        public CommandField Option(string word)
        {
            foreach (var group in _groups)
            {
                CommandField field = group.Option(word);
                if (field != CommandField.None)
                    return field;
            }
            return CommandField.None;
        }

        public string Syntax
        {
            get
            {
                string text = CommandCatalogue.Prefix + " " + (Bare ? "[" + Name + "]" : Name);
                foreach (var group in _groups)
                    text += " " + group.Syntax;
                return text;
            }
        }
    }
}
