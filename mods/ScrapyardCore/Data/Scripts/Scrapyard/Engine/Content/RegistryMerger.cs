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
                AddDefinitions(registry, mod);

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
                registry.Pools[slot.OwnPool.Key] = slot.OwnPool;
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

        // Why there is nothing to extend. key: what the extension names, "ModId/Id".
        private static string NoTarget(ContentRegistry registry, ModContent mod, string kind, string key, string word)
        {
            string owner = ContentIds.ModOf(key);
            string id = ContentIds.IdOf(key);
            ModContent content = registry.Mods.Find(m => m.Id == owner);
            if (content == null)
                return registry.LeftOutIds.Contains(owner) ? "the content of mod '" + owner + "' is not used (see its error)" : "no loaded mod has the id '" + owner + "'";
            if (content.IsRejected(kind, id))
                return (owner == mod.Id ? "this mod's " + word + " '" + id + "'" : "the " + word + " '" + id + "' of mod '" + owner + "'") + " has an error of its own and is not used";

            return (owner == mod.Id ? "this mod has no " + word + " '" + id + "'" : "mod '" + owner + "' has no " + word + " '" + id + "'")
                + ElsewhereHint(registry, mod.Id, key, "Id", kind);
        }

        /// <summary>
        /// For an id that this mod doesn't have: a word on the loaded mod that does, since
        /// leaving out the mod id is the likely mistake. Empty when the key names another
        /// mod, or no other mod has the id.
        /// </summary>
        public static string ElsewhereHint(ContentRegistry registry, string mod, string key, string attribute, params string[] kinds)
        {
            if (ContentIds.ModOf(key) != mod)
                return "";

            string id = ContentIds.IdOf(key);
            foreach (ModContent other in registry.Mods)
            {
                if (other.Id != mod && other.HasWritten(id, kinds))
                    return " (mod '" + other.Id + "' has one of that id; to mean that one, write " + attribute + "=\"" + ContentIds.Key(other.Id, id) + "\")";
            }

            return "";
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
                    foreach (PoolEntry entry in raw.Def.Entries)
                        entry.Extension = true;
                    target.Entries.AddRange(raw.Def.Entries);
                    continue;
                }

                log.Warning(mod.Id, raw.File, DefinitionBuilder.PoolKind, raw.Id,
                    (registry.Structures.ContainsKey(key) ? "'" + raw.Id + "' is a structure, not a pool" : NoTarget(registry, mod, DefinitionBuilder.PoolKind, key, "pool"))
                    + ", so there is nothing to extend. The extension is skipped");
                mod.ExtensionSkipped = true;
            }

            int extension = 0;
            foreach (RawTheme raw in mod.Themes)
            {
                if (!raw.Extend)
                    continue;

                string key = ContentIds.Qualify(raw.Id, mod.Id);
                ThemeDef target;
                if (registry.Themes.TryGetValue(key, out target))
                {
                    // One name per <Theme Mode="Extend">: its slots stand or fall together.
                    extension++;
                    foreach (SlotDef slot in raw.Def.Slots)
                        slot.Extension = mod.Id + "#" + extension;
                    target.Slots.AddRange(raw.Def.Slots);
                    continue;
                }

                log.Warning(mod.Id, raw.File, DefinitionBuilder.ThemeKind, raw.Id,
                    NoTarget(registry, mod, DefinitionBuilder.ThemeKind, key, "theme") + ", so there is nothing to extend. The extension is skipped");
                mod.ExtensionSkipped = true;
            }
        }
    }
}
