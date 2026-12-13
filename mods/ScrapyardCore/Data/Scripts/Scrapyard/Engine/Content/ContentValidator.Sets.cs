using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    // Loot rule sets, datapad sets and processing rule sets that are named but not there.
    public static partial class ContentValidator
    {
        private sealed partial class Validation
        {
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

                        string from = "rule " + set.Rules[i].Number + ": <Datapads> From=\"" + ContentIds.Shown(drop.From, set.Mod) + "\"";
                        string needed = Missing.Mod(drop.From, _registry.Known);
                        if (needed != null)
                            Need(set.Mod, needed, set.At, from, drop.From);
                        else
                            _log.Error(set.At, from + ": " + _registry.WhyMissing(drop.From, "datapad set", set.Mod, "From", Kinds.DatapadSet) + ". The rule drops no datapads");
                        set.Rules[i].Datapads = null;
                    }
                }
            }

            // A structure that names a missing processing rule set is taken out; missing loot
            // only costs the loot. One message per place a name is written, however many
            // take it from there: a wrong mod default would otherwise repeat for every item.
            public void CheckLootAndProcessing()
            {
                var uses = new Dictionary<string, SetUse>();
                var gone = new List<KeyValuePair<StructureDef, SetUse>>();

                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    // Without its loot a piece is still what the author built, so it stays
                    // and only has none. The set may be another mod's that isn't loaded.
                    if (!string.IsNullOrEmpty(structure.Loot) && !_registry.LootRuleSets.ContainsKey(structure.Loot))
                    {
                        Note(uses, true, structure.Loot, structure.LootFrom, structure);
                        structure.Loot = "";
                    }

                    // A wrong name in the Defaults is reported where it is written (below).
                    if (structure.DefaultLoot != null && !_registry.LootRuleSets.ContainsKey(structure.DefaultLoot))
                        structure.DefaultLoot = null;

                    // Without its processing a piece would spawn with blocks or items the
                    // author meant to take out, so it is not used.
                    SetUse reason = null;
                    foreach (string id in structure.Processing)
                    {
                        if (_registry.ProcessingRuleSets.ContainsKey(id))
                            continue;

                        // A set that is wrong counts before one that only lacks its mod, whatever the order they are written in.
                        SetUse use = Note(uses, false, id, structure.ProcessingFrom, structure);
                        if (reason == null || Missing.Mod(reason.Set, _registry.Known) != null)
                            reason = use;
                    }

                    if (reason != null)
                        gone.Add(new KeyValuePair<StructureDef, SetUse>(structure, reason));
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Loot == null || _registry.LootRuleSets.ContainsKey(theme.Loot))
                        continue;
                    Note(uses, true, theme.Loot, theme.LootFrom, theme);
                    theme.Loot = null;
                }

                // A name in a profile or the Defaults is checked where it is written, also
                // when nothing takes it from there: the author of a profile that other mods
                // are meant to name finds the mistake without one of them loaded.
                foreach (ModContent mod in _registry.Mods)
                {
                    NoteWritten(uses, mod.Defaults.Structure, ValueResolver.DefaultsOf(mod.Id));
                    foreach (Profile<StructureValues> profile in mod.StructureProfiles)
                        NoteWritten(uses, profile.Values, new Where(mod.Id, profile.File, Kinds.StructureProfile, profile.Id));
                }

                // One error where the name is written: on the item itself, or in the
                // profile or the Defaults it is taken from, however many take it there.
                foreach (SetUse use in uses.Values)
                {
                    string name = (use.Loot ? "Loot" : "Processing") + " names '" + ContentIds.Shown(use.Set, use.At.Mod) + "'";
                    string needed = Missing.Mod(use.Set, _registry.Known);
                    if (needed != null)
                    {
                        Need(use.At.Mod, needed, use.At, name, use.Set);
                        continue;
                    }

                    bool one = use.Users.Count == 1;
                    string text = name + ": "
                        + _registry.WhyMissing(use.Set, use.Loot ? "loot rule set" : "processing rule set", use.At.Mod, use.Loot ? "Loot" : "Processing",
                            use.Loot ? Kinds.LootRules : Kinds.ProcessingRules) + ". ";

                    if (!use.Shared)
                        text += use.Loot
                            ? "It gets no loot from it"
                            : "Without it the piece would keep blocks or items it is meant to lose, so the structure is not used, and neither is a pool entry for it";
                    else if (use.Users.Count == 0)
                        text += use.Loot ? "What takes it from here gets no loot from it" : "A structure that takes it from here is not used";
                    else
                        text += Names(use.Users) + (one ? " takes it from here and " : " take it from here and ")
                            + (use.Loot
                                ? (one ? "gets no loot from it" : "get no loot from it")
                                : (one ? "is not used, and neither is a pool entry for it" : "are not used, and neither are the pool entries for them"));

                    _log.Error(use.At, text);
                }

                foreach (var pair in gone)
                {
                    StructureDef structure = pair.Key;
                    SetUse use = pair.Value;
                    RemoveStructure(structure);

                    // The error above has said that the pool entries go too: not one more
                    // for each entry, at the mod that has that error.
                    string needed = Missing.Mod(use.Set, _registry.Known);
                    if (needed == null)
                        _told.Add(structure.Key + "\n" + use.At.Mod);

                    if (use.At.Mod != structure.Mod)
                    {
                        // The name is in another mod's profile, where the error is. This
                        // mod loses the structure, and its author has to hear of it here.
                        _log.Error(structure.At, "is not used: the profile '" + ContentIds.Key(use.At.Mod, use.At.Id) + "' it takes its Processing from names '"
                            + ContentIds.Shown(use.Set, structure.Mod) + "', which can't be used (see the error at mod '" + use.At.Mod + "'). A pool entry for it is not used either");
                        _told.Add(structure.Key + "\n" + structure.Mod);
                    }
                    else if (needed != null)
                    {
                        _goneFor[structure.Key] = needed;
                    }
                }
            }

            private void NoteWritten(Dictionary<string, SetUse> uses, StructureValues values, Where at)
            {
                if (!string.IsNullOrEmpty(values.Loot) && !_registry.LootRuleSets.ContainsKey(ContentIds.Qualify(values.Loot, at.Mod)))
                    Note(uses, true, ContentIds.Qualify(values.Loot, at.Mod), at, null);

                if (values.Processing == null)
                    return;
                foreach (string id in values.Processing)
                {
                    if (!_registry.ProcessingRuleSets.ContainsKey(ContentIds.Qualify(id, at.Mod)))
                        Note(uses, false, ContentIds.Qualify(id, at.Mod), at, null);
                }
            }

            // One place a missing set is named, with what takes the name from there.
            private sealed class SetUse
            {
                public bool Loot;
                public string Set;

                /// <summary>Whether the name is in a profile or the Defaults, not on the item itself.</summary>
                public bool Shared;

                /// <summary>Where the name is written.</summary>
                public Where At;
                public readonly List<string> Users = new List<string>();
            }

            // from: where the user takes the name from, when it doesn't state it itself.
            // user: null to note only that the name is written there.
            private static SetUse Note(Dictionary<string, SetUse> uses, bool loot, string set, Where? from, Definition user)
            {
                Where at = from ?? user.At;
                string key = loot + "\n" + set + "\n" + at.Mod + "\n" + at.Kind + "\n" + at.Id;
                SetUse use;
                if (!uses.TryGetValue(key, out use))
                    uses[key] = use = new SetUse { Loot = loot, Set = set, Shared = from != null, At = at };
                if (user != null)
                    use.Users.Add(user.Kind.ToLowerInvariant() + " '" + ContentIds.Shown(user.Key, at.Mod) + "'");
                return use;
            }
        }
    }
}
