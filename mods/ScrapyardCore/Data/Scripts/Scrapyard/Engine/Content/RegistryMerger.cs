using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Puts the definitions of all mods into one registry, each under its key ("ModId/Id").
    /// Ids are local to a mod, so mods can't clash; a mod can add to a pool or a theme,
    /// its own or another mod's, with <c>Mode="Extend"</c>.
    /// </summary>
    public static class RegistryMerger
    {
        /// <summary>
        /// Takes mods whose values are resolved, in load order, each with a manifest id of
        /// its own. known: every mod with a manifest id, with null for one that is left out.
        /// </summary>
        public static ContentRegistry Merge(IList<ModContent> modsInLoadOrder, ContentLog log, IDictionary<string, ModContent> known = null)
        {
            var registry = new ContentRegistry(log);

            registry.Mods.AddRange(modsInLoadOrder);
            if (known != null)
            {
                foreach (var mod in known)
                    registry.Known[mod.Key] = mod.Value;
            }
            foreach (ModContent mod in modsInLoadOrder)
                registry.Known[mod.Id] = mod;

            // All definitions first, so that an extension finds its target whichever mod
            // is loaded first.
            foreach (ModContent mod in registry.Mods)
                AddDefinitions(registry, mod);

            foreach (ModContent mod in registry.Mods)
                AddExtensions(registry, mod, log);

            AddSlotPools(registry);
            return registry;
        }

        // A pool made from the entries written in a slot is in the registry exactly when
        // its slot is: not when the slot's owner never got here.
        private static void AddSlotPools(ContentRegistry registry)
        {
            foreach (SlotDef slot in registry.Slots())
            {
                if (slot.OwnPool != null)
                    registry.Pools[slot.OwnPool.Key] = slot.OwnPool;
            }
        }

        // Ids are local to a mod, so two mods never meet here: everything goes in by its key.
        private static void AddDefinitions(ContentRegistry registry, ModContent mod)
        {
            foreach (RawStructure raw in mod.Structures)
                registry.Structures[raw.Def.Key] = raw.Def;

            foreach (RawPool raw in mod.Pools)
            {
                if (!raw.Extend)
                    registry.Pools[raw.Def.Key] = raw.Def;
            }

            foreach (RawTheme raw in mod.Themes)
            {
                if (!raw.Extend)
                    registry.Themes[raw.Def.Key] = raw.Def;
            }

            foreach (LootRuleSet set in mod.LootRuleSets)
                registry.LootRuleSets[set.Key] = set;
            foreach (DatapadSet set in mod.DatapadSets)
                registry.DatapadSets[set.Key] = set;
            foreach (ProcessingRuleSet set in mod.ProcessingRuleSets)
                registry.ProcessingRuleSets[set.Key] = set;
        }

        // What a mod adds to a pool or theme it wrote itself is part of that definition: when
        // the definition is not used, its own error has said so, and nothing is skipped.
        private static bool AddsToItsOwn(ModContent mod, string key, string kind)
        {
            return ContentIds.ModOf(key) == mod.Id && mod.HasWritten(kind, ContentIds.IdOf(key));
        }

        private static void AddExtensions(ContentRegistry registry, ModContent mod, ContentLog log)
        {
            foreach (RawPool raw in mod.Pools)
            {
                if (!raw.Extend)
                    continue;

                string key = ContentIds.Qualify(raw.Id, mod.Id);
                PoolDef target;
                if (registry.Pools.TryGetValue(key, out target))
                {
                    // The entries keep the extending mod as theirs.
                    target.Entries.AddRange(raw.Def.Entries);
                    raw.Def.ExtensionMerged = true;
                    // Its own extension counts as written in the pool.
                    if (target.Mod == mod.Id)
                        target.LostEntries |= raw.Def.LostEntries;
                    else
                        target.ExtendedFrom.Add(new Where(mod.Id, raw.File, Kinds.Pool, raw.Id));
                    continue;
                }

                if (AddsToItsOwn(mod, key, Kinds.Pool))
                    continue;

                log.Warning(mod.Id, raw.File, Kinds.Pool, raw.Id,
                    (registry.Structures.ContainsKey(key) ? "'" + raw.Id + "' is a structure, not a pool" : registry.WhyMissing(key, "pool", mod.Id, "Id", Kinds.Pool))
                    + ", so there is nothing to extend. The extension is skipped");
                mod.SkipExtension();
                if (Missing.Mod(key, registry.Known) != null)
                    registry.SkippedForAMod.Add(raw.Def);
            }

            foreach (RawTheme raw in mod.Themes)
            {
                if (!raw.Extend)
                    continue;

                string key = ContentIds.Qualify(raw.Id, mod.Id);
                ThemeDef target;
                if (registry.Themes.TryGetValue(key, out target))
                {
                    target.Slots.AddRange(raw.Def.Slots);
                    raw.Def.ExtensionMerged = true;
                    if (target.Mod != mod.Id)
                        target.ExtendedFrom.Add(new Where(mod.Id, raw.File, Kinds.Theme, raw.Id));
                    continue;
                }

                if (AddsToItsOwn(mod, key, Kinds.Theme))
                    continue;

                log.Warning(mod.Id, raw.File, Kinds.Theme, raw.Id,
                    registry.WhyMissing(key, "theme", mod.Id, "Id", Kinds.Theme) + ", so there is nothing to extend. The extension is skipped");
                mod.SkipExtension();
                if (Missing.Mod(key, registry.Known) != null)
                    registry.SkippedForAMod.Add(raw.Def);
            }
        }
    }
}
