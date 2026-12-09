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

                        _log.Error(set.At,
                            "rule " + (i + 1) + ": <Datapads> From=\"" + ContentIds.Shown(drop.From, set.Mod) + "\": "
                            + WhyMissing(drop.From, "datapad set", set.Mod, "From", DefinitionBuilder.DatapadKind) + ". The rule drops no datapads");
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
                        Note(uses, true, structure.Loot, structure.LootFrom, structure);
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
                        SetUse use = Note(uses, false, id, structure.ProcessingFrom, structure);
                        HashSet<string> told;
                        if (!_toldWith.TryGetValue(structure.Key, out told))
                            _toldWith[structure.Key] = told = new HashSet<string>();
                        told.Add(use.At.Mod);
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
                    Note(uses, true, theme.Loot, theme.LootFrom, theme);
                    theme.Loot = null;
                }

                // One error where the name is written: on the item itself, or in the
                // profile or the Defaults it is taken from, however many take it there.
                foreach (SetUse use in uses.Values)
                {
                    bool one = use.Users.Count == 1;
                    string text = (use.Loot ? "Loot" : "Processing") + " names '" + ContentIds.Shown(use.Set, use.At.Mod) + "': "
                        + WhyMissing(use.Set, use.Loot ? "loot rule set" : "processing rule set", use.At.Mod, use.Loot ? "Loot" : "Processing",
                            use.Loot ? DefinitionBuilder.LootKind : DefinitionBuilder.ProcessingKind) + ". ";

                    if (!use.Shared)
                        text += use.Loot
                            ? "It gets no loot from it"
                            : "Without it the piece would keep blocks it is meant to lose, so the structure is not used, and neither is a pool entry for it";
                    else
                        text += Names(use.Users) + (one ? " takes it from here and " : " take it from here and ")
                            + (use.Loot
                                ? (one ? "gets no loot from it" : "get no loot from it")
                                : (one ? "is not used, and neither is a pool entry for it" : "are not used, and neither are the pool entries for them"));

                    _log.Error(use.At, text);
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

                /// <summary>Where the name is written.</summary>
                public Where At;
                public readonly List<string> Users = new List<string>();
            }

            // from: where the user takes the name from, when it doesn't state it itself.
            private static SetUse Note(Dictionary<string, SetUse> uses, bool loot, string set, Where? from, Definition user)
            {
                Where at = from ?? user.At;
                string key = loot + "\n" + set + "\n" + at.Mod + "\n" + at.Kind + "\n" + at.Id;
                SetUse use;
                if (!uses.TryGetValue(key, out use))
                    uses[key] = use = new SetUse { Loot = loot, Set = set, Shared = from != null, At = at };
                use.Users.Add(user.Kind.ToLowerInvariant() + " '" + ContentIds.Shown(user.Key, at.Mod) + "'");
                return use;
            }
        }
    }
}
