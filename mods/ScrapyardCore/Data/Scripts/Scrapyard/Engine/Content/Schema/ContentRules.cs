using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content.Schema
{
    /// <summary>The input grammar, before a profile or the containing definition can constrain a value.</summary>
    public class ValueRule
    {
        public readonly ValueKind Kind;
        public readonly Presence Use;
        public readonly float? Minimum, Maximum;

        internal ValueRule(ValueKind kind, Presence use = Presence.Optional, float? min = null, float? max = null)
        {
            Kind = kind;
            Use = use;
            Minimum = min;
            Maximum = max;
        }

        // Title and body are checked separately, after cleaning them. Labels count UTF-8 bytes.
        public bool ExceedsLimit(int length) => Maximum.HasValue && length > Maximum.Value;

        public virtual IEnumerable<string> Choices { get { yield break; } }
    }

    /// <summary>One ordered mapping for accepted spellings, parsed values and editor choices.</summary>
    public sealed class ChoiceRule<T> : ValueRule
    {
        private readonly KeyValuePair<string, T>[] _choices;

        public ChoiceRule(ValueKind kind, Presence use, params KeyValuePair<string, T>[] choices)
            : base(kind, use)
        {
            if (choices.Length == 0) throw new ArgumentException("Supply at least one choice.");
            _choices = new KeyValuePair<string, T>[choices.Length];
            choices.CopyTo(_choices, 0);
        }

        public override IEnumerable<string> Choices
        {
            get { foreach (var choice in _choices) yield return choice.Key; }
        }

        public bool TryRead(string text, out T value)
        {
            foreach (var choice in _choices)
            {
                if (choice.Key != text) continue;
                value = choice.Value;
                return true;
            }
            value = default(T);
            return false;
        }

        public string Description
        {
            get
            {
                var names = new List<string>(Choices);
                int last = names.Count - 1;
                return last == 0 ? names[0] : string.Join(", ", names.GetRange(0, last)) + " or " + names[last];
            }
        }
    }

    public sealed class TextRule : ValueRule
    {
        private readonly Func<string, bool> _valid;

        internal TextRule(ValueKind kind, Presence use, Func<string, bool> valid, int? max = null)
            : base(kind, use, max: max)
        {
            _valid = valid;
        }

        // Test a supplied value. The caller handles omission, including explicit empty overrides.
        public bool Accepts(string text) => text != null && _valid(text);
    }

    /// <summary>Required vector components depend on the frame, even when the XML class is shared.</summary>
    public sealed class VectorRule
    {
        public readonly Presence Use, Height;

        internal VectorRule(Presence use, Presence height = Presence.Required)
        {
            Use = use;
            Height = height;
        }

        public Presence Component(string axis) => axis == "y" ? Height : Presence.Required;
    }

    public static class ContentRules
    {
        public const string Manifest = "ScrapyardManifest";
        public const string Content = "ScrapyardContent";
        public const string ModIdPattern = "[A-Za-z0-9_-]+";
        public const string ColourPattern = "#[0-9A-Fa-f]{6}";
        private static readonly Regex Rgb = new Regex("^" + ColourPattern + @"\z");
        private static readonly Regex ModName = new Regex("^" + ModIdPattern + @"\z");

        private static KeyValuePair<string, T> Choice<T>(string text, T value) => new KeyValuePair<string, T>(text, value);

        public static readonly ChoiceRule<string> Version = new ChoiceRule<string>(ValueKind.Version, Presence.Required,
            Choice(ContentFileReader.SchemaVersion, ContentFileReader.SchemaVersion));
        public static readonly ChoiceRule<bool> Boolean = new ChoiceRule<bool>(ValueKind.Boolean, Presence.Optional,
            Choice("true", true), Choice("false", false));
        public static readonly ChoiceRule<bool> Mode = new ChoiceRule<bool>(ValueKind.Mode, Presence.Optional, Choice("Extend", true));
        public static readonly ChoiceRule<AtmosphereRule> Atmosphere = new ChoiceRule<AtmosphereRule>(ValueKind.Atmosphere, Presence.Required,
            Choice("Required", AtmosphereRule.Required), Choice("Forbidden", AtmosphereRule.Forbidden), Choice("Any", AtmosphereRule.Any));

        public static readonly TextRule ModId = new TextRule(ValueKind.ModId, Presence.Required, ModName.IsMatch);
        public static readonly TextRule Id = new TextRule(ValueKind.Id, Presence.Required, ValueParser.IsId);
        public static readonly TextRule Reference = new TextRule(ValueKind.Reference, Presence.Optional, ValueParser.IsReference);
        public static readonly TextRule RequiredReference = new TextRule(ValueKind.Reference, Presence.Required, ValueParser.IsReference);
        public static readonly TextRule Loot = new TextRule(ValueKind.Reference, Presence.Optional, t => t.Length == 0 || ValueParser.IsReference(t));
        public static readonly TextRule Owner = new TextRule(ValueKind.Text, Presence.Optional, t => t.Length != 0 && t.Trim() == t);
        public static readonly TextRule Path = new TextRule(ValueKind.Path, Presence.Required, t => t.Length != 0);
        public static readonly TextRule Nonempty = new TextRule(ValueKind.Text, Presence.Required, t => t.Length != 0);
        public static readonly TextRule Title = new TextRule(ValueKind.Text, Presence.Required, t => !string.IsNullOrWhiteSpace(t), DatapadText.MaxTitleLength);
        public static readonly TextRule Body = new TextRule(ValueKind.Text, Presence.Required, t => !string.IsNullOrWhiteSpace(t), DatapadText.MaxBodyLength);

        public static readonly ValueRule Text = new ValueRule(ValueKind.Text);
        public static readonly ValueRule List = new ValueRule(ValueKind.List);
        public static readonly TextRule References = new TextRule(ValueKind.References, Presence.Optional, ValueParser.IsReference);
        public static readonly ValueRule Label = new ValueRule(ValueKind.Label, max: DefinitionBuilder.MaxLabelBytes);
        public static readonly TextRule Colour = new TextRule(ValueKind.Colour, Presence.Optional, Rgb.IsMatch);
        public static readonly ValueRule Number = new ValueRule(ValueKind.Number);
        public static readonly ValueRule Nonnegative = new ValueRule(ValueKind.Number, min: 0);
        public static readonly ValueRule Slope = new ValueRule(ValueKind.Number, min: 0, max: 90);
        public static readonly ValueRule Angle = new ValueRule(ValueKind.Number, min: -360, max: 360);
        public static readonly ValueRule Angles = new ValueRule(ValueKind.Numbers, min: -360, max: 360);
        public static readonly ValueRule Probability = new ValueRule(ValueKind.Probability, min: 0, max: 1);
        public static readonly ValueRule Weight = new ValueRule(ValueKind.Weight, min: 0);
        public static readonly ValueRule Count = new ValueRule(ValueKind.Count, min: 0);
        public static readonly ValueRule Distance = new ValueRule(ValueKind.Distance, min: 0);
        public const int ScatterWarning = 10000;
        public static readonly ValueRule ScatterDistance = new ValueRule(ValueKind.Distance, Presence.Required, min: 0);

        public const int MinimumBlocks = 1;
        public static readonly VectorRule Corner = new VectorRule(Presence.Required);
        public static readonly VectorRule PinnedOffset = new VectorRule(Presence.Required, Presence.Conditional);
        public static readonly VectorRule LineOffset = new VectorRule(Presence.Conditional, Presence.Optional);
        public static readonly VectorRule Direction = new VectorRule(Presence.Conditional);
        public static readonly VectorRule Pivot = new VectorRule(Presence.Optional);
    }

    /// <summary>Scalar fallbacks. ValueResolver still chooses the source, preserving explicit zero, false and empty.</summary>
    public static class ContentDefaults
    {
        public const float MaxSlope = 25, MaxHeightVariation = 3;
        public const float GroundOffset = 0, Spacing = 0, Chance = 1, Weight = 1, NothingWeight = 0;
        public const bool Required = false, Poses = true;
        public const int Count = 1;
        public static readonly IntRange SinglePiece = new IntRange(Count, Count);
    }
}
