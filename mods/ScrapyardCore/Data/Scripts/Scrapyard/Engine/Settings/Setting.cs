using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Scrapyard.Engine.Settings
{
    public enum SettingType { Boolean, Integer, Long, Double, Single }
    public enum SettingTiming { WorldLoad, Immediate, NextScan }

    /// <summary>The public reference data is also used to produce help and XML.</summary>
    public sealed class Setting
    {
        public readonly string Group, Name, Key, Description, Units, RelatedKey, Default;
        public readonly SettingType Type;
        public readonly SettingTiming Timing;
        public readonly long Minimum, Maximum;
        public readonly bool ExcludeMinimum;

        private readonly Func<WorldSettings, object> _get;
        private readonly Action<WorldSettings, object> _set;
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        private static readonly Regex Real = new Regex(@"\A[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z");
        private static readonly Regex Whole = new Regex(@"\A[0-9]+\z");
        private const NumberStyles DecimalStyle = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

        internal Setting(string key, string description, string units, SettingType type, SettingTiming timing,
            long minimum, long maximum, bool excludeMinimum, string relatedKey, WorldSettings defaults,
            Func<WorldSettings, object> get, Action<WorldSettings, object> set)
        {
            int dot = key.IndexOf('.');
            Key = key;
            Group = key.Substring(0, dot);
            Name = key.Substring(dot + 1);
            Description = description;
            Units = units;
            Type = type;
            Timing = timing;
            Minimum = minimum;
            Maximum = maximum;
            ExcludeMinimum = excludeMinimum;
            RelatedKey = relatedKey;
            _get = get;
            _set = set;
            Default = Format(defaults);
        }

        /// <summary>What it takes, for a description. An upper end that is only technical is left out.</summary>
        public string Allowed => Range(Maximum >= SettingsCatalogue.MaxDistanceMetres);

        /// <summary>What it takes, for a refusal: always with the upper end, as that may be the reason.</summary>
        public string Limits => Range(false);

        private string Range(bool open)
        {
            if (Type == SettingType.Boolean) return "true or false";
            string min = Minimum.ToString(Culture);
            if (Minimum == Maximum) return min + " only";
            string number = Type == SettingType.Integer || Type == SettingType.Long ? "a whole number" : "a number";
            if (open) return number + (ExcludeMinimum ? " above " + min : ", " + min + " or more");
            return number + (ExcludeMinimum ? " above " + min + " and at most " : " from " + min + " to ") + Maximum.ToString(Culture);
        }

        /// <summary>When a change in chat counts.</summary>
        public string Counts => Timing == SettingTiming.Immediate ? "at once"
            : Timing == SettingTiming.NextScan ? "within about 2 seconds" : "from the next load of the world";

        /// <summary>The default of a setting in ticks as a time at full simulation speed, from one second on.</summary>
        public string DefaultTime
        {
            get
            {
                long ticks;
                if (Units != "ticks" || !long.TryParse(Default, NumberStyles.None, Culture, out ticks) || ticks < 60) return null;
                bool minutes = ticks % 3600 == 0;
                double count = ticks / (minutes ? 3600.0 : 60.0);
                return count.ToString("0.##", Culture) + (minutes ? " minute" : " second") + (count == 1 ? "" : "s");
            }
        }

        public string Format(WorldSettings values)
        {
            object value = _get(values);
            switch (Type)
            {
                case SettingType.Boolean: return (bool)value ? "true" : "false";
                case SettingType.Integer: return ((int)value).ToString(Culture);
                case SettingType.Long: return ((long)value).ToString(Culture);
                case SettingType.Single:
                    float f = (float)value, parsedFloat;
                    string single = f.ToString("R", Culture);
                    return float.TryParse(single, DecimalStyle, Culture, out parsedFloat) && parsedFloat == f
                        ? single : f.ToString("G9", Culture);
                default:
                    double d = (double)value, parsed;
                    string number = d.ToString("R", Culture);
                    return double.TryParse(number, DecimalStyle, Culture, out parsed) && parsed == d
                        ? number : d.ToString("G17", Culture);
            }
        }

        // All assignment goes through the same parser. The values belong to a candidate only.
        internal bool Apply(WorldSettings candidate, string text)
        {
            if (text == null) return false;
            text = text.Trim(' ', '\t', '\n', '\r');
            switch (Type)
            {
                case SettingType.Boolean:
                    if (text != "true" && text != "false") return false;
                    _set(candidate, text == "true");
                    break;
                case SettingType.Integer:
                case SettingType.Long:
                    long n;
                    if (!Whole.IsMatch(text) || !long.TryParse(text, NumberStyles.None, Culture, out n)
                        || n < Minimum || n > Maximum) return false;
                    if (Type == SettingType.Long) _set(candidate, n);
                    else _set(candidate, (int)n);
                    break;
                default:
                    double value;
                    if (!Real.IsMatch(text) || !double.TryParse(text, DecimalStyle, Culture, out value)
                        || !InRange(value) || (value == 0 && NonzeroMantissa(text))) return false;
                    if (Type == SettingType.Single)
                    {
                        float f = (float)value;
                        if (!InRange(f) || (f == 0 && value != 0)) return false;
                        _set(candidate, f);
                    }
                    else _set(candidate, value);
                    break;
            }
            return true;
        }

        private bool InRange(double value)
        {
            return (ExcludeMinimum ? value > Minimum : value >= Minimum) && value <= Maximum;
        }

        private static bool NonzeroMantissa(string text)
        {
            foreach (char c in text)
            {
                if (c == 'e' || c == 'E') break;
                if (c >= '1' && c <= '9') return true;
            }
            return false;
        }

        internal void Restore(WorldSettings candidate, WorldSettings defaults)
        {
            _set(candidate, _get(defaults));
        }
    }
}
