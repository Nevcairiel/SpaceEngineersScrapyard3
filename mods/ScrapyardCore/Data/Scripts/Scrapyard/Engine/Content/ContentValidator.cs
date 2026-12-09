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

            // Before the cycle search: a reference a mod wrote to a definition of its own
            // that is not used must not be followed into another mod's of the same id.
            run.DropDeadReferences();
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
            // The value says why when the item's own id is in no error; null otherwise.
            private readonly Dictionary<string, string> _disabled = new Dictionary<string, string>();

            // Structures whose error has already said that the pool entries for them go too.
            // By structure id: the mod whose error has said so.
            private readonly Dictionary<string, string> _toldWith = new Dictionary<string, string>();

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
                    if (mod.Defaults.Structure.Loot != null)
                        loot.Add(mod.Defaults.Structure.Loot);

                    foreach (Profile<StructureValues> profile in mod.StructureProfiles)
                    {
                        if (profile.Values.Loot != null)
                            loot.Add(profile.Values.Loot);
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
                    if (!pieces.Contains(structure.Id))
                        Later(structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id, "no pool, slot or anchor refers to this structure, so it never appears");
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    if (!pool.Generated && !pieces.Contains(pool.Id))
                        Later(pool.Mod, pool.File, DefinitionBuilder.PoolKind, pool.Id, "no pool, slot or anchor refers to this pool, so it is never used");
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    if (!loot.Contains(set.Id))
                        Later(set.Mod, set.File, DefinitionBuilder.LootKind, set.Id, "no structure, profile, theme or mod default names this loot rule set");
                }

                foreach (DatapadSet set in _registry.DatapadSets.Values)
                {
                    if (!datapads.Contains(set.Id))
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

                    WarnSlot(theme.Anchor, DefinitionBuilder.ThemeKind, theme.Id);
                    foreach (SlotDef slot in theme.Slots)
                        WarnSlot(slot, DefinitionBuilder.ThemeKind, theme.Id);
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        WarnSlot(slot, DefinitionBuilder.StructureKind, structure.Id);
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
                string id = pool.Generated ? pool.OwnerId : pool.Id;
                text = (pool.Generated ? pool.SlotLabel + ": " : "") + "entry '" + entry.Ref + "'" + (text.StartsWith(":") ? "" : " ") + text;
                if (error)
                    _log.Error(entry.Mod, entry.File, kind, id, text);
                else
                    _log.Warning(entry.Mod, entry.File, kind, id, text);
            }

            private void WarnSlot(SlotDef slot, string kind, string id)
            {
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
                                themes.Add(theme.Id);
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
                        if (drop == null || (_registry.DatapadSets.ContainsKey(drop.From) && !Lost(set.Mod, DefinitionBuilder.DatapadKind, drop.From)))
                            continue;

                        _log.Error(set.Mod, set.File, DefinitionBuilder.LootKind, set.Id,
                            "rule " + (i + 1) + ": <Datapads> From=\"" + drop.From + "\": " + Missing(DefinitionBuilder.DatapadKind, drop.From, "datapad set") + ". The rule drops no datapads");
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
                    if (!string.IsNullOrEmpty(structure.Loot) && !HasLoot(structure.Loot, structure.Mod))
                    {
                        Note(uses, true, structure.Loot, structure.LootFrom, structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id);
                        structure.Loot = "";
                    }

                    // Without its processing a piece would spawn with blocks the author
                    // meant to take out, so it is not used.
                    string reason = null;
                    foreach (string id in structure.Processing)
                    {
                        if (_registry.ProcessingRuleSets.ContainsKey(id) && !Lost(structure.Mod, DefinitionBuilder.ProcessingKind, id))
                            continue;
                        Note(uses, false, id, structure.ProcessingFrom, structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id);
                        reason = "it names the processing rule set '" + id + "', which can't be used";
                    }

                    if (reason == null)
                        continue;
                    structures.Add(structure);
                    reasons[structure.Id] = reason;
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Loot == null || HasLoot(theme.Loot, theme.Mod))
                        continue;
                    Note(uses, true, theme.Loot, theme.LootFrom, theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id);
                    theme.Loot = null;
                }

                // One error where the name is written: on the item itself, or in the
                // profile or the Defaults it is taken from, however many take it there.
                foreach (SetUse use in uses.Values)
                {
                    bool one = use.Users.Count == 1;
                    string text = (use.Loot ? "Loot" : "Processing") + " names '" + use.Set + "': "
                        + Missing(use.Loot ? DefinitionBuilder.LootKind : DefinitionBuilder.ProcessingKind, use.Set, use.Loot ? "loot rule set" : "processing rule set") + ". ";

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
                    _toldWith[structure.Id] = structure.Mod;
                    RemoveStructure(structure, reasons[structure.Id]);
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

            private static void Note(Dictionary<string, SetUse> uses, bool loot, string set, ValueSource from, string mod, string file, string kind, string id)
            {
                var use = new SetUse { Loot = loot, Set = set, Shared = from != null, Mod = mod, File = file, Kind = kind, Id = id };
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
                known.Users.Add(kind.ToLowerInvariant() + " '" + id + "'");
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
                    var named = Named(cycle);
                    string text = "is part of a reference cycle (" + string.Join(", ", named) + "): a piece would lead back to itself without end. None of them is used";

                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        StructureDef structure;
                        if (_registry.Pools.TryGetValue(id, out pool))
                        {
                            if (!pool.Generated)
                                _log.Error(pool.Mod, pool.File, DefinitionBuilder.PoolKind, pool.Id, text);
                            RemovePool(pool);
                        }
                        else if (_registry.Structures.TryGetValue(id, out structure))
                        {
                            _log.Error(structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id, text);
                            RemoveStructure(structure);
                        }
                    }
                }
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

                            _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, pool.Id,
                                "the entry '" + entry.Ref + "' this extension adds is left out: it is part of a reference cycle (" + string.Join(", ", Named(cycle))
                                + "), so a piece would lead back to itself without end");
                            pool.Entries.RemoveAt(i);
                            dropped = true;
                        }
                    }
                }
                return dropped;
            }

            private List<string> Named(List<string> cycle)
            {
                var named = new List<string>();
                foreach (string id in cycle)
                {
                    PoolDef pool;
                    if (!_registry.Pools.TryGetValue(id, out pool) || !pool.Generated)
                        named.Add("'" + id + "'");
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
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, theme, false, false) ?? NothingPoolFrom(theme.Anchor.Ref, theme, true, true);
                    if (nothing == null)
                        continue;

                    _log.Error(theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id,
                        "the anchor draws from pool '" + nothing.Id + "', which has a NothingWeight. An anchor must always give a piece, so the theme is not used; "
                        + "use a pool without NothingWeight for the anchor");
                    gone.Add(theme);
                }

                foreach (ThemeDef theme in gone)
                    RemoveTheme(theme);
            }

            // The first pool with a NothingWeight that drawing from the given id can lead to;
            // null when there is none. Entries with a weight of 0 are never picked. With
            // dropExtensions, an extension's entry that leads to such a pool is removed
            // from its pool, with an error at the extending mod, and not followed.
            private PoolDef NothingPoolFrom(string start, ThemeDef theme, bool followExtensions, bool dropExtensions)
            {
                var seen = new HashSet<string>();
                var open = new Stack<string>();
                open.Push(start);
                while (open.Count > 0)
                {
                    string id = open.Pop();
                    PoolDef pool;
                    if (!seen.Add(id) || !_registry.Pools.TryGetValue(id, out pool))
                        continue;
                    if (pool.NothingWeight > 0)
                        return pool;

                    for (int i = pool.Entries.Count - 1; i >= 0; i--)
                    {
                        PoolEntry entry = pool.Entries[i];
                        if (entry.Weight <= 0 || (entry.Extension && !followExtensions))
                            continue;

                        PoolDef nothing = dropExtensions && entry.Extension ? NothingPoolFrom(entry.Ref, theme, true, false) : null;
                        if (nothing == null)
                        {
                            open.Push(entry.Ref);
                            continue;
                        }

                        _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, pool.Id,
                            "the entry '" + entry.Ref + "' this extension adds is left out: the anchor of theme '" + theme.Id + "' draws from this pool, and the entry leads to pool '"
                            + nothing.Id + "', which has a NothingWeight. An anchor must always give a piece");
                        pool.Entries.RemoveAt(i);
                    }
                }
                return null;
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
                            if (Exists(entry.Ref, entry.Mod))
                                continue;

                            // What goes wrong for a pool made from a slot's entries is said at the slot.
                            // Said already for the mod whose structure it is; another mod's pool still hears it.
                            string told;
                            if (!_toldWith.TryGetValue(entry.Ref, out told) || told != entry.Mod)
                                EntryMessage(true, pool, entry, "is dropped: " + MissingPiece(entry.Ref, entry.Mod));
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
                        if (DropSlots(structure.Slots, structure.Mod, structure.File, DefinitionBuilder.StructureKind, structure.Id, "structure", ref changed))
                            continue;

                        RemoveStructure(structure);
                        changed = true;
                    }

                    foreach (ThemeDef theme in new List<ThemeDef>(_registry.Themes.Values))
                    {
                        bool ok = true;
                        if (!Exists(theme.Anchor.Ref, theme.Anchor.Mod))
                        {
                            _log.Error(theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id,
                                "the anchor can't be placed: " + MissingPiece(theme.Anchor.Ref, theme.Anchor.Mod) + ". A theme can't do without its anchor, so it is not used");
                            ok = false;
                        }

                        // With the theme gone for its anchor, its slots need no lines of their own.
                        ok = ok && DropSlots(theme.Slots, theme.Mod, theme.File, DefinitionBuilder.ThemeKind, theme.Id, "theme", ref changed);
                        if (ok)
                            continue;

                        RemoveTheme(theme);
                        changed = true;
                    }
                }
            }

            // False when a Required slot had to go: the owner can't do without it.
            private bool DropSlots(List<SlotDef> slots, string ownerMod, string ownerFile, string kind, string id, string ownerWord, ref bool changed)
            {
                bool ok = true;
                var extensionsGone = new HashSet<string>();
                for (int i = slots.Count - 1; i >= 0; i--)
                {
                    SlotDef slot = slots[i];
                    if (Exists(slot.Ref, slot.Mod))
                        continue;

                    string what = MissingPiece(slot.Ref, slot.Mod);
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
                    if (pool.Generated && !used.Contains(pool.Id))
                        _registry.Pools.Remove(pool.Id);
                }
            }

            private static string SlotTarget(SlotDef slot)
            {
                return slot.OwnPool != null ? "its own entries (" + slot.OwnPool.SlotLabel + ")" : "'" + slot.Ref + "'";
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

            // Whether a reference written by the mod leads somewhere. A definition the mod
            // wrote itself and that is not used is not stood in for by another mod's.
            private bool Exists(string id, string mod)
            {
                return (_registry.Structures.ContainsKey(id) || _registry.Pools.ContainsKey(id))
                    && !Lost(mod, DefinitionBuilder.StructureKind, id) && !Lost(mod, DefinitionBuilder.PoolKind, id);
            }

            // Whether the mod wrote a definition with this id that is not used.
            private bool Lost(string mod, string kind, string id)
            {
                ModContent content;
                return mod != null && _mods.TryGetValue(mod, out content) && content.IsRejected(kind, id);
            }

            private bool HasLoot(string id, string mod)
            {
                return _registry.LootRuleSets.ContainsKey(id) && !Lost(mod, DefinitionBuilder.LootKind, id);
            }

            // Why a reference to a structure or pool leads nowhere.
            private string MissingPiece(string id, string mod)
            {
                if (id.IndexOf('/') >= 0)
                    return "none of its entries can be used";
                if (Lost(mod, DefinitionBuilder.StructureKind, id) || Lost(mod, DefinitionBuilder.PoolKind, id))
                    return "this mod's '" + id + "' is not used (see its error)";
                string reason;
                if (_disabled.TryGetValue(id, out reason))
                    return "'" + id + "' is not used" + (reason != null ? ": " + reason : " (see its error)");

                foreach (ModContent other in _registry.Mods)
                {
                    if (other.IsRejected(DefinitionBuilder.StructureKind, id) || other.IsRejected(DefinitionBuilder.PoolKind, id))
                        return "'" + id + "' has an error of its own and is not used";
                }

                return "no structure or pool has the id '" + id + "'";
            }

            private string Missing(string kind, string id, string word)
            {
                foreach (ModContent mod in _registry.Mods)
                {
                    if (mod.IsRejected(kind, id))
                        return "the " + word + " '" + id + "' has an error of its own and is not used";
                }

                return "no " + word + " has the id '" + id + "'";
            }

            // --- taking definitions out -----------------------------------------------

            private void RemoveStructure(StructureDef structure, string reason = null)
            {
                if (!_registry.Structures.Remove(structure.Id))
                    return;
                _disabled[structure.Id] = reason;
                _registry.Disabled++;
            }

            private void RemovePool(PoolDef pool)
            {
                if (!_registry.Pools.Remove(pool.Id))
                    return;
                _disabled[pool.Id] = null;
                if (pool.Generated)
                    return;

                _registry.Disabled++;

                // Another mod's extension goes with the pool; that mod is told.
                var told = new HashSet<string>();
                foreach (PoolEntry entry in pool.Entries)
                {
                    if (entry.Mod != pool.Mod && told.Add(entry.Mod))
                        _log.Warning(entry.Mod, entry.File, DefinitionBuilder.PoolKind, pool.Id,
                            "this mod's extension is skipped: the pool of mod '" + pool.Mod + "' it adds to is not used (see its error)");
                }
            }

            private void RemoveTheme(ThemeDef theme)
            {
                if (!_registry.Themes.Remove(theme.Id))
                    return;
                _registry.Disabled++;

                var told = new HashSet<string>();
                foreach (SlotDef slot in theme.Slots)
                {
                    if (slot.Mod != theme.Mod && told.Add(slot.Mod))
                        _log.Warning(slot.Mod, slot.File, DefinitionBuilder.ThemeKind, theme.Id,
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
