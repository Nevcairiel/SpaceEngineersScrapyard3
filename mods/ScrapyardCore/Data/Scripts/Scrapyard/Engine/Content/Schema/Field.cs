using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Schema
{
    /// <summary>One input in the file. The surrounding element may impose further conditions.</summary>
    public abstract class Field
    {
        public readonly string Name, Expected, Inherit;
        public readonly ValueRule Rule;
        public readonly Presence Use;
        public readonly bool IsText;
        private readonly string _missing, _remedy, _suffix, _failure;

        internal Field(string name, ValueRule rule, string expected, Presence? use = null, bool text = false,
            string missing = null, string remedy = null, string suffix = null, string inherit = null, string failure = null)
        {
            Name = name;
            Rule = rule;
            Expected = expected;
            Use = use ?? rule.Use;
            IsText = text;
            _missing = missing ?? remedy;
            _remedy = remedy;
            _suffix = suffix;
            _failure = failure;
            Inherit = inherit;
        }

        internal void Report(string raw, Where at, ContentLog log, string prefix, string reason = null, string extra = "")
        {
            if (Inherit != null)
            {
                var warning = log.Warning(at, prefix + Name + ": expected " + Expected + ". The " + Inherit + " is inherited");
                warning.Field = Name;
                warning.Input = raw;
                return;
            }

            string written = IsText ? "<" + Name + ">" + raw + "</" + Name + ">"
                : raw == null ? Name + " is missing" : Name + "=\"" + raw + "\"";
            string message = (raw == null ? _missing : _remedy)
                ?? (written + ": " + (reason ?? _failure ?? "expected " + Expected) + _suffix);
            var issue = log.Error(at, prefix + message + extra);
            issue.Field = Name;
            issue.Input = raw;
            if (string.IsNullOrEmpty(prefix) && string.IsNullOrEmpty(extra) && raw != null &&
                _remedy == null && _failure == null && reason == null && _suffix == null)
            {
                issue.Detail = "Expected " + Expected + ".";
                if (at.Kind != Kinds.Structure) return;
                var field = ContentSchema.Find("ScrapyardContent", "Structure").Attribute(Name);
                if (field == null || field.Binding != this) return;
                issue.Detail = "Scrapyard skipped this structure because " + Name + " is invalid.";
                issue.Remedy = "Set " + Name + " to " + Expected + (string.IsNullOrEmpty(field.Units) ? "" : ", in " + field.Units) + ".";
            }
        }
    }

    /// <summary>Conversion is pure. A range can give a more specific reason than its grammar.</summary>
    internal delegate bool ConvertField<T>(string text, out T value, out string reason);

    public sealed class Field<T> : Field
    {
        public readonly T Fallback;
        private readonly ConvertField<T> _convert;
        private readonly T _invalid;

        internal Field(string name, ValueRule rule, string expected, ConvertField<T> convert,
            T fallback = default(T), Presence? use = null, bool text = false,
            string missing = null, string remedy = null, string suffix = null, string inherit = null,
            string failure = null, T invalid = default(T))
            : base(name, rule, expected, use, text, missing, remedy, suffix, inherit, failure)
        {
            Fallback = fallback;
            _convert = convert;
            _invalid = invalid;
        }

        // Some callers must choose the diagnostic location or suppress a known typo before reporting.
        internal bool Parse(string raw, out T value, out string reason)
        {
            reason = null;
            if (raw == null && Use != Presence.Required)
            {
                value = Fallback;
                return true;
            }
            if (raw != null && _convert(IsText ? raw.Trim() : raw, out value, out reason)) return true;
            value = _invalid;
            return false;
        }

        public bool TryRead(string raw, Where at, ContentLog log, out T value, string prefix = "")
        {
            string reason;
            if (Parse(raw, out value, out reason)) return true;
            Report(raw, at, log, prefix, reason);
            return false;
        }

        // Accumulate errors without skipping later fields. Signal warnings leave just this candidate unset.
        public T Read(string raw, Where at, ContentLog log, ref bool ok, string prefix = "")
        {
            T value;
            if (!TryRead(raw, at, log, out value, prefix) && Inherit == null) ok = false;
            return value;
        }
    }

    /// <summary>Processing is a list of references. A bad token never hides a later one.</summary>
    public sealed class ReferenceList : Field
    {
        private readonly TextRule _item;

        internal ReferenceList(string name, TextRule rule, string expected)
            : base(name, rule, expected)
        {
            _item = rule;
        }

        public List<string> Read(string raw, Where at, ContentLog log, ref bool ok)
        {
            var ids = ValueParser.IdList(raw);
            if (ids == null) return null;
            foreach (string id in ids)
            {
                if (_item.Accepts(id)) continue;
                Report(id, at, log, "");
                ok = false;
            }
            return ids;
        }
    }
}
