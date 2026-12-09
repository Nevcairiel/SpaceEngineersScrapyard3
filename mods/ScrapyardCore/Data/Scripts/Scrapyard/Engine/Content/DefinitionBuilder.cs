using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Turns one mod's XML classes into its definitions and checks what can be wrong in a
    /// definition on its own. A definition with an error is left out and remembered as
    /// rejected; an entry with an error is left out of its pool.
    /// </summary>
    public static partial class DefinitionBuilder
    {
        public const string StructureKind = "Structure";
        public const string PoolKind = "Pool";
        public const string ThemeKind = "Theme";

        public static ModContent Build(ModFiles files, ContentLog log)
        {
            var content = new ModContent { Id = files.Id, Mod = files.Mod };

            foreach (var file in files.Files)
            {
                foreach (StructureXml structure in file.Value.Structures)
                    AddStructure(content, structure, file.Key, null, null, log);
            }

            foreach (var file in files.Files)
            {
                foreach (PoolXml pool in file.Value.Pools)
                    AddPool(content, pool, file.Key, log);
            }

            foreach (var file in files.Files)
            {
                foreach (ThemeXml theme in file.Value.Themes)
                    AddTheme(content, theme, file.Key, log);
            }

            foreach (var file in files.Files)
            {
                foreach (LootRulesXml loot in file.Value.LootRules)
                    AddLootRules(content, loot, file.Key, log);
                foreach (DatapadSetXml datapads in file.Value.DatapadSets)
                    AddDatapadSet(content, datapads, file.Key, log);
                foreach (ProcessingRulesXml processing in file.Value.ProcessingRules)
                    AddProcessingRules(content, processing, file.Key, log);
                foreach (StructureProfileXml profile in file.Value.StructureProfiles)
                    AddStructureProfile(content, profile, file.Key, log);
                foreach (SlotProfileXml profile in file.Value.SlotProfiles)
                    AddSlotProfile(content, profile, file.Key, log);
            }

            if (files.Manifest.Defaults != null)
                ReadDefaults(content, files.Manifest.Defaults, ContentFileReader.ManifestPath, log);

            RejectClashingIds(content, log);
            RejectRepeated(content, content.Themes, ThemeKind, t => t.Id, t => t.File, log);
            RejectRepeated(content, content.LootRuleSets, LootKind, s => s.Id, s => s.File, log);
            RejectRepeated(content, content.DatapadSets, DatapadKind, s => s.Id, s => s.File, log);
            RejectRepeated(content, content.ProcessingRuleSets, ProcessingKind, s => s.Id, s => s.File, log);
            RejectRepeated(content, content.StructureProfiles, StructureProfileKind, p => p.Id, p => p.File, log);
            RejectRepeated(content, content.SlotProfiles, SlotProfileKind, p => p.Id, p => p.File, log);
            return content;
        }

        // Returns the structure's id, also when the structure was rejected; null when it has none.
        private static string AddStructure(ModContent content, StructureXml xml, string file, string poolProfile, string inlineIn, ContentLog log)
        {
            var at = new Where(content.Id, file, StructureKind, xml.Id ?? xml.Prefab);

            if (string.IsNullOrEmpty(xml.Prefab))
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, "a structure needs a Prefab");
                return null;
            }

            if (xml.Id != null)
            {
                if (!ValueParser.Id(xml.Id, "Id", at, log))
                    return null;
            }
            else if (!ValueParser.IsId(xml.Prefab))
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id,
                    "Prefab=\"" + xml.Prefab + "\": this name can't serve as the structure's id (it has '/' or ',' or spaces around it); give the structure an Id");
                return null;
            }

            var def = new StructureDef { Id = at.Id, Mod = content.Id, File = file, Prefab = xml.Prefab };
            bool ok = true;

            if (xml.ForceStatic != null)
                ok &= ValueParser.Bool(xml.ForceStatic, "ForceStatic", at, log, out def.ForceStatic);

            if (xml.Up != null || xml.Forward != null)
            {
                Vector3 up;
                Vector3 forward;
                if (ValueParser.Directions(xml.Up, xml.Forward, at, log, out up, out forward))
                {
                    def.Up = up;
                    def.Forward = forward;
                }
                else
                {
                    ok = false;
                }
            }

            if (xml.Pivot != null)
            {
                Vector3 pivot;
                if (ValueParser.Vector(xml.Pivot, "Pivot", at, log, out pivot))
                    def.Pivot = pivot;
                else
                    ok = false;
            }

            if (xml.Footprint != null)
            {
                def.Footprint = Footprint(xml.Footprint, at, log);
                ok &= def.Footprint != null;
            }

            StructureValues values;
            ok &= StructureValues(xml, at, log, out values);

            if (!ok)
            {
                content.Reject(StructureKind, def.Id);
                return def.Id;
            }

            var structure = new RawStructure { Xml = xml, Id = def.Id, File = file, PoolProfile = poolProfile, InlineIn = inlineIn, Values = values, Def = def };
            for (int i = 0; i < xml.Slots.Count; i++)
                structure.Slots.Add(Slot(content, xml.Slots[i], at, "slot " + (i + 1), GeneratedPoolId(content.Id, def.Id, StructureSlotMark) + (i + 1), false, log));

            content.Structures.Add(structure);
            return def.Id;
        }

        public const string StructureSlotMark = "#slot";
        public const string ThemeSlotMark = "#theme-";

        /// <summary>
        /// The start of the id of a pool made from entries written in a slot. The '/' keeps it
        /// apart from every id an author can write, and the mod id from other mods' pools.
        /// </summary>
        public static string GeneratedPoolId(string mod, string owner, string mark)
        {
            return mod + "/" + owner + mark;
        }

        private static BoxOverride Footprint(FootprintXml xml, Where at, ContentLog log)
        {
            var box = new BoxOverride();
            bool ok = ValueParser.Vector(xml.Min, "Footprint/Min", at, log, out box.Min);
            ok &= ValueParser.Vector(xml.Max, "Footprint/Max", at, log, out box.Max);
            if (!ok)
                return null;

            if (box.Min.X >= box.Max.X || box.Min.Y >= box.Max.Y || box.Min.Z >= box.Max.Z)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, "<Footprint>: every value of <Min> must be below the same value of <Max>");
                return null;
            }

            return box;
        }

        private static void AddPool(ModContent content, PoolXml xml, string file, ContentLog log)
        {
            var at = new Where(content.Id, file, PoolKind, xml.Id);
            if (!ValueParser.Id(xml.Id, "Id", at, log))
                return;

            var def = new PoolDef { Id = xml.Id, Mod = content.Id, File = file };
            bool ok = true;

            bool extend;
            ok &= Mode(xml.Mode, at, log, out extend);

            if (xml.NothingWeight != null)
            {
                if (extend)
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, "NothingWeight can't be set by an extension; it belongs to the pool that is extended");
                    ok = false;
                }
                else
                {
                    ok &= ValueParser.Weight(xml.NothingWeight, "NothingWeight", at, log, out def.NothingWeight);
                }
            }

            // Inline structures are defined even when their pool is rejected: a structure
            // written in a pool is a structure in its own right.
            var seen = new HashSet<string>();
            for (int i = 0; i < xml.Entries.Count; i++)
            {
                PoolEntry entry = Entry(content, xml.Entries[i], "entry " + (i + 1) + ": ", xml.Profile, "pool '" + xml.Id + "'", at, log);
                if (entry == null)
                    continue;

                if (!seen.Add(entry.Ref))
                    log.Warning(at.Mod, at.File, at.Kind, at.Id, "'" + entry.Ref + "' is listed more than once; use Weight to make an entry more likely");
                def.Entries.Add(entry);
            }

            if (!ok)
            {
                content.Reject(PoolKind, def.Id);
                return;
            }

            content.Pools.Add(new RawPool { Xml = xml, Id = def.Id, File = file, Extend = extend, Def = def });
        }

        // Null, after an error, when the entry can't be used.
        // poolProfile and inlineIn describe where the entry is written, for a structure defined in it.
        private static PoolEntry Entry(ModContent content, EntryXml xml, string which, string poolProfile, string inlineIn, Where at, ContentLog log)
        {
            if (xml.Ref != null && xml.Prefab != null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "has both Ref=\"" + xml.Ref + "\" and Prefab=\"" + xml.Prefab + "\"; an entry is one or the other");
                return null;
            }

            if (xml.Ref == null && xml.Prefab == null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs a Ref (a structure or pool) or a Prefab (a structure written here)");
                return null;
            }

            var entry = new PoolEntry { Mod = content.Id, File = at.File };
            if (xml.Weight != null && !ValueParser.Weight(xml.Weight, which + "Weight", at, log, out entry.Weight))
                return null;
            if (!Conditions(xml.Conditions, which, at, log, out entry.Conditions))
                return null;

            if (xml.Ref != null)
            {
                if (!ValueParser.Id(xml.Ref, which + "Ref", at, log))
                    return null;

                string setting = StructureSettingOn(xml);
                if (setting != null)
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id,
                        which + setting + " is a structure setting and has no effect on a reference; set it where '" + xml.Ref + "' is defined");
                    return null;
                }

                entry.Ref = xml.Ref;
                return entry;
            }

            entry.Ref = AddStructure(content, xml, at.File, poolProfile, inlineIn, log);
            return entry.Ref == null ? null : entry;
        }

        // The first structure setting written on an entry, or null.
        private static string StructureSettingOn(EntryXml xml)
        {
            if (xml.Id != null) return "Id";
            if (xml.Profile != null) return "Profile";
            if (xml.ForceStatic != null) return "ForceStatic";
            if (xml.GroundOffset != null) return "GroundOffset";
            if (xml.MaxSlope != null) return "MaxSlope";
            if (xml.MaxHeightVariation != null) return "MaxHeightVariation";
            if (xml.Processing != null) return "Processing";
            if (xml.Loot != null) return "Loot";
            if (xml.Footprint != null) return "<Footprint>";
            if (xml.Up != null) return "<Up>";
            if (xml.Forward != null) return "<Forward>";
            if (xml.Pivot != null) return "<Pivot>";
            if (xml.Slots.Count > 0) return "<Slot>";
            return null;
        }

        // Structure and pool ids share one namespace, and an id may be defined once per mod.
        private static void RejectClashingIds(ModContent content, ContentLog log)
        {
            var structures = new Dictionary<string, List<RawStructure>>();
            foreach (RawStructure structure in content.Structures)
                Group(structures, structure.Id).Add(structure);

            var pools = new Dictionary<string, List<RawPool>>();
            foreach (RawPool pool in content.Pools)
                Group(pools, pool.Id).Add(pool);

            foreach (var group in structures)
            {
                if (group.Value.Count < 2)
                    continue;

                var places = new List<string>();
                bool inline = false;
                foreach (RawStructure structure in group.Value)
                {
                    places.Add(structure.File + (structure.InlineIn != null ? " (in " + structure.InlineIn + ")" : ""));
                    inline |= structure.InlineIn != null;
                }

                log.Error(content.Id, group.Value[0].File, StructureKind, group.Key,
                    "defined " + group.Value.Count + " times in this mod: " + string.Join(", ", places) + ". None of them is used. "
                    + (inline ? "Write a prefab once and refer to it with Ref elsewhere, or give each its own Id." : "Give each its own Id."));
                content.Structures.RemoveAll(s => s.Id == group.Key);
                content.Reject(StructureKind, group.Key);
            }

            foreach (var group in pools)
            {
                if (group.Value.Count < 2)
                    continue;

                var places = new List<string>();
                foreach (RawPool pool in group.Value)
                    places.Add(pool.File);

                log.Error(content.Id, group.Value[0].File, PoolKind, group.Key,
                    "defined " + group.Value.Count + " times in this mod: " + string.Join(", ", places) + ". None of them is used.");
                content.Pools.RemoveAll(p => p.Id == group.Key);
                content.Reject(PoolKind, group.Key);
            }

            foreach (var group in pools)
            {
                List<RawStructure> same;
                if (!structures.TryGetValue(group.Key, out same))
                    continue;

                log.Error(content.Id, group.Value[0].File, PoolKind, group.Key,
                    "a structure has the same id (" + same[0].File + "). References are plain ids, so a pool and a structure can't share one. Neither is used.");
                content.Pools.RemoveAll(p => p.Id == group.Key);
                content.Structures.RemoveAll(s => s.Id == group.Key);
                content.Reject(PoolKind, group.Key);
                content.Reject(StructureKind, group.Key);
            }
        }

        private static List<T> Group<T>(Dictionary<string, List<T>> groups, string key)
        {
            List<T> group;
            if (!groups.TryGetValue(key, out group))
            {
                group = new List<T>();
                groups[key] = group;
            }
            return group;
        }
    }
}
