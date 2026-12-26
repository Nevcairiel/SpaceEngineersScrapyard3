using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Signals;

namespace Scrapyard.Engine.Settings
{
    public enum SettingSource { BuiltIn, WorldFile }

    /// <summary>One parse. A supplied value and the value actually selected can differ.</summary>
    public sealed class SettingsResolution
    {
        public const string FileName = "ScrapyardSettings.xml";
        public readonly WorldSettings Values = new WorldSettings();
        public readonly ContentLog Log = new ContentLog();
        public bool Complete { get; internal set; }
        public bool PairFallback { get; private set; }
        public bool Editable => Complete && CanWrite && Log.ErrorCount == 0 && !PairFallback;

        public bool Missing { get; internal set; }
        public bool CanWrite { get; internal set; } = true;

        private readonly Dictionary<Setting, string> _inputs = new Dictionary<Setting, string>();
        private readonly HashSet<Setting> _invalid = new HashSet<Setting>();
        private readonly HashSet<Setting> _applied = new HashSet<Setting>();

        public SettingSource SourceOf(Setting field)
        {
            return _applied.Contains(field) ? SettingSource.WorldFile : SettingSource.BuiltIn;
        }

        public string Input(Setting field)
        {
            string text;
            return _inputs.TryGetValue(field, out text) ? text : null;
        }

        internal bool FellBack(Setting field)
        {
            return _invalid.Contains(field) || (_inputs.ContainsKey(field) && !_applied.Contains(field));
        }

        internal void Error(string key, string reason)
        {
            Log.Error(ContentLoader.EngineName, FileName, key, null, reason);
        }

        private void Warn(string key, string reason)
        {
            Log.Warning(ContentLoader.EngineName, FileName, key, null, reason);
        }

        internal void Invalid(Setting field)
        {
            _invalid.Add(field);
        }

        internal void Supply(Setting field, string text)
        {
            _inputs.Add(field, text);
        }

        internal void Resolve()
        {
            foreach (Setting field in SettingsCatalogue.All)
            {
                string text = Input(field);
                if (text == null || _invalid.Contains(field)) continue;
                if (field.Apply(Values, text))
                    _applied.Add(field);
                else
                {
                    _invalid.Add(field);
                    Error(field.Key, "Invalid value '" + DisplayInput(text) + "'. Use " + field.Limits
                        + ". Built-in default " + field.Default + " selected.");
                }
            }

            var director = Values.Director;
            Pair("Director.MinSpawnDistance", director.MinSpawnDistance <= director.MaxSpawnDistance);
            Pair("Signals.VisibleSeconds", new SignalDisplay(Values.Signals).Valid);
            foreach (string warning in director.Warnings())
                Warn("Director", warning);
            if (director.MaxClustersPerArea == 0)
                Warn("Director.MaxClustersPerArea", "Zero stops all director attempts. Use a positive limit to allow spawns.");
            if (Values.Signals.DiscoveryRange > Values.Signals.VisibleRange)
                Warn("Signals.DiscoveryRange", "Discovery range " + Value("Signals.DiscoveryRange") +
                    " exceeds visible range " + Value("Signals.VisibleRange") +
                    ". Clusters can count as visited before their markers appear. Reduce DiscoveryRange if unintended.");
            if (Values.StaticBurial > 2.5f)
                Warn("Spawn.StaticBurial", Value("Spawn.StaticBurial") +
                    " m exceeds one large block. Reduce burial if structures would be hidden.");
        }

        private string Value(string key)
        {
            return SettingsCatalogue.Find(key).Format(Values);
        }

        private void Pair(string lowerKey, bool valid)
        {
            Setting lower = SettingsCatalogue.Find(lowerKey);
            Setting upper = SettingsCatalogue.Find(lower.RelatedKey);
            if (valid && !_invalid.Contains(lower) && !_invalid.Contains(upper)) return;
            PairFallback = true;
            var defaults = new WorldSettings();
            lower.Restore(Values, defaults);
            upper.Restore(Values, defaults);
            _applied.Remove(lower);
            _applied.Remove(upper);
            Warn(lower.Key, "Invalid pair. " + lower.Key + " = " + Supplied(lower) + ", "
                + upper.Key + " = " + Supplied(upper) + ". Set " + lower.Name + " at or below "
                + upper.Name + " or remove both overrides. Selected both built-in defaults "
                + lower.Default + " and " + upper.Default + ".");
        }

        private string Supplied(Setting field)
        {
            string text = Input(field);
            if (text != null) return "'" + DisplayInput(text) + "'";
            return _invalid.Contains(field) ? "invalid" : "default " + field.Default;
        }

        // One line, with each line break and tab shown as a space: a backslash would make the
        // reports withhold the line, which they do with any line that holds one.
        private static string DisplayInput(string text)
        {
            return text.Trim(' ', '\t', '\r', '\n').Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }
    }
}
