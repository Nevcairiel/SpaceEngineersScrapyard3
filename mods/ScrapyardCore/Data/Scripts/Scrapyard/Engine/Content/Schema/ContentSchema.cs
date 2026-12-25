using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Schema
{
    public enum Presence { Optional, Required, Conditional, Forbidden, Ineffective }

    public enum ValueKind
    {
        Text, Path, Version, ModId, Id, Reference, References, List, Mode, Atmosphere,
        Boolean, Number, Numbers, Count, Distance, Probability, Weight, Label, Colour
    }

    /// <summary>A scalar as written. The example key indexes the offline XML examples.</summary>
    public sealed class SchemaValue
    {
        public readonly string Name, ExampleKey, Purpose, Units, Constraints, Omission, Invalid;
        public readonly Presence Use;
        public readonly ValueRule Rule;
        public readonly Field Binding;
        public ValueKind Kind => Rule.Kind;
        public readonly string OnlyChoice;
        public IEnumerable<string> Choices
        {
            get
            {
                foreach (string value in Rule.Choices)
                    if (OnlyChoice == null || OnlyChoice == value) yield return value;
            }
        }
        public readonly float? Minimum;
        public float? Maximum => Rule.Maximum;

        internal SchemaValue(string key, string name, ValueRule rule, string purpose, string omission,
            string invalid, Presence? use, string constraints, string units, float? effectiveMinimum, Field binding, string onlyChoice)
        {
            OnlyChoice = onlyChoice;
            Binding = binding;
            Name = name;
            ExampleKey = key + (name == null ? "/text()" : "/@" + name);
            Rule = rule;
            Purpose = purpose;
            Omission = omission;
            Invalid = invalid;
            Use = use ?? rule.Use;
            Constraints = constraints;
            Units = units;
            // An anchor must place at least one piece after resolving its slot profile.
            Minimum = effectiveMinimum ?? rule.Minimum;
        }
    }

    /// <summary>An immediate XML context. Following child links can lead back to the same context.</summary>
    public sealed class SchemaElement
    {
        public readonly string Parent, Name, ExampleKey, Purpose, Omission, Invalid, Constraints;
        public readonly Presence Use;
        public readonly bool Repeatable, ExclusiveChildren;
        private readonly string _forbiddenChild;
        public SchemaValue Text { get; private set; }
        private readonly List<SchemaValue> _attributes = new List<SchemaValue>();

        internal SchemaElement(string parent, string name, string purpose, string omission,
            string invalid, Presence use, string constraints, bool repeatable, bool exclusiveChildren, string forbiddenChild)
        {
            Parent = parent;
            Name = name;
            ExampleKey = parent == null ? name : parent + "/" + name;
            Purpose = purpose;
            Omission = omission;
            Invalid = invalid;
            Use = use;
            Constraints = constraints;
            Repeatable = repeatable;
            ExclusiveChildren = exclusiveChildren;
            _forbiddenChild = forbiddenChild;
        }

        public IEnumerable<SchemaValue> Attributes
        {
            get { foreach (var value in _attributes) yield return value; }
        }

        public SchemaValue Attribute(string name)
        {
            foreach (var value in _attributes)
                if (value.Name == name) return value;
            return null;
        }

        public IEnumerable<SchemaElement> Children
        {
            get
            {
                foreach (var child in ContentSchema.All)
                    if (child.Parent == Name) yield return child;
            }
        }

        public Presence ChildUse(SchemaElement child) =>
            child.Name == _forbiddenChild ? Presence.Forbidden : child.Use;

        internal void Field(Field binding, string purpose, string omission,
            Presence? use = null, string constraints = null, string invalid = null,
            string units = null, float? effectiveMinimum = null, string onlyChoice = null)
        {
            Field(binding.IsText ? null : binding.Name, binding.Rule, purpose, omission, use ?? binding.Use,
                constraints, invalid, units, effectiveMinimum, binding, onlyChoice);
        }

        internal void Field(string name, ValueRule rule, string purpose, string omission,
            Presence? use = null, string constraints = null, string invalid = null,
            string units = null, float? effectiveMinimum = null, Field binding = null, string onlyChoice = null)
        {
            var value = new SchemaValue(ExampleKey, name, rule, purpose, omission, invalid ?? Invalid,
                use, constraints, units, effectiveMinimum, binding, onlyChoice);
            if (name == null) Text = value;
            else _attributes.Add(value);
        }
    }

    /// <summary>Version 1 authoring facts. Shared by the name scan, readers and editor generator.</summary>
    public static partial class ContentSchema
    {
        private static readonly List<SchemaElement> Elements = new List<SchemaElement>();

        static ContentSchema()
        {
            Documents();
            foreach (string root in new[] { ContentRules.Manifest, ContentRules.Content })
            {
                Definitions(root);
                Sets(root);
            }
            Pieces();
            Placements();
            Filters();
            Rules();
        }

        public static IEnumerable<SchemaElement> All
        {
            get { foreach (var element in Elements) yield return element; }
        }

        /// <summary>Use null for the parent of a document root. Names are case-sensitive.</summary>
        public static SchemaElement Find(string parent, string name)
        {
            foreach (var e in Elements)
                if (e.Parent == parent && e.Name == name) return e;
            return null;
        }

        private static SchemaElement Element(string parent, string name, string purpose, string omission,
            string invalid, Presence use = Presence.Optional, string constraints = null, bool repeatable = false,
            bool exclusiveChildren = false, string forbiddenChild = null)
        {
            var element = new SchemaElement(parent, name, purpose, omission, invalid, use, constraints, repeatable, exclusiveChildren, forbiddenChild);
            Elements.Add(element);
            return element;
        }
    }
}
