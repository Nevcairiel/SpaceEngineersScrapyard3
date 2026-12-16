using System;
using System.Collections.Generic;
using Scrapyard.Engine.Commands;

namespace Scrapyard.Engine.Settings
{
    /// <summary>One service per world. The running services never share a mutable object with a file snapshot.</summary>
    public sealed class SettingsService
    {
        private const string SignalKey = "Signals.Enabled";
        private const string SignalsUnavailable = "Signal service unavailable this session.";
        private const string DirectorKey = "Director.Enabled";
        private const string Manual = "edit XML while stopped";
        private const string Unavailable = "Director unavailable this session.";
        public Func<string> LogStatus;
        public Action<bool> DebugChanged;
        private readonly SettingsStore _store;
        private readonly SettingsResolution _startup;
        public readonly Content.ContentLog StartupIssues = new Content.ContentLog();
        private readonly Func<bool?> _director;
        private readonly Action<bool> _switch;
        private readonly Func<bool?> _signals;
        private readonly Action<bool> _setSignals;
        private bool _editing, _temporary;

        public SettingsFile File => _store.File;
        public readonly WorldSettings Active = new WorldSettings();

        public SettingsService(SettingsStore store, Func<bool?> director, Action<bool> setDirector,
            Func<bool?> signals = null, Action<bool> setSignals = null)
        {
            _store = store;
            _startup = File.Resolution;
            StartupIssues.Add(_startup.Log);
            if (store.Blocked)
                StartupIssues.Error(Content.ContentLoader.EngineName, SettingsResolution.FileName, "Recovery", null, SettingsStore.Inspect);
            foreach (var field in SettingsCatalogue.All)
                field.Restore(Active, _startup.Values);
            _director = director;
            _switch = setDirector;
            _signals = signals;
            _setSignals = setSignals;
        }

        public void NoteTemporarySwitch()
        {
            _temporary = true;
        }

        public List<string> Execute(AdminCommand command)
        {
            ReplySeverity severity;
            return Execute(command, out severity);
        }

        public List<string> Execute(AdminCommand command, out ReplySeverity severity)
        {
            severity = ReplySeverity.Normal;
            Setting field = command.Setting;
            if (field == null) return Listing(command.SettingsGroup);
            if (!command.Reset && command.SettingValue == null) return Detail(field, out severity);
            severity = ReplySeverity.Error;
            if (!field.ChatWritable) return One(field.Key + " is read-only here. Please " + Manual + ".");
            if (_editing) return One("Settings busy. Try again.");
            _editing = true;
            try
            {
                var old = File;
                string error = _store.Save(field, command.Reset ? null : command.SettingValue);
                if (error != null) return One(error);

                severity = ReplySeverity.Normal;
                var saved = File.Resolution.Values;
                if (field.Timing == SettingTiming.NextScan)
                {
                    // The scan reads these together on the game thread. Do not start a scan or pulse here.
                    foreach (var other in SettingsCatalogue.All)
                        if (other.Timing == SettingTiming.NextScan)
                            other.Restore(Active, saved);
                }
                else if (field.Key == DirectorKey)
                {
                    _temporary = false;
                    if (DirectorState().HasValue)
                    {
                        try { _switch(saved.DirectorEnabled); }
                        catch (Exception) { } // The getter below is authoritative, even after an exception.
                    }
                }

                string change = old == File ? " already " : " " + field.Format(old.Resolution.Values) + " -> ";
                string result = field.Key + change + Saved(field);
                if (field.Key == DirectorKey || field.Key == SignalKey)
                {
                    bool director = field.Key == DirectorKey;
                    bool wanted = director ? saved.DirectorEnabled : saved.Signals.Enabled;
                    bool? state = director ? DirectorState() : SignalState();
                    if (!director && state.HasValue && state != wanted)
                    {
                        try { _setSignals(wanted); }
                        catch (Exception) { } // Read back the live switch even if a callback failed.
                        state = SignalState();
                    }
                    if (director && state.HasValue) Active.DirectorEnabled = state.Value;
                    if (state == wanted) result += ", active now";
                    else
                    {
                        severity = ReplySeverity.Error;
                        result += state.HasValue
                            ? ", switch failed. Active " + BooleanText(state.Value) + ". Retry to apply."
                            : ", saved for next world load. " + (director ? Unavailable : SignalsUnavailable);
                    }
                }
                else if (field.Key == "Logging.Debug")
                {
                    field.Restore(Active, saved);
                    DebugChanged?.Invoke(Active.Debug);
                    string problem = LogStatus?.Invoke();
                    if (!string.IsNullOrEmpty(problem)) severity = ReplySeverity.Warning;
                    result += ", active now" + problem;
                }
                else if (field.Timing == SettingTiming.WorldLoad)
                    result += ", saved for next world load (active " + field.Format(Active) + ")";
                else
                    result += ", next scan";

                var lines = One(result);
                if (_store.Blocked) lines.Add("Saved, but pending-file cleanup failed.");
                Warnings(field, lines, saved.Signals.DiscoveryRange > old.Resolution.Values.Signals.DiscoveryRange);
                if (lines.Count > 1 && severity == ReplySeverity.Normal) severity = ReplySeverity.Warning;
                return lines;
            }
            finally { _editing = false; }
        }

        private bool? SignalState()
        {
            try { return _signals?.Invoke(); }
            catch (Exception) { return null; }
        }

        private bool? DirectorState()
        {
            try { return _director(); }
            catch (Exception) { return null; }
        }

        private static string BooleanText(bool state) => state ? "true" : "false";

        private static List<string> One(string text) => new List<string> { text };

        private static string Timing(Setting field)
        {
            if (!field.ChatWritable) return Manual;
            if (field.Timing == SettingTiming.Immediate) return "applies immediately";
            return field.Timing == SettingTiming.NextScan ? "next scan" : "next world load";
        }

        private static string Source(SettingsResolution data, Setting field)
        {
            if (data.FellBack(field)) return "default, invalid override";
            return data.SourceOf(field) == SettingSource.WorldFile ? "world" : "default";
        }

        private string Saved(Setting field)
        {
            return field.Format(File.Resolution.Values) + " (" + Source(File.Resolution, field) + ")";
        }

        private string Row(Setting field, out ReplySeverity severity)
        {
            var data = File.Resolution;
            string source = Source(data, field);
            string saved = field.Format(data.Values);
            string label = field.Key + " = ";
            string timing = ", " + Timing(field);
            severity = data.FellBack(field) ? ReplySeverity.Warning : ReplySeverity.Normal;
            if (field.Key == DirectorKey || field.Key == SignalKey)
            {
                bool director = field.Key == DirectorKey;
                bool? live = director ? DirectorState() : SignalState();
                if (!live.HasValue)
                {
                    severity = ReplySeverity.Warning;
                    return label + "unavailable this session (saved " + saved + " from " + source + " for next world load)";
                }
                string current = BooleanText(live.Value);
                bool temporary = director && _temporary;
                if (current != saved)
                {
                    if (!temporary) severity = ReplySeverity.Warning;
                    source = (temporary ? "temporary, " : "") + "saved " + saved + " from " + source;
                }
                else if (temporary) source = "temporary, matches " + source;
                return label + current + " (" + source + ")" + timing;
            }

            string running = field.Format(Active);
            if (field.Timing == SettingTiming.WorldLoad)
            {
                string original = Source(_startup, field);
                if (running != saved) source = original + ", pending " + saved + " from " + source;
                else if (original != source) source = original + ", pending source " + source;
            }
            string health = field.Key == "Logging.Debug" ? LogStatus?.Invoke() : null;
            if (!string.IsNullOrEmpty(health)) severity = ReplySeverity.Warning;
            string units = string.IsNullOrEmpty(field.Units) ? "" : " " + field.Units;
            return label + running + units + " (" + source + ")" + timing + health;
        }

        public List<string> Listing(string group)
        {
            var lines = new List<string>();
            string section = null;
            foreach (var field in SettingsCatalogue.All)
            {
                if (group != null && !string.Equals(group, field.Group, StringComparison.OrdinalIgnoreCase)) continue;
                if (section != field.Group)
                {
                    section = field.Group;
                    lines.Add("[" + section + "]");
                }
                ReplySeverity severity;
                string row = Row(field, out severity) + ", default " + field.Default + ", " + field.Allowed;
                if (!string.IsNullOrEmpty(field.RelatedKey)) row += ", related " + field.RelatedKey;
                lines.Add(row);
            }
            if (lines.Count == 0) return lines;
            if (_store.Blocked) lines.Add("Writes blocked. Check recovery files while stopped and restart.");
            if (!File.Resolution.Editable) lines.Add(SettingsEditor.FixFile);
            return lines;
        }

        private List<string> Detail(Setting field, out ReplySeverity severity)
        {
            var lines = One(Row(field, out severity));
            lines.Add(field.Description);
            string rule = field.Allowed + ", default " + field.Default;
            if (!string.IsNullOrEmpty(field.RelatedKey))
                rule += ", " + field.RelatedKey + " saved " + Saved(SettingsCatalogue.Find(field.RelatedKey));
            lines.Add(rule);
            int before = lines.Count;
            Warnings(field, lines, false);
            if (lines.Count > before) severity = ReplySeverity.Warning;
            return lines;
        }

        private void Warnings(Setting field, List<string> lines, bool discovery)
        {
            if (_store.Blocked) lines.Add("Writes blocked. Check recovery files while stopped and restart.");
            if (!File.Resolution.Editable)
            {
                lines.Add(SettingsEditor.FixFile);
                return; // Diagnostics for bad inputs can contain the admin's original XML text.
            }
            if (discovery) lines.Add("Newly discovered sites stay discovered.");
            foreach (var message in File.Resolution.Log.Messages)
                if (message.Kind == field.Key || message.Kind == field.Group ||
                    (field.Key == "Signals.VisibleRange" && message.Kind == "Signals.DiscoveryRange"))
                    lines.Add(message.Text);
        }
    }
}
