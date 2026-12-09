using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Turns one mod's XML classes into its definitions and checks what can be wrong in a
    /// definition on its own. A definition with an error is left out and remembered as
    /// rejected; an entry or slot with an error is left out of its owner. A name the schema
    /// doesn't have counts as such an error of whatever it is written in.
    /// </summary>
    public static partial class DefinitionBuilder
    {
        public const string StructureKind = "Structure";
        public const string PoolKind = "Pool";
        public const string ThemeKind = "Theme";

        /// <summary>
        /// Null, after an error, when the mod's Defaults are wrong: they reach nearly
        /// everything in the mod, so none of its content is used.
        /// </summary>
        public static ModContent Build(ModFiles files, ContentLog log)
        {
            var content = new ModContent { Id = files.Id, Mod = files.Mod, Source = files };

            // The place of an element in its list is its place in the file (see UnknownNameScan).
            foreach (var file in files.Files)
            {
                for (int i = 0; i < file.Value.Structures.Count; i++)
                    AddStructure(content, file.Value.Structures[i], file.Key, null, null, "Structure[" + i + "]", log);
            }

            foreach (var file in files.Files)
            {
                for (int i = 0; i < file.Value.Pools.Count; i++)
                    AddPool(content, file.Value.Pools[i], file.Key, "Pool[" + i + "]", log);
            }

            foreach (var file in files.Files)
            {
                for (int i = 0; i < file.Value.Themes.Count; i++)
                    AddTheme(content, file.Value.Themes[i], file.Key, "Theme[" + i + "]", log);
            }

            foreach (var file in files.Files)
            {
                for (int i = 0; i < file.Value.LootRules.Count; i++)
                    AddLootRules(content, file.Value.LootRules[i], file.Key, "LootRules[" + i + "]", log);
                for (int i = 0; i < file.Value.DatapadSets.Count; i++)
                    AddDatapadSet(content, file.Value.DatapadSets[i], file.Key, "DatapadSet[" + i + "]", log);
                for (int i = 0; i < file.Value.ProcessingRules.Count; i++)
                    AddProcessingRules(content, file.Value.ProcessingRules[i], file.Key, "ProcessingRules[" + i + "]", log);
                for (int i = 0; i < file.Value.StructureProfiles.Count; i++)
                    AddStructureProfile(content, file.Value.StructureProfiles[i], file.Key, "StructureProfile[" + i + "]", log);
                for (int i = 0; i < file.Value.SlotProfiles.Count; i++)
                    AddSlotProfile(content, file.Value.SlotProfiles[i], file.Key, "SlotProfile[" + i + "]", log);
            }

            // Something directly in the manifest that isn't read may well be the mod's
            // defaults under a wrong name, and without them the mod is not what was written.
            HashSet<string> inManifest;
            if (files.Manifest.Defaults == null && files.UnknownNames.TryGetValue(ContentFileReader.ManifestPath, out inManifest) && inManifest.Contains(UnknownNameScan.InRoot))
            {
                log.Error(content.Id, ContentFileReader.ManifestPath, DefaultsKind, null,
                    "an element of the manifest is not read (see above) and the mod has no <Defaults>, which that element may have been. They would apply to nearly everything in the mod, so none of this mod's content is used");
                return null;
            }

            if (files.Manifest.Defaults != null && !ReadDefaults(content, files.Manifest.Defaults, ContentFileReader.ManifestPath, log))
            {
                log.Error(content.Id, ContentFileReader.ManifestPath, DefaultsKind, null,
                    "the mod's <Defaults> have an error (see above). They apply to nearly everything in the mod, so none of this mod's content is used");
                return null;
            }

            RejectRepeatedIds(content, log);
            return content;
        }

        // Returns the structure's id, also when the structure was rejected; null when it has none.
        // path: where the element is in its file, for names the schema doesn't have.
        private static string AddStructure(ModContent content, StructureXml xml, string file, string poolProfile, string inlineIn, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, StructureKind, xml.Id ?? (string.IsNullOrEmpty(xml.Prefab) ? null : xml.Prefab));

            // With an Id of its own the structure is still known by it: it can clash with
            // another of that id, and what is written in its slots is read.
            bool noPrefab = string.IsNullOrEmpty(xml.Prefab);
            if (noPrefab)
            {
                // A mistyped Prefab is reported as the unknown name it is.
                if (xml.Prefab != null || !MistypedAt(content, file, path))
                    log.Error(at.Mod, at.File, at.Kind, at.Id, (at.Id == null ? Place(path) + ": " : "") + "a structure needs a Prefab");
                if (xml.Id == null)
                {
                    content.RejectedWithoutId++;
                    DefineStructuresIn(content, xml.Slots, file, path, log);
                    return null;
                }
            }

            if (xml.Id != null)
            {
                if (!HasId(content, xml.Id, at, path, log))
                {
                    content.RejectedWithoutId++;
                    DefineStructuresIn(content, xml.Slots, file, path, log);
                    return null;
                }
            }
            else if (!ValueParser.IsId(xml.Prefab))
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id,
                    "Prefab=\"" + xml.Prefab + "\": this name can't serve as the structure's id (it has '/' or ',' or spaces around it); give the structure an Id");
                content.RejectedWithoutId++;
                DefineStructuresIn(content, xml.Slots, file, path, log);
                return null;
            }

            content.Wrote(StructureKind, at.Id, file, inlineIn);
            var def = new StructureDef { Id = at.Id, Mod = content.Id, File = file, Prefab = xml.Prefab };
            // The conditions of an entry are the entry's, not the structure's written in it.
            bool ok = !noPrefab & (inlineIn != null ? !HasUnknownName(content, file, path, "Slot", "Conditions") : !HasUnknownName(content, file, path, "Slot"));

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

            // Read also when the structure is rejected: a structure written in one of its
            // slots is a structure in its own right.
            var structure = new RawStructure { Xml = xml, Id = def.Id, File = file, PoolProfile = poolProfile, InlineIn = inlineIn, Values = values, Def = def };
            for (int i = 0; i < xml.Slots.Count; i++)
                structure.Slots.Add(Slot(content, xml.Slots[i], at, "slot " + (i + 1), GeneratedPoolId(def.Id, StructureSlotMark) + (i + 1), false,
                    path + "/Slot[" + i + "]", log));

            if (!ok)
            {
                content.Reject(StructureKind, def.Id);
                return def.Id;
            }

            content.Structures.Add(structure);
            return def.Id;
        }

        public const string StructureSlotMark = "#slot";
        public const string ThemeSlotMark = "#theme-";

        /// <summary>
        /// The start of the id of a pool made from entries written in a slot. The separator
        /// keeps it apart from every id an author can write (see <see cref="ContentIds.IsGenerated"/>).
        /// </summary>
        public static string GeneratedPoolId(string owner, string mark)
        {
            return owner + ContentIds.Separator + mark;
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

        private static void AddPool(ModContent content, PoolXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, PoolKind, xml.Id);
            bool extend;
            bool modeRead = Mode(xml.Mode, at, log, out extend);
            if (!HasId(content, xml.Id, at, path, log, extend))
            {
                content.RejectedWithoutId++;
                DefineStructuresIn(content, xml.Entries, xml.Profile, "a pool without an id", file, path, log);
                return;
            }

            var def = new PoolDef { Id = xml.Id, Mod = content.Id, File = file, HadEntries = xml.Entries.Count > 0 };
            bool ok = !HasUnknownName(content, file, path, "Entry");

            ok &= modeRead;
            if (!extend)
                content.Wrote(PoolKind, xml.Id, file);

            if (xml.NothingWeight != null)
            {
                if (extend)
                {
                    if (modeRead)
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
                PoolEntry entry = Entry(content, xml.Entries[i], "entry " + (i + 1) + ": ", xml.Profile, "pool '" + xml.Id + "'", at, path + "/Entry[" + i + "]", log);
                if (entry == null)
                    continue;

                if (!seen.Add(entry.Ref))
                    log.Warning(at.Mod, at.File, at.Kind, at.Id, "'" + entry.Ref + "' is listed more than once; use Weight to make an entry more likely");
                def.Entries.Add(entry);
            }

            if (!ok)
            {
                // A wrong extension is not a wrong pool: the pool it adds to may be fine.
                if (extend)
                    content.RejectedExtensions++;
                content.Reject(extend ? PoolKind + ExtensionMark : PoolKind, def.Id);
                return;
            }

            content.Pools.Add(new RawPool { Xml = xml, Id = def.Id, File = file, Extend = extend, Def = def });
        }

        // Null, after an error, when the entry can't be used.
        // poolProfile and inlineIn describe where the entry is written, for a structure defined in it.
        private static PoolEntry Entry(ModContent content, EntryXml xml, string which, string poolProfile, string inlineIn, Where at, string path, ContentLog log)
        {
            if (xml.Ref != null && xml.Prefab != null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "has both Ref=\"" + xml.Ref + "\" and Prefab=\"" + xml.Prefab + "\"; an entry is one or the other");
                return null;
            }

            if (xml.Ref == null && xml.Prefab == null)
            {
                // A mistyped Ref or Prefab is reported as the unknown name it is.
                if (!MistypedAt(content, at.File, path))
                    log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs a Ref (a structure or pool) or a Prefab (a structure written here)");
                return null;
            }

            var entry = new PoolEntry { Mod = content.Id, File = at.File, Inline = xml.Ref == null };
            bool ok = xml.Weight == null || ValueParser.Weight(xml.Weight, which + "Weight", at, log, out entry.Weight);
            ok &= Conditions(xml.Conditions, which, at, log, out entry.Conditions);
            ok &= !HasUnknownName(content, at.File, path + "/Conditions[0]");

            if (xml.Ref != null)
            {
                if (!ok)
                    return null;

                // The scan has said which name is unknown.
                if (HasUnknownName(content, at.File, path))
                    return null;
                if (!ValueParser.Reference(xml.Ref, which + "Ref", at, log))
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

            // The structure is one in its own right, so it is read also when the entry is
            // wrong. Whether it can be used is known only once the whole mod is read and
            // resolved; its entry is then left out with it (ValueResolver).
            entry.Ref = AddStructure(content, xml, at.File, poolProfile, inlineIn, path, log);
            return ok && entry.Ref != null ? entry : null;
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

        /// <summary>Added to a kind to remember a rejected extension apart from a rejected definition.</summary>
        public const string ExtensionMark = " extension";

        // Whether the element at the path, or something inside it, holds a name the schema
        // doesn't have. What is inside the named parts doesn't count: those are left out on
        // their own (an entry of a pool, a slot of a structure).
        // Whether a name on the element itself is unknown: an attribute that seems to be
        // missing may be there under a wrong name, which the scan has reported.
        private static bool MistypedAt(ModContent content, string file, string path)
        {
            HashSet<string> unknown;
            return content.Source.UnknownNames.TryGetValue(file, out unknown) && unknown.Contains(path);
        }

        // A definition without a usable id can only be pointed at by its place in the file.
        // An extension names what it adds to, which may be another mod's: "ModId/Id".
        private static bool HasId(ModContent content, string id, Where at, string path, ContentLog log, bool extension = false)
        {
            if (extension ? ValueParser.IsReference(id) : ValueParser.IsId(id))
                return true;

            if (id != null || !MistypedAt(content, at.File, path))
                log.Error(at.Mod, at.File, at.Kind, null, Place(path) + ": " + (id == null ? "Id is missing" : "Id=\"" + id + "\"")
                    + (extension
                        ? ": expected the id of what to add to, or ModId/Id for another mod's, without ',' and without spaces around it"
                        : ": expected an id without '/' or ',' and without spaces around it")
                    + (!extension && ValueParser.IsReference(id) && (at.Kind == PoolKind || at.Kind == ThemeKind)
                        ? ". An id belongs to this mod; to add to another mod's " + at.Kind.ToLowerInvariant() + ", set Mode=\"Extend\""
                        : ""));
            return false;
        }

        // "Pool[2]/Entry[0]" in words: "<Entry> number 1 in <Pool> number 3 of this file".
        private static string Place(string path)
        {
            string[] parts = path.Split('/');
            string text = "";
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                int bracket = parts[i].IndexOf('[');
                int number = int.Parse(parts[i].Substring(bracket + 1, parts[i].Length - bracket - 2)) + 1;
                text += (text.Length > 0 ? " in " : "") + "<" + parts[i].Substring(0, bracket) + "> number " + number;
            }

            return text + " of this file";
        }

        // A structure written in an entry is a structure in its own right, also when what
        // the entry is written in can't be read: it is defined, and can clash, all the same.
        private static void DefineStructuresIn(ModContent content, List<EntryXml> entries, string poolProfile, string inlineIn, string file, string path, ContentLog log)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Ref == null && entries[i].Prefab != null)
                    AddStructure(content, entries[i], file, poolProfile, inlineIn, path + "/Entry[" + i + "]", log);
            }
        }

        private static void DefineStructuresIn(ModContent content, List<SlotXml> slots, string file, string path, ContentLog log)
        {
            for (int i = 0; i < slots.Count; i++)
                DefineStructuresIn(content, slots[i].Entries, null, "a slot of a definition that is not read", file, path + "/Slot[" + i + "]", log);
        }

        private static bool HasUnknownName(ModContent content, string file, string path, params string[] parts)
        {
            HashSet<string> unknown;
            if (!content.Source.UnknownNames.TryGetValue(file, out unknown))
                return false;

            foreach (string at in unknown)
            {
                if (at == path)
                    return true;
                if (!at.StartsWith(path + "/", System.StringComparison.Ordinal))
                    continue;

                string below = at.Substring(path.Length + 1);
                string name = below.Substring(0, below.IndexOf('['));
                if (System.Array.IndexOf(parts, name) < 0)
                    return true;
            }

            return false;
        }

        // An id may be defined once per mod and kind, and structure and pool ids share one
        // namespace. Definitions that were rejected for another reason count too: which of
        // two the author meant can't be told. Extensions define nothing and are left alone.
        private static void RejectRepeatedIds(ModContent content, ContentLog log)
        {
            var groups = new Dictionary<string, List<WrittenDef>>();
            foreach (WrittenDef written in content.Written)
                Group(groups, written.Kind + "\n" + written.Id).Add(written);

            foreach (List<WrittenDef> group in groups.Values)
            {
                if (group.Count < 2)
                    continue;

                var places = new List<string>();
                bool inline = false;
                foreach (WrittenDef written in group)
                {
                    places.Add(written.File + (written.InlineIn != null ? " (in " + written.InlineIn + ")" : ""));
                    inline |= written.InlineIn != null;
                }

                string kind = group[0].Kind;
                log.Error(content.Id, group[0].File, kind, group[0].Id,
                    "defined " + group.Count + " times in this mod: " + string.Join(", ", places) + ". None of them is used."
                    + (kind != StructureKind ? "" : inline ? " Write a prefab once and refer to it with Ref elsewhere, or give each its own Id." : " Give each its own Id."));
                Remove(content, kind, group[0].Id);
            }

            foreach (WrittenDef pool in new List<WrittenDef>(content.Written))
            {
                List<WrittenDef> same;
                if (pool.Kind != PoolKind || !groups.TryGetValue(StructureKind + "\n" + pool.Id, out same) || groups[PoolKind + "\n" + pool.Id][0] != pool)
                    continue;

                log.Error(content.Id, pool.File, PoolKind, pool.Id,
                    "a structure has the same id (" + same[0].File + "). References are plain ids, so a pool and a structure can't share one. Neither is used.");
                Remove(content, PoolKind, pool.Id);
                Remove(content, StructureKind, pool.Id);
            }
        }

        private static void Remove(ModContent content, string kind, string id)
        {
            content.Reject(kind, id);
            switch (kind)
            {
                case StructureKind: content.Structures.RemoveAll(s => s.Id == id); break;
                case PoolKind: content.Pools.RemoveAll(p => !p.Extend && p.Id == id); break;
                case ThemeKind: content.Themes.RemoveAll(t => !t.Extend && t.Id == id); break;
                case LootKind: content.LootRuleSets.RemoveAll(s => s.Id == id); break;
                case DatapadKind: content.DatapadSets.RemoveAll(s => s.Id == id); break;
                case ProcessingKind: content.ProcessingRuleSets.RemoveAll(s => s.Id == id); break;
                case StructureProfileKind: content.StructureProfiles.RemoveAll(p => p.Id == id); break;
                case SlotProfileKind: content.SlotProfiles.RemoveAll(p => p.Id == id); break;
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
