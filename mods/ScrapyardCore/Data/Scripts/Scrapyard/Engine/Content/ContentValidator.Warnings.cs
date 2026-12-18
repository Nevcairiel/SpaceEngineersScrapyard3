using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    // What is worth a warning: content nothing refers to, and conditions that can never hold. Nothing here changes the registry.
    public static partial class ContentValidator
    {
        private sealed partial class Validation
        {
            // Found on the content as written, before anything is taken out, and said at
            // the end, and only to a mod without errors: what a mod got wrong may well be
            // what named the thing, and "nothing refers to this" would then send the author
            // the wrong way. The warnings come once the errors are gone.
            public void EmitUnreferenced()
            {
                HashSet<string> unsure = ModsWithErrors();
                foreach (ModContent mod in _registry.Mods)
                {
                    if (mod.ExtensionSkipped)
                        unsure.Add(mod.Id);
                }

                foreach (var warning in _unreferenced)
                {
                    if (!unsure.Contains(warning.Key.Mod))
                        _log.Warning(warning.Key, warning.Value);
                }
            }

            private HashSet<string> ModsWithErrors()
            {
                var mods = new HashSet<string>();
                foreach (ContentMessage message in _log.Messages)
                {
                    if (message.Severity == ContentSeverity.Error)
                        mods.Add(message.Mod);
                }

                return mods;
            }

            // The loot rule sets named on the content as written: by structures, themes,
            // structure profiles (also unused ones) and mods' defaults, qualified.
            private readonly HashSet<string> _namedLoot = new HashSet<string>();

            private void Later(Where at, string text)
            {
                _unreferenced.Add(new KeyValuePair<Where, string>(at, text));
            }

            public void WarnUnreferenced()
            {
                var pieces = new HashSet<string>();
                HashSet<string> loot = _namedLoot;
                var datapads = new HashSet<string>();

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries)
                        pieces.Add(entry.Ref);
                }

                foreach (SlotDef slot in _registry.Slots())
                    pieces.Add(slot.Ref);

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    if (structure.Loot != null)
                        loot.Add(structure.Loot);
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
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
                            Later(new Where(mod.Id, profile.File, Kinds.StructureProfile, profile.Id), "nothing names this profile");
                    }

                    foreach (Profile<SlotValues> profile in mod.SlotProfiles)
                    {
                        if (!profile.Used)
                            Later(new Where(mod.Id, profile.File, Kinds.SlotProfile, profile.Id), "nothing names this profile");
                    }
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    if (!pieces.Contains(structure.Key))
                        Later(structure.At, "no pool, slot or anchor refers to this structure, so it never appears");
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    if (!pieces.Contains(pool.Key))
                        Later(pool.At, "no pool, slot or anchor refers to this pool, so it is never used");
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    if (!loot.Contains(set.Key))
                        Later(set.At, "no structure, profile, theme or mod default names this loot rule set");
                }

                foreach (DatapadSet set in _registry.DatapadSets.Values)
                {
                    if (!datapads.Contains(set.Key))
                        Later(set.At, "no loot rule takes datapads from this set");
                }
            }

            public void WarnConditionsThatNeverHold()
            {
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    string planet = OnlyBlockedPlanets(theme.Conditions);
                    if (planet != null)
                        _log.Warning(theme.At, "every planet it allows is also blocked (" + planet + "), so the theme never appears");

                    WarnSlot(theme.Anchor, theme, true);
                    foreach (SlotDef slot in theme.Slots)
                        WarnSlot(slot, theme);
                }

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        WarnSlot(slot, structure);
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        string planet = OnlyBlockedPlanets(entry.Conditions);
                        if (planet != null)
                            _log.Warning(EntryAt(pool, entry), EntryName(pool, entry) + ": every planet it allows is also blocked (" + planet + "), so it is never picked");
                    }
                }
            }

            private void WarnSlot(SlotDef slot, Definition owner, bool anchor = false)
            {
                string id = ContentIds.Shown(owner.Key, slot.Mod);
                string planet = OnlyBlockedPlanets(slot.Conditions);
                if (planet != null)
                    _log.Warning(slot.Mod, slot.File, owner.Kind, id, SlotName(slot, anchor) + ": every planet it allows is also blocked (" + planet + "), " + NeverUsed(anchor));
            }

            // A slot that can never be used costs the cluster that slot; an anchor costs the theme.
            private static string SlotName(SlotDef slot, bool anchor)
            {
                return (anchor ? "the anchor, " : "the slot for ") + SlotTarget(slot);
            }

            private static string NeverUsed(bool anchor)
            {
                return anchor ? "so the theme never appears" : "so it is never used";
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

            private void WarnAtOdds(ThemeDef theme, SlotDef slot, bool anchor)
            {
                if (!CanHoldTogether(theme.Conditions, slot.Conditions) && OnlyBlockedPlanets(slot.Conditions) == null)
                    _log.Warning(slot.Mod, slot.File, Kinds.Theme, ContentIds.Shown(theme.Key, slot.Mod),
                        SlotName(slot, anchor) + ": its conditions can't hold together with the theme's, " + NeverUsed(anchor));
            }

            // What is written so that it can never do anything: a 0 where a weight, a count or
            // a chance is expected, datapads from a set without entries or with weights of 0
            // only, a loot rule set without rules, a slot or an anchor of a theme whose conditions
            // rule out the theme's. Looked at in what is left at the end, so that nothing is said
            // about what an error has taken out.
            public void WarnWhatNeverDoesAnything()
            {
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Weight <= 0)
                        _log.Warning(theme.At, "its Weight is 0, so the theme never appears");

                    WarnAtOdds(theme, theme.Anchor, true);
                    foreach (SlotDef slot in theme.Slots)
                        WarnAtOdds(theme, slot, false);
                }

                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight <= 0)
                            _log.Warning(EntryAt(pool, entry), EntryName(pool, entry) + ": its Weight is 0, so it is never picked");
                    }
                }

                // Only entries that were kept: one left out for an error has that error.
                foreach (DatapadSet set in _registry.DatapadSets.Values)
                {
                    foreach (DatapadEntry entry in set.Entries)
                    {
                        if (entry.Weight <= 0)
                            _log.Warning(set.At, "datapad " + entry.Number + " '" + entry.Title + "': its Weight is 0, so it is never picked");
                    }
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    foreach (LootRule rule in set.Rules)
                    {
                        string which = "rule " + rule.Number + ": ";
                        if (rule.Count != null && rule.Count.Value.Max < 1)
                            _log.Warning(set.At, which + "its Count is 0, so it fills nothing");
                        if (rule.Fraction != null && rule.Fraction.Value <= 0)
                            _log.Warning(set.At, which + "its Fraction is 0, so it fills nothing");

                        DatapadDrop drop = rule.Datapads;
                        DatapadSet from;
                        if (drop == null)
                            continue;
                        if (drop.Count.Max < 1)
                            _log.Warning(set.At, which + "<Datapads>: its Count is 0, so the rule drops no datapads");
                        if (drop.Chance <= 0)
                            _log.Warning(set.At, which + "<Datapads>: its Chance is 0, so the rule drops no datapads");
                        if (!_registry.DatapadSets.TryGetValue(drop.From, out from))
                            continue;
                        string fromText = which + "<Datapads> From=\"" + ContentIds.Shown(drop.From, set.Mod) + "\": ";
                        if (from.Entries.Count == 0)
                            _log.Warning(set.At, fromText + "the datapad set has no entries, so the rule drops no datapads");
                        else if (!from.Entries.Exists(entry => entry.Weight > 0))
                            _log.Warning(set.At, fromText + "every entry of the datapad set has a Weight of 0, so the rule drops no datapads");
                    }
                }

                // A set something names that has no rule, as written or once errors took its
                // rules out. A set nothing names has its own warning. Said also to a mod with
                // errors: the set is left with nothing whatever named it.
                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    if (set.Rules.Count == 0 && _namedLoot.Contains(set.Key))
                        _log.Warning(set.At, "the set has no rule that can be used, so it fills nothing");
                }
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
                    _log.Warning(EntryAt(pools[entry], entry), EntryName(pools[entry], entry) + ": its conditions can't hold together with those of any theme that uses "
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
        }
    }
}
