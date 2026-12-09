using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Puts the definitions of all mods into one registry. An id belongs to the mod that
    /// defines it first; a later mod can add to a pool or a theme (<c>Mode="Extend"</c>) but
    /// can't replace a definition.
    /// </summary>
    public static class RegistryMerger
    {
        public const string ModKind = "Mod";

        /// <summary>Takes mods whose values are resolved, in load order.</summary>
        public static ContentRegistry Merge(IList<ModContent> modsInLoadOrder, ContentLog log)
        {
            var registry = new ContentRegistry(log);

            foreach (ModContent mod in modsInLoadOrder)
            {
                ModContent first = registry.Mods.Find(m => m.Id == mod.Id);
                if (first != null)
                {
                    SameModId(mod.Id, mod.Mod, first.Mod, log);
                    continue;
                }

                registry.Mods.Add(mod);
                registry.Disabled += mod.RejectedCount;
            }

            // All definitions first, so that an extension finds its target whichever mod
            // is loaded first.
            foreach (ModContent mod in registry.Mods)
                AddDefinitions(registry, mod, log);

            foreach (ModContent mod in registry.Mods)
                AddExtensions(registry, mod, log);

            AddSlotPools(registry);
            return registry;
        }

        /// <summary>The error for the later of two mods with one manifest Id.</summary>
        public static void SameModId(string id, ContentMod mod, ContentMod first, ContentLog log)
        {
            log.Error(id, ContentFileReader.ManifestPath, ModKind, id,
                "the mod '" + mod.Name + "' has the same manifest Id as the mod '" + first.Name + "', which is loaded before it. Its content is not used; give it an Id of its own");
        }

        // A pool made from the entries written in a slot is in the registry exactly when
        // its slot is: not when the slot's owner never got here.
        private static void AddSlotPools(ContentRegistry registry)
        {
            foreach (StructureDef structure in registry.Structures.Values)
            {
                foreach (SlotDef slot in structure.Slots)
                    AddSlotPool(registry, slot);
            }

            foreach (ThemeDef theme in registry.Themes.Values)
            {
                AddSlotPool(registry, theme.Anchor);
                foreach (SlotDef slot in theme.Slots)
                    AddSlotPool(registry, slot);
            }
        }

        private static void AddSlotPool(ContentRegistry registry, SlotDef slot)
        {
            if (slot.OwnPool != null)
                registry.Pools[slot.OwnPool.Id] = slot.OwnPool;
        }

        private static void AddDefinitions(ContentRegistry registry, ModContent mod, ContentLog log)
        {
            foreach (RawStructure raw in mod.Structures)
            {
                StructureDef def = raw.Def;
                PoolDef pool;
                if (registry.Pools.TryGetValue(def.Id, out pool))
                    Taken(registry, mod, def.File, DefinitionBuilder.StructureKind, def.Id, "pool", pool.Mod, pool.File, log);
                else
                    Put(registry, registry.Structures, mod, def.Id, def, def.File, d => d.Mod, d => d.File, DefinitionBuilder.StructureKind, "structure", log);
            }

            foreach (RawPool raw in mod.Pools)
            {
                if (raw.Extend)
                    continue;

                PoolDef def = raw.Def;
                StructureDef structure;
                if (registry.Structures.TryGetValue(def.Id, out structure))
                    Taken(registry, mod, def.File, DefinitionBuilder.PoolKind, def.Id, "structure", structure.Mod, structure.File, log);
                else
                    Put(registry, registry.Pools, mod, def.Id, def, def.File, d => d.Mod, d => d.File, DefinitionBuilder.PoolKind, "pool", log);
            }

            foreach (RawTheme raw in mod.Themes)
            {
                if (raw.Extend)
                    continue;

                ThemeDef def = raw.Def;
                Put(registry, registry.Themes, mod, def.Id, def, def.File, d => d.Mod, d => d.File, DefinitionBuilder.ThemeKind, "theme", log);
            }

            foreach (LootRuleSet set in mod.LootRuleSets)
                Put(registry, registry.LootRuleSets, mod, set.Id, set, set.File, d => d.Mod, d => d.File, DefinitionBuilder.LootKind, "loot rule set", log);
            foreach (DatapadSet set in mod.DatapadSets)
                Put(registry, registry.DatapadSets, mod, set.Id, set, set.File, d => d.Mod, d => d.File, DefinitionBuilder.DatapadKind, "datapad set", log);
            foreach (ProcessingRuleSet set in mod.ProcessingRuleSets)
                Put(registry, registry.ProcessingRuleSets, mod, set.Id, set, set.File, d => d.Mod, d => d.File, DefinitionBuilder.ProcessingKind, "processing rule set", log);
        }

        private static void Put<T>(ContentRegistry registry, Dictionary<string, T> into, ModContent mod, string id, T def, string file,
            Func<T, string> modOf, Func<T, string> fileOf, string kind, string word, ContentLog log) where T : class
        {
            T first;
            if (into.TryGetValue(id, out first))
                Taken(registry, mod, file, kind, id, word, modOf(first), fileOf(first), log);
            else
                into[id] = def;
        }

        // An id belongs to the mod that defines it first: a later mod can add to a pool or
        // a theme (Mode="Extend") but can't put its own definition in its place. Structures
        // and pools share their ids, because a reference is a plain id.
        private static void Taken(ContentRegistry registry, ModContent mod, string file, string kind, string id, string otherWord, string otherMod, string otherFile, ContentLog log)
        {
            bool extendable = kind == DefinitionBuilder.PoolKind || kind == DefinitionBuilder.ThemeKind;
            log.Error(mod.Id, file, kind, id,
                "mod '" + otherMod + "', which is loaded before this one, already has a " + otherWord + " with this id (" + otherFile + "). "
                + "A mod can't replace what another mod defines, so this one is not used; give it an id of its own"
                + (extendable && otherWord != "structure" ? ", or add to the other with Mode=\"Extend\"" : ""));

            // Remembered as this mod's own, so that what this mod wrote for the id doesn't
            // end up referring to the other mod's definition.
            mod.Reject(kind, id);
            registry.Disabled++;
        }

        private static string NoTarget(ContentRegistry registry, string kind, string id, string word)
        {
            foreach (ModContent mod in registry.Mods)
            {
                if (mod.IsRejected(kind, id))
                    return "the " + word + " '" + id + "' of mod '" + mod.Id + "' has an error of its own and is not used";
            }

            return "no mod defines a " + word + " '" + id + "'";
        }

        private static void AddExtensions(ContentRegistry registry, ModContent mod, ContentLog log)
        {
            foreach (RawPool raw in mod.Pools)
            {
                if (!raw.Extend)
                    continue;

                PoolDef target;
                if (registry.Pools.TryGetValue(raw.Id, out target))
                {
                    // The entries keep the extending mod as theirs.
                    foreach (PoolEntry entry in raw.Def.Entries)
                        entry.Extension = true;
                    target.Entries.AddRange(raw.Def.Entries);
                    continue;
                }

                log.Warning(mod.Id, raw.File, DefinitionBuilder.PoolKind, raw.Id,
                    (registry.Structures.ContainsKey(raw.Id) ? "'" + raw.Id + "' is a structure, not a pool" : NoTarget(registry, DefinitionBuilder.PoolKind, raw.Id, "pool"))
                    + ", so there is nothing to extend. The extension is skipped");
                mod.ExtensionSkipped = true;
            }

            int extension = 0;
            foreach (RawTheme raw in mod.Themes)
            {
                if (!raw.Extend)
                    continue;

                ThemeDef target;
                if (registry.Themes.TryGetValue(raw.Id, out target))
                {
                    // One name per <Theme Mode="Extend">: its slots stand or fall together.
                    extension++;
                    foreach (SlotDef slot in raw.Def.Slots)
                        slot.Extension = mod.Id + "#" + extension;
                    target.Slots.AddRange(raw.Def.Slots);
                    continue;
                }

                log.Warning(mod.Id, raw.File, DefinitionBuilder.ThemeKind, raw.Id,
                    NoTarget(registry, DefinitionBuilder.ThemeKind, raw.Id, "theme") + ", so there is nothing to extend. The extension is skipped");
                mod.ExtensionSkipped = true;
            }
        }
    }
}
