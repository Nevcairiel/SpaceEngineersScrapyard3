using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Puts the definitions of all mods into one registry. A later mod replaces an earlier
    /// mod's definition of the same kind and id; extensions add to whatever ended up there.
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

            // Replacements first, so that an extension adds to the definition that ended up
            // in the registry, whichever mod it came from.
            foreach (ModContent mod in registry.Mods)
                AddDefinitions(registry, mod, log);

            foreach (ModContent mod in registry.Mods)
                NoteRejectedReplacements(registry, mod, log);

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
        // its slot is: not when the slot's owner was replaced or never got here.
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

        // A mod meant to replace a definition, but its own has an error: the author should
        // know that the other mod's is what the game will use.
        private static void NoteRejectedReplacements(ContentRegistry registry, ModContent mod, ContentLog log)
        {
            NoteRejected(registry.Structures, d => d.Mod, mod, DefinitionBuilder.StructureKind, "structure", log);
            NoteRejected(registry.Pools, d => d.Mod, mod, DefinitionBuilder.PoolKind, "pool", log);
            NoteRejected(registry.Themes, d => d.Mod, mod, DefinitionBuilder.ThemeKind, "theme", log);
            NoteRejected(registry.LootRuleSets, d => d.Mod, mod, DefinitionBuilder.LootKind, "loot rule set", log);
            NoteRejected(registry.DatapadSets, d => d.Mod, mod, DefinitionBuilder.DatapadKind, "datapad set", log);
            NoteRejected(registry.ProcessingRuleSets, d => d.Mod, mod, DefinitionBuilder.ProcessingKind, "processing rule set", log);
        }

        private static void NoteRejected<T>(Dictionary<string, T> defs, Func<T, string> modOf, ModContent mod, string kind, string word, ContentLog log)
        {
            foreach (string id in mod.RejectedIds(kind))
            {
                T other;
                if (defs.TryGetValue(id, out other) && modOf(other) != mod.Id)
                    log.Warning(mod.Id, null, kind, id,
                        "this mod's " + word + " has an error and is not used, so the " + word + " of mod '" + modOf(other) + "' with the same id stays in use");
            }
        }

        private static void AddDefinitions(ContentRegistry registry, ModContent mod, ContentLog log)
        {
            foreach (RawStructure raw in mod.Structures)
            {
                StructureDef def = raw.Def;
                PoolDef pool;
                if (registry.Pools.TryGetValue(def.Id, out pool))
                {
                    SameIdAsOtherKind(registry, def.Mod, def.File, DefinitionBuilder.StructureKind, def.Id, "pool", pool.Mod, pool.File, log);
                    continue;
                }

                Put(registry.Structures, def.Id, def, def.Mod, def.File, d => d.Mod, d => d.File, DefinitionBuilder.StructureKind, "structure", log);
            }

            foreach (RawPool raw in mod.Pools)
            {
                if (raw.Extend)
                    continue;

                PoolDef def = raw.Def;
                StructureDef structure;
                if (registry.Structures.TryGetValue(def.Id, out structure))
                {
                    SameIdAsOtherKind(registry, def.Mod, def.File, DefinitionBuilder.PoolKind, def.Id, "structure", structure.Mod, structure.File, log);
                    continue;
                }

                Put(registry.Pools, def.Id, def, def.Mod, def.File, d => d.Mod, d => d.File, DefinitionBuilder.PoolKind, "pool", log);
            }

            foreach (RawTheme raw in mod.Themes)
            {
                if (raw.Extend)
                    continue;

                ThemeDef def = raw.Def;
                Put(registry.Themes, def.Id, def, def.Mod, def.File, d => d.Mod, d => d.File, DefinitionBuilder.ThemeKind, "theme", log);
            }

            foreach (LootRuleSet set in mod.LootRuleSets)
                Put(registry.LootRuleSets, set.Id, set, set.Mod, set.File, d => d.Mod, d => d.File, DefinitionBuilder.LootKind, "loot rule set", log);
            foreach (DatapadSet set in mod.DatapadSets)
                Put(registry.DatapadSets, set.Id, set, set.Mod, set.File, d => d.Mod, d => d.File, DefinitionBuilder.DatapadKind, "datapad set", log);
            foreach (ProcessingRuleSet set in mod.ProcessingRuleSets)
                Put(registry.ProcessingRuleSets, set.Id, set, set.Mod, set.File, d => d.Mod, d => d.File, DefinitionBuilder.ProcessingKind, "processing rule set", log);
        }

        // Returns the definition that was replaced, or null.
        private static T Put<T>(Dictionary<string, T> into, string id, T def, string mod, string file, Func<T, string> modOf, Func<T, string> fileOf,
            string kind, string word, ContentLog log) where T : class
        {
            T old;
            if (into.TryGetValue(id, out old))
                log.Warning(mod, file, kind, id, "replaces the " + word + " of the same id from mod '" + modOf(old) + "' (" + fileOf(old) + ")");

            into[id] = def;
            return old;
        }

        // References are plain ids, so a structure and a pool can't share one. The earlier mod's stays.
        private static void SameIdAsOtherKind(ContentRegistry registry, string mod, string file, string kind, string id,
            string otherWord, string otherMod, string otherFile, ContentLog log)
        {
            log.Error(mod, file, kind, id,
                "mod '" + otherMod + "' has a " + otherWord + " of the same id (" + otherFile + "). A pool and a structure can't share an id, and a mod can only replace a definition of the same kind. This one is not used");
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
