using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Settings;

namespace Scrapyard.Engine.Reports
{
    // One static inventory per content load, after validation and owner checks.
    public static class ContentReports
    {
        public static ReportResult Settings(SettingsService service, string group)
        {
            if (service == null) return ReportResult.Problem("Settings unavailable.");
            var rows = service.Listing(group);
            if (rows.Count == 0) return ReportResult.Problem("Unknown settings group.");
            var text = new ReportText();
            text.Line("Scrapyard world settings");
            foreach (string row in rows) text.Line(row);
            return ReportResult.Done(text);
        }

        public static ReportResult Inventory(ContentRegistry registry)
        {
            var text = new ReportText();
            text.Line(registry.Summary);
            if (registry.LoadOrder.Count == 0)
                foreach (var mod in registry.Mods) Mod(text, registry, mod);
            foreach (var entry in registry.LoadOrder)
            {
                if (text.Full) break;
                if (entry.Accepted != null && registry.Mods.Contains(entry.Accepted))
                    Mod(text, registry, entry.Accepted);
                else
                    text.Line("Skipped mod  " + ReportText.Safe(entry.Name) + "  ID " + (entry.Id ?? "(unknown)") + "  See /sy errors.");
            }
            return ReportResult.Done(text);
        }

        private static bool Active(ContentRegistry r, ModContent mod, WrittenDef def, string key)
        {
            if (mod.IsRejected(def.Kind, def.Id)) return false;
            switch (def.Kind)
            {
                case Kinds.Structure: return r.Structures.ContainsKey(key);
                case Kinds.Theme: return r.Themes.ContainsKey(key);
                case Kinds.Pool: return r.Pools.ContainsKey(key);
                case Kinds.LootRules: return r.LootRuleSets.ContainsKey(key);
                case Kinds.ProcessingRules: return r.ProcessingRuleSets.ContainsKey(key);
                case Kinds.DatapadSet: return r.DatapadSets.ContainsKey(key);
                case Kinds.SlotProfile: return mod.SlotProfiles.Exists(p => p.Id == def.Id);
                case Kinds.StructureProfile: return mod.StructureProfiles.Exists(p => p.Id == def.Id);
                default: return false;
            }
        }

        private static string Count(int n, string noun)
        {
            return n.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + noun + (n == 1 ? "" : "s");
        }

        // Count surviving members once on their owner, after merging and validation.
        private static string Members(ContentRegistry r, string kind, string key)
        {
            switch (kind)
            {
                case Kinds.LootRules:
                    var rules = r.LootRuleSets[key].Rules;
                    int selectors = 0;
                    foreach (var rule in rules) selectors += rule.Blocks.Count;
                    return Count(rules.Count, "rule") + ", " + Count(selectors, "block selector") + "  ";
                case Kinds.ProcessingRules:
                    var set = r.ProcessingRuleSets[key];
                    int remove = set.RemoveBlocks.Count, clear = set.ClearInventories.Count;
                    return Count(remove + clear, "rule") + " (" + remove + " remove, " + clear + " clear)  ";
                case Kinds.DatapadSet:
                    return Count(r.DatapadSets[key].Entries.Count, "datapad") + "  ";
                case Kinds.Theme:
                    var theme = r.Themes[key];
                    // A theme without its anchor is never registered.
                    return Count(1, "anchor") + ", " + Count(theme.Slots.Count, "slot") + "  ";
                case Kinds.Pool:
                    return Entries(r.Pools[key]) + "  ";
                default: return "";
            }
        }

        private static string Entries(PoolDef pool)
        {
            int count = pool.Entries.Count;
            return count == 1 ? "1 entry" : count + " entries";
        }

        private static void Mod(ReportText text, ContentRegistry r, ModContent mod)
        {
            text.Line();
            text.Line("Mod " + mod.Id);
            var defs = new List<WrittenDef>(mod.Written);
            defs.Sort((a, b) => a.Kind == b.Kind ? string.CompareOrdinal(a.Id, b.Id) : string.CompareOrdinal(a.Kind, b.Kind));
            for (int i = 0; i < defs.Count && !text.Full;)
            {
                int start = i, used = 0;
                string kind = defs[i].Kind;
                while (i < defs.Count && defs[i].Kind == kind)
                {
                    if (Active(r, mod, defs[i], ContentIds.Key(mod.Id, defs[i].Id))) used++;
                    i++;
                }
                text.Line("  " + kind + "  " + used + " active, " + (i - start - used) + " rejected");
                for (int j = start; j < i && !text.Full; j++)
                {
                    var def = defs[j];
                    string key = ContentIds.Key(mod.Id, def.Id);
                    bool active = Active(r, mod, def, key);
                    text.FileLine("    " + (active ? "" : "REJECTED  ") + key + "  " + (active ? Members(r, kind, key) : ""), def.File,
                        def.InlineIn == null ? "" : "  in " + def.InlineIn);
                    if (!active)
                    {
                        foreach (var issue in r.Log.Messages)
                            if (issue.Mod == mod.Id && issue.Id == def.Id && issue.Kind == kind && issue.Severity == ContentSeverity.Error)
                            {
                                text.Line("      " + issue.ReportText);
                                break;
                            }
                    }
                }
            }
            if (mod.RejectedUnnamed > 0) text.Line("  Rejected unnamed definitions or extensions  " + mod.RejectedUnnamed);
            foreach (var ext in mod.Extensions)
            {
                string key = ContentIds.Qualify(ext.Id, mod.Id);
                bool active = ext is PoolDef ? r.Pools.ContainsKey(key) : r.Themes.ContainsKey(key);
                bool empty = ext is PoolDef ? ((PoolDef)ext).Entries.Count == 0 : ((ThemeDef)ext).Slots.Count == 0;
                string outcome = !ext.ExtensionMerged || !active ? "skipped" : empty ? "applied (empty)" : "applied";
                text.FileLine("  Extension  " + key + "  ", ext.File, "  " + outcome);
            }
            var generated = new HashSet<string>();
            var accepted = new Dictionary<string, HashSet<PoolEntry>>();
            foreach (var entry in mod.Entries)
            {
                if (text.Full) break;
                PoolDef pool;
                bool present = r.Pools.TryGetValue(entry.Pool, out pool);
                if (present && pool.Generated && generated.Add(pool.Key))
                    text.Line("  Generated pool  " + pool.Key + "  " + Entries(pool) + "  " + pool.OwnerKind + " " + pool.OwnerId + " " + pool.SlotLabel);
                HashSet<PoolEntry> entries = null;
                if (present && !accepted.TryGetValue(entry.Pool, out entries))
                    accepted[entry.Pool] = entries = new HashSet<PoolEntry>(pool.Entries);
                if (entries == null || entry.Entry == null || !entries.Contains(entry.Entry))
                    text.FileLine("  Rejected entry  " + entry.Pool + " #" + entry.Index + "  " + entry.Target + "  ", entry.File);
            }
        }

        public static ReportResult Errors(ContentLog content, ContentLog settings, ContentLog startup)
        {
            var text = new ReportText();
            bool any = false;
            foreach (var severity in new[] { ContentSeverity.Error, ContentSeverity.Warning })
            {
                int count = 0;
                foreach (var log in new[] { content, settings, startup })
                {
                    if (log == null) continue;
                    foreach (var m in log.Messages)
                    {
                        if (text.Full) return ReportResult.Done(text);
                        if (m.Severity != severity) continue;
                        if (any) text.Line();
                        if (count == 0)
                        {
                            text.Line(severity == ContentSeverity.Error ? "Errors" : "Warnings");
                            text.Line();
                        }
                        any = true;
                        string section = log == settings ? "Settings" : log == startup ? "Startup" : m.OwnerCheck ? "Owner" : null;
                        string title = m.Kind ?? "Content file";
                        if (m.EmptyExtension) title += " extension for";
                        if (m.Id != null) title += " " + m.Id;
                        if (section != null) title = "[" + section + "] " + title;
                        text.Line(++count + ". " + title);
                        if (m.Mod != null && log == content) text.Line("   Mod    " + m.Mod);
                        if (m.File != null)
                            text.FileLine("   File   ", m.File, m.Line > 0 ? " line " + m.Line : "");
                        if (m.Field != null)
                            text.Line("   " + m.Field + " = " + (m.Input == null ? "(missing)" : "\"" + ReportText.Safe(m.Input) + "\""));
                        text.Line();
                        text.Line("   " + (m.Detail ?? m.ReportText));
                        if (m.Remedy != null) text.Line("   " + m.Remedy);
                    }
                }
            }
            return any ? ReportResult.Done(text) : ReportResult.EmptyErrors;
        }
    }
}
