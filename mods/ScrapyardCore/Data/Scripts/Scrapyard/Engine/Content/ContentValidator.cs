using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Checks the merged content across definitions. A definition that can't work is taken
    /// out of the registry with an error, and so is whatever can't work without it; a
    /// reference to it is dropped with a message of its own. Warnings never take anything out.
    /// </summary>
    public static class ContentValidator
    {
        private const int NamesInAMessage = 5;

        public static void Run(ContentRegistry registry)
        {
            var run = new Validation(registry);
            run.WarnUnreferenced();
            run.WarnConditionsThatNeverHold();
            run.CheckDatapadSets();
            run.CheckLootAndProcessing();

            run.CheckCycles();

            // The anchor check looks at the pools as they end up, so dead references go
            // first; a theme it takes out can leave more of them behind.
            run.DropDeadReferences();
            run.CheckAnchorsAlwaysGiveAPiece();
            run.DropDeadReferences();
            run.RemoveUnusedSlotPools();
            run.WarnEntriesNoThemeCanUse();
            run.EmitUnreferenced();
        }

        private sealed class Validation
        {
            private readonly ContentRegistry _registry;
            private readonly ContentLog _log;

            // Structures and pools this run took out, for the message of a reference to them.
            // The value is the key of the processing rule set a structure went for, when
            // that is why and the structure's own id is in no error; null otherwise.
            private readonly Dictionary<string, string> _disabled = new Dictionary<string, string>();

            // Structures whose error has already said that the pool entries for them go too.
            // By structure key: the mods that error was logged at.
            private readonly Dictionary<string, HashSet<string>> _toldWith = new Dictionary<string, HashSet<string>>();

            private readonly List<ContentMessage> _unreferenced = new List<ContentMessage>();
            private readonly Dictionary<string, ModContent> _mods = new Dictionary<string, ModContent>();

            // Whether the cycle search follows the entries extensions added.
            private bool _followExtensions = true;

            public Validation(ContentRegistry registry)
            {
                _registry = registry;
                _log = registry.Log;
                foreach (ModContent mod in registry.Mods)
                    _mods[mod.Id] = mod;
            }

            // --- content nothing refers to --------------------------------------------

            // Found on the content as written, before anything is taken out, and said at
            // the end, and only to a mod without errors: what a mod got wrong may well be
            // what named the thing, and "nothing refers to this" would then send the author
            // the wrong way. The warnings come once the errors are gone.
            public void EmitUnreferenced()
            {
                var unsure = new HashSet<string>();
                foreach (ContentMessage message in _log.Messages)
                {
                    if (message.Severity == ContentSeverity.Error)
                        unsure.Add(message.Mod);
                }

                foreach (ModContent mod in _registry.Mods)
                {
                    if (mod.ExtensionSkipped)
                        unsure.Add(mod.Id);
                }

                foreach (ContentMessage warning in _unreferenced)
                {
                    if (!unsure.Contains(warning.Mod))
                        _log.Warning(warning.Mod, warning.File, warning.Kind, warning.Id, warning.Text);
                }
            }

            private void Later(string mod, string file, string kind, string id, string text)
            {
                _unreferenced.Add(new ContentMessage { Mod = mod, File = file, Kind = kind, Id = id, Text = text });
            }

            public void WarnUnreferenced()
            {
                var pieces = new HashSet<string>();
                var loot = new HashSet<string>();
                var datapads = new HashSet<string>();

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries)
                        pieces.Add(entry.Ref);
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        pieces.Add(slot.Ref);
                    if (structure.Loot != null)
                        loot.Add(structure.Loot);
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    pieces.Add(theme.Anchor.Ref);
                    foreach (SlotDef slot in theme.Slots)
                        pieces.Add(slot.Ref);
                    if (theme.Loot != null)
                        loot.Add(theme.Loot);
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    foreach (LootRule rule in set.Rules)
                    {
                        if (rule.Datapads != null)
                            datapads.Add(rule.Datapads.From);
                    }
                }

                foreach (ModContent mod in _registry.Mods)
                {
                    // A set named by the defaults or by a profile is meant to be used; if
                    // nothing takes it from there, the unused profile is what gets reported.
                    if (!string.IsNullOrEmpty(mod.Defaults.Structure.Loot))
                        loot.Add(ContentIds.Qualify(mod.Defaults.Structure.Loot, mod.Id));

                    foreach (Profile<StructureValues> profile in mod.StructureProfiles)
                    {
                        if (!string.IsNullOrEmpty(profile.Values.Loot))
                            loot.Add(ContentIds.Qualify(profile.Values.Loot, mod.Id));
                        if (!profile.Used)
                            Later(mod.Id, profile.File, DefinitionBuilder.StructureProfileKind, profile.Id, "nothing names this profile");
                    }

                    foreach (Profile<SlotValues> profile in mod.SlotProfiles)
                    {
                        if (!profile.Used)
                            Later(mod.Id, profile.File, DefinitionBuilder.SlotProfileKind, profile.Id, "nothing names this profile");
                    }
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    if (!pieces.Contains(structure.Key))
                        Later(structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id, "no pool, slot or anchor refers to this structure, so it never appears");
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    if (!pool.Generated && !pieces.Contains(pool.Key))
                        Later(pool.Mod, pool.File, DefinitionBuilder.PoolKind, pool.Id, "no pool, slot or anchor refers to this pool, so it is never used");
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    if (!loot.Contains(set.Key))
                        Later(set.Mod, set.File, DefinitionBuilder.LootKind, set.Id, "no structure, profile, theme or mod default names this loot rule set");
                }

                foreach (DatapadSet set in _registry.DatapadSets.Values)
                {
                    if (!datapads.Contains(set.Key))
                        Later(set.Mod, set.File, DefinitionBuilder.DatapadKind, set.Id, "no loot rule takes datapads from this set");
                }
            }

            // --- conditions -----------------------------------------------------------

            public void WarnConditionsThatNeverHold()
            {
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    string planet = OnlyBlockedPlanets(theme.Conditions);
                    if (planet != null)
                        _log.Warning(theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id, "every planet it allows is also blocked (" + planet + "), so the theme never appears");

                    WarnSlot(theme.Anchor, DefinitionBuilder.ThemeKind, theme.Key);
                    foreach (SlotDef slot in theme.Slots)
                        WarnSlot(slot, DefinitionBuilder.ThemeKind, theme.Key);
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        WarnSlot(slot, DefinitionBuilder.StructureKind, structure.Key);
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        string planet = OnlyBlockedPlanets(entry.Conditions);
                        if (planet != null)
                            EntryMessage(false, pool, entry, ": every planet it allows is also blocked (" + planet + "), so it is never picked");
                    }
                }
            }

            // A message about an entry: at its pool, or for an entry written in a slot at
            // the slot's owner, whose pool the author never named.
            private void EntryMessage(bool error, PoolDef pool, PoolEntry entry, string text)
            {
                string kind = pool.Generated ? pool.OwnerKind : DefinitionBuilder.PoolKind;
                // An extension's entry is in another mod's pool, which its author named with the mod id.
                string id = pool.Generated ? pool.OwnerId : ContentIds.Shown(pool.Key, entry.Mod);
                text = (pool.Generated ? pool.SlotLabel + ": " : "") + "entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "'" + (text.StartsWith(":") ? "" : " ") + text;
                if (error)
                    _log.Error(entry.Mod, entry.File, kind, id, text);
                else
                    _log.Warning(entry.Mod, entry.File, kind, id, text);
            }

            private void WarnSlot(SlotDef slot, string kind, string ownerKey)
            {
                string id = ContentIds.Shown(ownerKey, slot.Mod);
                string planet = OnlyBlockedPlanets(slot.Conditions);
                if (planet != null)
                    _log.Warning(slot.Mod, slot.File, kind, id, "the slot for " + SlotTarget(slot) + ": every planet it allows is also blocked (" + planet + "), so it is never used");
            }

            // The allowed planets when all of them are blocked too; null otherwise.
            private static string OnlyBlockedPlanets(ConditionSet conditions)
            {
                if (conditions == null || conditions.AllowedPlanets.Count == 0)
                    return null;

                foreach (string planet in conditions.AllowedPlanets)
                {
                    if (!conditions.BlockedPlanets.Contains(planet))
                        return null;
                }

                return string.Join(", ", conditions.AllowedPlanets);
            }

            // An entry with conditions that hold in none of the themes whose content can reach it.
            public void WarnEntriesNoThemeCanUse()
            {
                var reached = new Dictionary<PoolEntry, List<string>>();
                var usable = new HashSet<PoolEntry>();
                var pools = new Dictionary<PoolEntry, PoolDef>();

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    var seen = new HashSet<string>();
                    var open = new Stack<string>();
                    open.Push(theme.Anchor.Ref);
                    foreach (SlotDef slot in theme.Slots)
                        open.Push(slot.Ref);

                    while (open.Count > 0)
                    {
                        string id = open.Pop();
                        if (!seen.Add(id))
                            continue;

                        PoolDef pool;
                        StructureDef structure;
                        if (_registry.Pools.TryGetValue(id, out pool))
                        {
                            foreach (PoolEntry entry in pool.Entries)
                            {
                                open.Push(entry.Ref);
                                if (entry.Conditions == null)
                                    continue;

                                List<string> themes;
                                if (!reached.TryGetValue(entry, out themes))
                                {
                                    themes = new List<string>();
                                    reached[entry] = themes;
                                    pools[entry] = pool;
                                }
                                themes.Add(ContentIds.Shown(theme.Key, entry.Mod));
                                if (CanHoldTogether(theme.Conditions, entry.Conditions))
                                    usable.Add(entry);
                            }
                        }
                        else if (_registry.Structures.TryGetValue(id, out structure))
                        {
                            foreach (SlotDef slot in structure.Slots)
                                open.Push(slot.Ref);
                        }
                    }
                }

                foreach (var pair in reached)
                {
                    PoolEntry entry = pair.Key;
                    if (usable.Contains(entry) || OnlyBlockedPlanets(entry.Conditions) != null)
                        continue;

                    pair.Value.Sort(StringComparer.Ordinal);
                    EntryMessage(false, pools[entry], entry, ": its conditions can't hold together with those of any theme that uses "
                        + (pools[entry].Generated ? "it" : "this pool") + " (" + Names(pair.Value) + "), so it is never picked");
                }
            }

            private static bool CanHoldTogether(ConditionSet a, ConditionSet b)
            {
                if (a == null || b == null)
                    return true;

                if ((a.Atmosphere == AtmosphereRule.Required && b.Atmosphere == AtmosphereRule.Forbidden)
                    || (a.Atmosphere == AtmosphereRule.Forbidden && b.Atmosphere == AtmosphereRule.Required))
                    return false;

                // Without an allowed list any planet does, and nobody can block them all.
                List<string> allowed = a.AllowedPlanets.Count > 0 ? a.AllowedPlanets : b.AllowedPlanets;
                if (allowed.Count == 0)
                    return true;

                foreach (string planet in allowed)
                {
                    if (a.BlockedPlanets.Contains(planet) || b.BlockedPlanets.Contains(planet))
                        continue;
                    if (a.AllowedPlanets.Count > 0 && !a.AllowedPlanets.Contains(planet))
                        continue;
                    if (b.AllowedPlanets.Count > 0 && !b.AllowedPlanets.Contains(planet))
                        continue;
                    return true;
                }

                return false;
            }

            // --- loot, datapads, processing -------------------------------------------

            // A rule that names a missing datapad set keeps its loot and drops no datapads.
            public void CheckDatapadSets()
            {
                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    for (int i = 0; i < set.Rules.Count; i++)
                    {
                        DatapadDrop drop = set.Rules[i].Datapads;
                        if (drop == null || _registry.DatapadSets.ContainsKey(drop.From))
                            continue;

                        _log.Error(set.Mod, set.File, DefinitionBuilder.LootKind, set.Id,
                            "rule " + (i + 1) + ": <Datapads> From=\"" + ContentIds.Shown(drop.From, set.Mod) + "\": "
                            + Missing(DefinitionBuilder.DatapadKind, drop.From, "datapad set", set.Mod, "From") + ". The rule drops no datapads");
                        set.Rules[i].Datapads = null;
                    }
                }
            }

            // A structure or theme that names a missing set is taken out. One message per
            // mod and missing set: a wrong mod default would otherwise repeat for every item.
            public void CheckLootAndProcessing()
            {
                var uses = new Dictionary<string, SetUse>();
                var structures = new List<StructureDef>();
                var reasons = new Dictionary<string, string>();

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    // Without its loot a piece is still what the author built, so it stays
                    // and only has none. The set may be another mod's that isn't loaded.
                    if (!string.IsNullOrEmpty(structure.Loot) && !_registry.LootRuleSets.ContainsKey(structure.Loot))
                    {
                        Note(uses, true, structure.Loot, structure.LootFrom, structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Key);
                        structure.Loot = "";
                    }

                    // Without its processing a piece would spawn with blocks the author
                    // meant to take out, so it is not used.
                    string reason = null;
                    foreach (string id in structure.Processing)
                    {
                        if (_registry.ProcessingRuleSets.ContainsKey(id))
                            continue;

                        // Whoever loses a pool entry to this is told, unless the error is at their own mod.
                        SetUse use = Note(uses, false, id, structure.ProcessingFrom, structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Key);
                        HashSet<string> told;
                        if (!_toldWith.TryGetValue(structure.Key, out told))
                            _toldWith[structure.Key] = told = new HashSet<string>();
                        told.Add(use.Mod);
                        reason = id;
                    }

                    if (reason == null)
                        continue;
                    structures.Add(structure);
                    reasons[structure.Key] = reason;
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Loot == null || _registry.LootRuleSets.ContainsKey(theme.Loot))
                        continue;
                    Note(uses, true, theme.Loot, theme.LootFrom, theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Key);
                    theme.Loot = null;
                }

                // One error where the name is written: on the item itself, or in the
                // profile or the Defaults it is taken from, however many take it there.
                foreach (SetUse use in uses.Values)
                {
                    bool one = use.Users.Count == 1;
                    string text = (use.Loot ? "Loot" : "Processing") + " names '" + ContentIds.Shown(use.Set, use.Mod) + "': "
                        + Missing(use.Loot ? DefinitionBuilder.LootKind : DefinitionBuilder.ProcessingKind, use.Set, use.Loot ? "loot rule set" : "processing rule set",
                            use.Mod, use.Loot ? "Loot" : "Processing") + ". ";

                    if (!use.Shared)
                        text += use.Loot
                            ? "It gets no loot from it"
                            : "Without it the piece would keep blocks it is meant to lose, so the structure is not used, and neither is a pool entry for it";
                    else
                        text += Names(use.Users) + (one ? " takes it from here and " : " take it from here and ")
                            + (use.Loot
                                ? (one ? "gets no loot from it" : "get no loot from it")
                                : (one ? "is not used, and neither is a pool entry for it" : "are not used, and neither are the pool entries for them"));

                    _log.Error(use.Mod, use.File, use.Kind, use.Id, text);
                }

                foreach (StructureDef structure in structures)
                {
                    // The one error above has said it; not one more for each pool entry.
                    RemoveStructure(structure, reasons[structure.Key]);
                }
            }

            // One place a missing set is named, with what takes the name from there.
            private sealed class SetUse
            {
                public bool Loot;
                public string Set;

                /// <summary>Whether the name is in a profile or the Defaults, not on the item itself.</summary>
                public bool Shared;

                public string Mod, File, Kind, Id;
                public readonly List<string> Users = new List<string>();
            }

            // userKey: the key of the structure or theme that takes the name.
            private static SetUse Note(Dictionary<string, SetUse> uses, bool loot, string set, ValueSource from, string mod, string file, string kind, string userKey)
            {
                var use = new SetUse { Loot = loot, Set = set, Shared = from != null, Mod = mod, File = file, Kind = kind, Id = ContentIds.IdOf(userKey) };
                if (from != null)
                {
                    use.Mod = from.Mod;
                    use.File = from.File;
                    use.Kind = from.Kind;
                    use.Id = from.Id;
                }

                string key = loot + "\n" + set + "\n" + use.Mod + "\n" + use.Kind + "\n" + use.Id;
                SetUse known;
                if (!uses.TryGetValue(key, out known))
                {
                    uses[key] = use;
                    known = use;
                }
                known.Users.Add(kind.ToLowerInvariant() + " '" + ContentIds.Shown(userKey, known.Mod) + "'");
                return known;
            }

            // --- cycles ---------------------------------------------------------------

            // A pool that leads back to itself, or a structure whose slots do, would nest
            // without end. Everything on the cycle is taken out. An extension can only cost
            // itself, so entries an extension added to a pool on a cycle go first; what is
            // still a cycle without them is the cycle of the definitions themselves.
            public void CheckCycles()
            {
                // First the cycles that are there without any extension: those are the
                // definitions' own, and no extension is to blame for them.
                RemoveCycles(false);

                while (DropExtensionEntriesOnCycles())
                {
                }

                RemoveCycles(true);
            }

            private void RemoveCycles(bool withExtensions)
            {
                foreach (List<string> cycle in FindCycles(withExtensions))
                {
                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        StructureDef structure;
                        if (_registry.Pools.TryGetValue(id, out pool))
                        {
                            if (!pool.Generated)
                                _log.Error(pool.Mod, pool.File, DefinitionBuilder.PoolKind, pool.Id, CycleText(cycle, pool.Mod));
                            RemovePool(pool);
                        }
                        else if (_registry.Structures.TryGetValue(id, out structure))
                        {
                            _log.Error(structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id, CycleText(cycle, structure.Mod));
                            RemoveStructure(structure);
                        }
                    }
                }
            }

            private string CycleText(List<string> cycle, string mod)
            {
                return "is part of a reference cycle (" + string.Join(", ", Named(cycle, mod)) + "): a piece would lead back to itself without end. None of them is used";
            }

            private bool DropExtensionEntriesOnCycles()
            {
                bool dropped = false;
                foreach (List<string> cycle in FindCycles(true))
                {
                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        if (!_registry.Pools.TryGetValue(id, out pool))
                            continue;

                        for (int i = pool.Entries.Count - 1; i >= 0; i--)
                        {
                            PoolEntry entry = pool.Entries[i];
                            if (!entry.Extension || entry.Weight <= 0 || !cycle.Contains(entry.Ref))
                                continue;

                            _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, ContentIds.Shown(pool.Key, entry.Mod),
                                "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: it is part of a reference cycle (" + string.Join(", ", Named(cycle, entry.Mod))
                                + "), so a piece would lead back to itself without end");
                            pool.Entries.RemoveAt(i);
                            dropped = true;
                        }
                    }
                }
                return dropped;
            }

            // The members as the author of the given mod writes them.
            private static List<string> Named(List<string> cycle, string mod)
            {
                var named = new List<string>();
                foreach (string key in cycle)
                {
                    if (!ContentIds.IsGenerated(key))
                        named.Add("'" + ContentIds.Shown(key, mod) + "'");
                }
                named.Sort(StringComparer.Ordinal);
                return named;
            }

            private List<List<string>> FindCycles(bool withExtensions)
            {
                _followExtensions = withExtensions;
                var index = new Dictionary<string, int>();
                var low = new Dictionary<string, int>();
                var stack = new List<string>();
                var onStack = new HashSet<string>();
                var cycles = new List<List<string>>();
                int next = 0;

                var nodes = new List<string>(_registry.Pools.Keys);
                nodes.AddRange(_registry.Structures.Keys);
                foreach (string node in nodes)
                {
                    if (!index.ContainsKey(node))
                        Visit(node, index, low, stack, onStack, cycles, ref next);
                }

                return cycles;
            }

            private List<string> Targets(string id)
            {
                var targets = new List<string>();
                PoolDef pool;
                StructureDef structure;
                if (_registry.Pools.TryGetValue(id, out pool))
                {
                    // An entry with a weight of 0 is never picked, so it leads nowhere.
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight > 0 && (_followExtensions || !entry.Extension))
                            targets.Add(entry.Ref);
                    }
                }
                else if (_registry.Structures.TryGetValue(id, out structure))
                {
                    foreach (SlotDef slot in structure.Slots)
                        targets.Add(slot.Ref);
                }
                return targets;
            }

            // Tarjan's strongly connected components; a component is a cycle when it has
            // more than one member or refers to itself.
            private void Visit(string node, Dictionary<string, int> index, Dictionary<string, int> low, List<string> stack, HashSet<string> onStack,
                List<List<string>> cycles, ref int next)
            {
                index[node] = next;
                low[node] = next;
                next++;
                stack.Add(node);
                onStack.Add(node);

                bool toItself = false;
                foreach (string target in Targets(node))
                {
                    if (target == node)
                        toItself = true;
                    if (!_registry.Pools.ContainsKey(target) && !_registry.Structures.ContainsKey(target))
                        continue;

                    if (!index.ContainsKey(target))
                    {
                        Visit(target, index, low, stack, onStack, cycles, ref next);
                        low[node] = Math.Min(low[node], low[target]);
                    }
                    else if (onStack.Contains(target))
                    {
                        low[node] = Math.Min(low[node], index[target]);
                    }
                }

                if (low[node] != index[node])
                    return;

                var component = new List<string>();
                string member;
                do
                {
                    member = stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    onStack.Remove(member);
                    component.Add(member);
                }
                while (member != node);

                if (component.Count > 1 || toItself)
                    cycles.Add(component);
            }

            // --- anchors --------------------------------------------------------------

            // An anchor must always give a piece, so no pool it draws from may have a weight
            // for "nothing". On an anchor line that weight leaves gaps and is fine.
            //
            // An extension can only cost itself: an entry an extension added that leads an
            // anchor to such a pool is left out of its pool, and the theme stays.
            public void CheckAnchorsAlwaysGiveAPiece()
            {
                var gone = new List<ThemeDef>();
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Anchor.Placement is LinePlacement)
                        continue;

                    // First without what extensions added: what is found then is the
                    // theme's own, and no extension is to blame for it.
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, false, null);
                    if (nothing == null)
                    {
                        DropExtensionEntriesThatLeadToNothing(theme);
                        continue;
                    }

                    _log.Error(theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id,
                        "the anchor draws from pool '" + ContentIds.Shown(nothing.Key, theme.Mod) + "', which has a NothingWeight. An anchor must always give a piece, so the theme is not used; "
                        + "use a pool without NothingWeight for the anchor");
                    gone.Add(theme);
                }

                foreach (ThemeDef theme in gone)
                    RemoveTheme(theme);
            }

            // The first pool with a NothingWeight that drawing from the given key can lead
            // to; null when there is none. Entries with a weight of 0 are never picked.
            // path, when given, gets the entries followed to that pool, from the start on.
            private PoolDef NothingPoolFrom(string start, bool followExtensions, List<KeyValuePair<PoolDef, PoolEntry>> path)
            {
                var cameBy = new Dictionary<string, KeyValuePair<PoolDef, PoolEntry>>();
                var seen = new HashSet<string> { start };
                var open = new Queue<string>();
                open.Enqueue(start);
                while (open.Count > 0)
                {
                    string key = open.Dequeue();
                    PoolDef pool;
                    if (!_registry.Pools.TryGetValue(key, out pool))
                        continue;

                    if (pool.NothingWeight > 0)
                    {
                        KeyValuePair<PoolDef, PoolEntry> step;
                        while (path != null && cameBy.TryGetValue(key, out step))
                        {
                            path.Insert(0, step);
                            key = step.Key.Key;
                        }
                        return pool;
                    }

                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight <= 0 || (entry.Extension && !followExtensions) || !seen.Add(entry.Ref))
                            continue;
                        cameBy[entry.Ref] = new KeyValuePair<PoolDef, PoolEntry>(pool, entry);
                        open.Enqueue(entry.Ref);
                    }
                }
                return null;
            }

            // The theme's own pools lead its anchor to no "nothing"; what does now came with
            // an extension. On each way there, the extension entry nearest the pool with the
            // NothingWeight is the one that brought it in: the entries before it only lead
            // to a pool that was fine until then. That entry is left out, at its own mod.
            private void DropExtensionEntriesThatLeadToNothing(ThemeDef theme)
            {
                while (true)
                {
                    var path = new List<KeyValuePair<PoolDef, PoolEntry>>();
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, true, path);
                    if (nothing == null)
                        return;

                    KeyValuePair<PoolDef, PoolEntry> last = path.FindLast(step => step.Value.Extension);
                    PoolDef pool = last.Key;
                    PoolEntry entry = last.Value;
                    _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, ContentIds.Shown(pool.Key, entry.Mod),
                        "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: the anchor of theme '" + ContentIds.Shown(theme.Key, entry.Mod)
                        + "' draws from this pool, and the entry leads to pool '" + ContentIds.Shown(nothing.Key, entry.Mod) + "', which has a NothingWeight. An anchor must always give a piece");
                    pool.Entries.Remove(entry);
                }
            }

            // --- references to what isn't there ---------------------------------------

            // Runs until nothing changes: taking one definition out can leave another
            // without something it needs.
            public void DropDeadReferences()
            {
                bool changed = true;
                while (changed)
                {
                    changed = false;

                    foreach (PoolDef pool in new List<PoolDef>(_registry.Pools.Values))
                    {
                        for (int i = pool.Entries.Count - 1; i >= 0; i--)
                        {
                            PoolEntry entry = pool.Entries[i];
                            if (Exists(entry.Ref))
                                continue;

                            // What goes wrong for a pool made from a slot's entries is said at the slot.
                            // Not said again to a mod that has the error about the structure itself.
                            HashSet<string> told;
                            if (!_toldWith.TryGetValue(entry.Ref, out told) || !told.Contains(entry.Mod))
                                EntryMessage(true, pool, entry, "is dropped: " + MissingPiece(entry.Ref, entry.Mod, "Ref"));
                            pool.Entries.RemoveAt(i);
                            changed = true;
                        }

                        if (HasAWeight(pool))
                            continue;

                        if (!pool.Generated)
                            _log.Error(pool.Mod, pool.File, DefinitionBuilder.PoolKind, pool.Id,
                                (pool.Entries.Count > 0 ? "has no entry with a Weight above 0" : pool.HadEntries ? "none of its entries can be used" : "has no entries") + ", so it can never give a piece. It is not used");
                        RemovePool(pool);
                        changed = true;
                    }

                    foreach (StructureDef structure in new List<StructureDef>(_registry.Structures.Values))
                    {
                        if (DropSlots(structure.Slots, DefinitionBuilder.StructureKind, structure.Key, "structure", ref changed))
                            continue;

                        RemoveStructure(structure);
                        changed = true;
                    }

                    foreach (ThemeDef theme in new List<ThemeDef>(_registry.Themes.Values))
                    {
                        bool ok = true;
                        if (!Exists(theme.Anchor.Ref))
                        {
                            _log.Error(theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id,
                                "the anchor can't be placed: " + MissingPiece(theme.Anchor.Ref, theme.Mod, "Ref") + ". A theme can't do without its anchor, so it is not used");
                            ok = false;
                        }

                        // With the theme gone for its anchor, its slots need no lines of their own.
                        ok = ok && DropSlots(theme.Slots, DefinitionBuilder.ThemeKind, theme.Key, "theme", ref changed);
                        if (ok)
                            continue;

                        RemoveTheme(theme);
                        changed = true;
                    }
                }
            }

            // False when a Required slot had to go: the owner can't do without it.
            private bool DropSlots(List<SlotDef> slots, string kind, string ownerKey, string ownerWord, ref bool changed)
            {
                string id;
                bool ok = true;
                var extensionsGone = new HashSet<string>();
                for (int i = slots.Count - 1; i >= 0; i--)
                {
                    SlotDef slot = slots[i];
                    if (Exists(slot.Ref))
                        continue;

                    // An extension's slot is in another mod's theme, which its author named with the mod id.
                    id = ContentIds.Shown(ownerKey, slot.Mod);
                    string what = MissingPiece(slot.Ref, slot.Mod, "Ref");
                    if (slot.Required && slot.Extension != null)
                    {
                        // An extension added the slot. Its mistake costs that extension,
                        // not the definition it adds to.
                        _log.Error(slot.Mod, slot.File, kind, id, "the Required slot for " + SlotTarget(slot) + " can't be placed: " + what
                            + ". So this extension of the " + ownerWord + " is not used; the " + ownerWord + " itself stays");
                        extensionsGone.Add(slot.Extension);
                        continue;
                    }

                    if (slot.Required)
                    {
                        _log.Error(slot.Mod, slot.File, kind, id, "the Required slot for " + SlotTarget(slot) + " can't be placed: " + what + ". So this " + ownerWord + " is not used either");
                        ok = false;
                    }
                    else
                    {
                        _log.Error(slot.Mod, slot.File, kind, id, "the slot for " + SlotTarget(slot) + " is dropped: " + what);
                    }

                    slots.RemoveAt(i);
                    changed = true;
                }

                if (extensionsGone.Count > 0)
                {
                    _registry.Disabled += extensionsGone.Count;
                    slots.RemoveAll(s => s.Extension != null && extensionsGone.Contains(s.Extension));
                    changed = true;
                }

                return ok;
            }

            // A pool made from a slot's entries goes when its slot or the slot's owner went.
            public void RemoveUnusedSlotPools()
            {
                var used = new HashSet<string>();
                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        used.Add(slot.Ref);
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    used.Add(theme.Anchor.Ref);
                    foreach (SlotDef slot in theme.Slots)
                        used.Add(slot.Ref);
                }

                foreach (PoolDef pool in new List<PoolDef>(_registry.Pools.Values))
                {
                    if (pool.Generated && !used.Contains(pool.Key))
                        _registry.Pools.Remove(pool.Key);
                }
            }

            private static string SlotTarget(SlotDef slot)
            {
                return slot.OwnPool != null ? "its own entries (" + slot.OwnPool.SlotLabel + ")" : "'" + ContentIds.Shown(slot.Ref, slot.Mod) + "'";
            }

            private static bool HasAWeight(PoolDef pool)
            {
                foreach (PoolEntry entry in pool.Entries)
                {
                    if (entry.Weight > 0)
                        return true;
                }
                return false;
            }

            private bool Exists(string key)
            {
                return _registry.Structures.ContainsKey(key) || _registry.Pools.ContainsKey(key);
            }

            // Why a reference to a structure or pool, written in the given mod, leads nowhere.
            private string MissingPiece(string key, string mod, string attribute)
            {
                if (ContentIds.IsGenerated(key))
                    return "none of its entries can be used";

                string shown = ContentIds.Shown(key, mod);
                string reason;
                if (_disabled.TryGetValue(key, out reason))
                    return "'" + shown + "' is not used"
                        + (reason != null ? ": it names the processing rule set '" + ContentIds.Shown(reason, mod) + "', which can't be used" : " (see its error)");

                return WhyMissing(key, "structure or pool", mod, attribute, DefinitionBuilder.StructureKind, DefinitionBuilder.PoolKind);
            }

            private string Missing(string kind, string key, string word, string mod, string attribute)
            {
                return WhyMissing(key, word, mod, attribute, kind);
            }

            // Why nothing of these kinds has the key that a reference written in the given
            // mod stands for.
            private string WhyMissing(string key, string word, string mod, string attribute, params string[] kinds)
            {
                string owner = ContentIds.ModOf(key);
                string id = ContentIds.IdOf(key);
                ModContent content;
                if (!_mods.TryGetValue(owner, out content))
                    return _registry.LeftOutIds.Contains(owner) ? "the content of mod '" + owner + "' is not used (see its error)" : "no loaded mod has the id '" + owner + "'";

                foreach (string kind in kinds)
                {
                    if (content.IsRejected(kind, id))
                        return (kinds.Length == 1 ? "the " + word + " " : "") + "'" + ContentIds.Shown(key, mod) + "' has an error of its own and is not used";
                }

                return (owner == mod ? "no " + word + " has the id '" + id + "'" : "mod '" + owner + "' has no " + word + " with the id '" + id + "'")
                    + RegistryMerger.ElsewhereHint(_registry, mod, key, attribute, kinds);
            }

            // --- taking definitions out -----------------------------------------------

            private void RemoveStructure(StructureDef structure, string reason = null)
            {
                if (!_registry.Structures.Remove(structure.Key))
                    return;
                _disabled[structure.Key] = reason;
                _registry.Disabled++;
            }

            private void RemovePool(PoolDef pool)
            {
                if (!_registry.Pools.Remove(pool.Key))
                    return;
                _disabled[pool.Key] = null;
                if (pool.Generated)
                    return;

                _registry.Disabled++;

                // Another mod's extension goes with the pool; that mod is told.
                var told = new HashSet<string>();
                foreach (PoolEntry entry in pool.Entries)
                {
                    if (entry.Mod != pool.Mod && told.Add(entry.Mod))
                        _log.Warning(entry.Mod, entry.File, DefinitionBuilder.PoolKind, pool.Key,
                            "this mod's extension is skipped: the pool of mod '" + pool.Mod + "' it adds to is not used (see its error)");
                }
            }

            private void RemoveTheme(ThemeDef theme)
            {
                if (!_registry.Themes.Remove(theme.Key))
                    return;
                _registry.Disabled++;

                var told = new HashSet<string>();
                foreach (SlotDef slot in theme.Slots)
                {
                    if (slot.Mod != theme.Mod && told.Add(slot.Mod))
                        _log.Warning(slot.Mod, slot.File, DefinitionBuilder.ThemeKind, theme.Key,
                            "this mod's extension is skipped: the theme of mod '" + theme.Mod + "' it adds to is not used (see its error)");
                }
            }

            // "'A', 'B' and 3 more" for a long list.
            private static string Names(List<string> names)
            {
                if (names.Count <= NamesInAMessage)
                    return string.Join(", ", names);
                return string.Join(", ", names.GetRange(0, NamesInAMessage)) + " and " + (names.Count - NamesInAMessage) + " more";
            }
        }
    }
}
