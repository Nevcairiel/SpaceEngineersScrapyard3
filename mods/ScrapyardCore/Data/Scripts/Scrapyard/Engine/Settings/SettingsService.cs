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
            Setting field = command.Setting;
            if (field == null) return Listing(command.SettingsGroup);
            if (!command.Reset && command.SettingValue == null) return Detail(field);
            if (!field.ChatWritable) return One(field.Key + " is read-only here. Please " + Manual + ".");
            if (_editing) return One("Settings busy. Try again.");
            _editing = true;
            try
            {
                var old = File;
                string error = _store.Save(field, command.Reset ? null : command.SettingValue);
                if (error != null) return One(error);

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
                if (field.Key == DirectorKey)
                {
                    bool? state = DirectorState();
                    if (state.HasValue)
                    {
                        Active.DirectorEnabled = state.Value;
                        result += state == saved.DirectorEnabled ? ", active now" :
                            ", switch failed. Active " + BooleanText(state.Value) + ". Retry to apply.";
                    }
                    else result += ", saved for next world load. " + Unavailable;
                }
                else if (field.Key == SignalKey)
                {
                    bool? state = SignalState();
                    if (state.HasValue && state != saved.Signals.Enabled)
                    {
                        try { _setSignals(saved.Signals.Enabled); }
                        catch (Exception) { } // Read back the live switch even if a callback failed.
                        state = SignalState();
                    }
                    if (!state.HasValue) result += ", saved for next world load. " + SignalsUnavailable;
                    else result += state == saved.Signals.Enabled ? ", active now" :
                        ", switch failed. Active " + BooleanText(state.Value) + ". Retry to apply.";
                }
                else if (field.Key == "Logging.Debug")
                {
                    field.Restore(Active, saved);
                    DebugChanged?.Invoke(Active.Debug);
                    result += ", active now" + (LogStatus?.Invoke() ?? "");
                }
                else if (field.Timing == SettingTiming.WorldLoad)
                    result += ", saved for next world load (active " + field.Format(Active) + ")";
                else
                    result += ", next scan";

                var lines = One(result);
                if (_store.Blocked) lines.Add("Saved, but pending-file cleanup failed.");
                Warnings(field, lines, saved.Signals.DiscoveryRange > old.Resolution.Values.Signals.DiscoveryRange);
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

        private string State(Setting field, bool detail)
        {
            string saved = Saved(field);
            if (field.Key == DirectorKey)
            {
                bool? live = DirectorState();
                if (!live.HasValue) return Unavailable + " Saved " + saved + " for next world load";
                return (_temporary ? "temporary " : "active ") + BooleanText(live.Value) + ", startup " + saved + ", applies immediately";
            }

            if (field.Key == SignalKey)
            {
                bool? live = SignalState();
                if (!live.HasValue) return SignalsUnavailable + " Saved " + saved + " for next world load";
                return (live == File.Resolution.Values.Signals.Enabled ? "active " + saved :
                    "active " + BooleanText(live.Value) + ", saved " + saved) + ", applies immediately";
            }
            if (field.Key == "Logging.Debug") return saved + (LogStatus?.Invoke() ?? "");
            string running = field.Format(Active);
            if (field.Timing == SettingTiming.WorldLoad &&
                (running != field.Format(File.Resolution.Values) || _startup.SourceOf(field) != File.Resolution.SourceOf(field)))
                return "active " + running + (detail ? " (" + Source(_startup, field) + ")" : "") + ", pending " + saved;
            return saved;
        }

        private string Row(Setting field, bool detail)
        {
            string units = string.IsNullOrEmpty(field.Units) ? "" : " " + field.Units;
            return field.Key + " " + State(field, detail) + units + (field.Key == DirectorKey || field.Key == SignalKey ? "" : ", " + Timing(field));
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
                string row = Row(field, true) + ", default " + field.Default + ", " + field.Allowed;
                if (!string.IsNullOrEmpty(field.RelatedKey)) row += ", related " + field.RelatedKey;
                lines.Add(row);
            }
            if (lines.Count == 0) return lines;
            if (_store.Blocked) lines.Add("Writes blocked. Check recovery files while stopped and restart.");
            if (!File.Resolution.Editable) lines.Add(SettingsEditor.FixFile);
            return lines;
        }

        private List<string> Detail(Setting field)
        {
            var lines = One(Row(field, true));
            lines.Add(field.Description);
            string rule = field.Allowed + ", default " + field.Default;
            if (!string.IsNullOrEmpty(field.RelatedKey))
                rule += ", " + field.RelatedKey + " " + Saved(SettingsCatalogue.Find(field.RelatedKey));
            lines.Add(rule);
            Warnings(field, lines, false);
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
