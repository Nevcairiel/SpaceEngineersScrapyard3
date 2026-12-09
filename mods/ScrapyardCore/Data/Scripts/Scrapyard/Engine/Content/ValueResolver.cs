using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Gives every structure, slot and theme of one mod its final values. For each setting
    /// the first place that states it wins: the item, its profile (for a structure written in
    /// a pool without one: the pool's), the mod defaults, the built-in default.
    /// </summary>
    public static class ValueResolver
    {
        public const float BuiltInMaxSlope = 10;
        public const float BuiltInMaxHeightVariation = 3;

        /// <summary>
        /// Fills the definitions of this mod. An item that can't get its values is taken out,
        /// with an error. otherMods, by manifest id, are searched for a profile named as
        /// "ModId/ProfileId".
        /// </summary>
        public static void Resolve(ModContent mod, IDictionary<string, ModContent> otherMods, ContentLog log)
        {
            // A pool's profile is for the structures written in it. One that doesn't exist is
            // reported once, at the pool, and not again for each of those structures.
            var poolsReported = new HashSet<string>();
            foreach (RawPool pool in mod.Pools)
            {
                if (pool.Xml.Profile == null)
                    continue;

                string problem;
                Profile<StructureValues> named = Find(pool.Xml.Profile, mod, otherMods, m => m.StructureProfiles, DefinitionBuilder.StructureProfileKind, "structure", out problem);
                if (named != null)
                {
                    // Named, even if no structure is written in the pool to take values from it.
                    named.Used = true;
                    continue;
                }

                log.Error(mod.Id, pool.File, DefinitionBuilder.PoolKind, pool.Id,
                    "Profile=\"" + pool.Xml.Profile + "\": " + problem + ". The structures written in this pool without a Profile of their own are not used");
                poolsReported.Add("pool '" + pool.Id + "'");
            }

            var structures = new List<RawStructure>();
            foreach (RawStructure structure in mod.Structures)
            {
                if (Structure(mod, otherMods, structure, poolsReported, log))
                    structures.Add(structure);
                else
                    mod.Reject(DefinitionBuilder.StructureKind, structure.Id);
            }
            mod.Structures = structures;

            var themes = new List<RawTheme>();
            foreach (RawTheme theme in mod.Themes)
            {
                if (Theme(mod, otherMods, theme, log))
                    themes.Add(theme);
                else
                {
                    if (theme.Extend)
                        mod.RejectedExtensions++;
                    mod.Reject(theme.Extend ? DefinitionBuilder.ThemeKind + DefinitionBuilder.ExtensionMark : DefinitionBuilder.ThemeKind, theme.Id);
                }
            }
            mod.Themes = themes;

            DropEntriesOfRejectedStructures(mod);
        }

        // A structure written in an entry that can't be used takes its entry with it. Left
        // in, the entry would be a plain reference to the id, and could reach a structure
        // of that id from another mod. The structure's own error has said what is wrong.
        private static void DropEntriesOfRejectedStructures(ModContent mod)
        {
            foreach (RawPool pool in mod.Pools)
                DropEntriesOfRejectedStructures(mod, pool.Def);

            foreach (RawStructure structure in mod.Structures)
            {
                foreach (RawSlot slot in structure.Slots)
                    DropEntriesOfRejectedStructures(mod, slot.Def.OwnPool);
            }

            foreach (RawTheme theme in mod.Themes)
            {
                if (theme.Anchor != null)
                    DropEntriesOfRejectedStructures(mod, theme.Anchor.Def.OwnPool);
                foreach (RawSlot slot in theme.Slots)
                    DropEntriesOfRejectedStructures(mod, slot.Def.OwnPool);
            }
        }

        private static void DropEntriesOfRejectedStructures(ModContent mod, PoolDef pool)
        {
            if (pool != null)
                pool.Entries.RemoveAll(entry => entry.Inline && mod.IsRejected(DefinitionBuilder.StructureKind, entry.Ref));
        }

        /// <summary>
        /// The loot rule set for a structure spawned in a theme, or null for none: the
        /// structure's own or its profile's, else the theme's.
        /// </summary>
        public static string LootFor(StructureDef structure, ThemeDef theme)
        {
            string loot = structure.Loot ?? theme.Loot;
            return string.IsNullOrEmpty(loot) ? null : loot;
        }

        private static bool Structure(ModContent mod, IDictionary<string, ModContent> otherMods, RawStructure structure, HashSet<string> poolsReported, ContentLog log)
        {
            var at = new Where(mod.Id, structure.File, DefinitionBuilder.StructureKind, structure.Id);
            StructureValues own = structure.Values;
            StructureValues profile = null;
            StructureValues defaults = mod.Defaults.Structure;

            string profileFile = null;
            bool fromPool = structure.Xml.Profile == null && structure.PoolProfile != null;
            string profileName = structure.Xml.Profile ?? structure.PoolProfile;
            if (profileName != null)
            {
                string problem;
                Profile<StructureValues> found = Find(profileName, mod, otherMods, m => m.StructureProfiles, DefinitionBuilder.StructureProfileKind, "structure", out problem);
                if (found == null)
                {
                    if (!fromPool)
                        log.Error(at.Mod, at.File, at.Kind, at.Id, "Profile=\"" + profileName + "\": " + problem);
                    else if (!poolsReported.Contains(structure.InlineIn))
                        log.Error(at.Mod, at.File, at.Kind, at.Id, "Profile=\"" + profileName + "\" of " + structure.InlineIn + ": " + problem);
                    return false;
                }

                found.Used = true;
                profile = found.Values;
                profileFile = found.File;
            }

            StructureDef def = structure.Def;
            def.GroundOffsetIsOwn = own.GroundOffset != null;
            def.GroundOffset = own.GroundOffset ?? profile?.GroundOffset ?? defaults.GroundOffset ?? 0;
            def.MaxSlope = own.MaxSlope ?? profile?.MaxSlope ?? defaults.MaxSlope ?? BuiltInMaxSlope;
            def.MaxHeightVariation = own.MaxHeightVariation ?? profile?.MaxHeightVariation ?? defaults.MaxHeightVariation ?? BuiltInMaxHeightVariation;

            ValueSource fromProfile = null;
            if (profileName != null)
            {
                int slash = profileName.IndexOf('/');
                fromProfile = new ValueSource
                {
                    Mod = slash >= 0 ? profileName.Substring(0, slash) : mod.Id,
                    File = profileFile,
                    Kind = DefinitionBuilder.StructureProfileKind,
                    Id = profileName.Substring(slash + 1),
                };
            }

            var fromDefaults = new ValueSource { Mod = mod.Id, File = ContentFileReader.ManifestPath, Kind = DefinitionBuilder.DefaultsKind };

            List<string> processing = own.Processing ?? profile?.Processing ?? defaults.Processing;
            def.Processing = processing != null ? new List<string>(processing) : new List<string>();
            def.ProcessingFrom = own.Processing != null ? null : profile?.Processing != null ? fromProfile : fromDefaults;

            // The mod defaults play no part: after the profile comes the theme the structure is spawned in.
            def.Loot = own.Loot ?? profile?.Loot;
            def.LootFrom = own.Loot != null ? null : fromProfile;

            return Slots(mod, otherMods, structure.Slots, at, def.Slots, "structure", log);
        }

        private static bool Theme(ModContent mod, IDictionary<string, ModContent> otherMods, RawTheme theme, ContentLog log)
        {
            var at = new Where(mod.Id, theme.File, DefinitionBuilder.ThemeKind, theme.Id);
            ThemeDef def = theme.Def;
            bool ok = true;

            // An extension only adds slots; the rest belongs to the theme it extends.
            if (!theme.Extend)
            {
                def.Owner = theme.Owner ?? mod.Defaults.Owner;
                if (def.Owner == null)
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, "a theme needs an Owner, the faction its grids belong to: its own, or the Owner of the mod's <Defaults>");
                    ok = false;
                }
                def.Conditions = theme.Conditions ?? mod.Defaults.Conditions;

                string loot = theme.Loot ?? mod.Defaults.Structure.Loot;
                def.Loot = string.IsNullOrEmpty(loot) ? null : loot;
                def.LootFrom = theme.Loot != null ? null : new ValueSource { Mod = mod.Id, File = ContentFileReader.ManifestPath, Kind = DefinitionBuilder.DefaultsKind };

                // A theme can't do without its anchor; the anchor's error says why.
                bool required;
                if (Slot(mod, otherMods, theme.Anchor, at, log, out required))
                    def.Anchor = theme.Anchor.Def;
                else
                    ok = false;
            }

            ok &= Slots(mod, otherMods, theme.Slots, at, def.Slots, theme.Extend ? "extension" : "theme", log);
            return ok;
        }

        // Puts the usable slots into the list. False when a Required slot isn't usable: its
        // owner can't do without it.
        private static bool Slots(ModContent mod, IDictionary<string, ModContent> otherMods, List<RawSlot> slots, Where owner, List<SlotDef> into, string ownerWord, ContentLog log)
        {
            bool ok = true;
            foreach (RawSlot slot in slots)
            {
                bool required;
                if (Slot(mod, otherMods, slot, owner, log, out required))
                {
                    into.Add(slot.Def);
                }
                else if (required)
                {
                    log.Error(owner.Mod, owner.File, owner.Kind, owner.Id,
                        (slot.RequiredUnsure
                            ? slot.Label + " can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this "
                            : slot.Label + " is Required and can't be used (see its error), so this ")
                        + ownerWord + " is not used either");
                    ok = false;
                }
            }

            return ok;
        }

        // False when the slot can't be used; the error is logged here or was logged where the
        // slot was read. required is set either way, as far as it is known.
        private static bool Slot(ModContent mod, IDictionary<string, ModContent> otherMods, RawSlot slot, Where owner, ContentLog log, out bool required)
        {
            SlotValues own = slot.Values;
            SlotValues profile = null;
            bool ok = !slot.Invalid;
            bool profileUnknown = false;

            if (slot.Xml.Profile != null)
            {
                string problem;
                Profile<SlotValues> found = Find(slot.Xml.Profile, mod, otherMods, m => m.SlotProfiles, DefinitionBuilder.SlotProfileKind, "slot", out problem);
                if (found == null)
                {
                    log.Error(owner.Mod, owner.File, owner.Kind, owner.Id, slot.Label + ": Profile=\"" + slot.Xml.Profile + "\": " + problem);
                    ok = false;
                    profileUnknown = true;
                }
                else
                {
                    found.Used = true;
                    profile = found.Values;
                }
            }

            // The profile that can't be found may have said Required; the slot is then taken
            // as one its owner can't do without, not as an optional one.
            required = own.Required ?? profile?.Required ?? profileUnknown;
            if (own.Required == null && profileUnknown)
                slot.RequiredUnsure = true;
            if (!ok)
                return false;

            SlotDef def = slot.Def;
            def.Count = own.Count ?? profile?.Count ?? new IntRange(1, 1);
            def.Chance = own.Chance ?? profile?.Chance ?? 1;
            def.Spacing = own.Spacing ?? profile?.Spacing ?? mod.Defaults.Spacing ?? 0;
            def.Required = required;

            // The slot's own placement replaces its profile's as a whole.
            def.Placement = own.Placement ?? profile?.Placement;

            string wrong = SlotRules.Check(def, slot.IsAnchor);
            if (wrong == null)
            {
                string noEffect = SlotRules.WithoutEffect(def, slot.IsAnchor, own.Required != null);
                if (noEffect != null)
                    log.Warning(owner.Mod, owner.File, owner.Kind, owner.Id, slot.Label + ": " + noEffect);
                return true;
            }

            log.Error(owner.Mod, owner.File, owner.Kind, owner.Id, slot.Label + ": " + wrong);
            return false;
        }

        // The profile a name refers to: "Id" in this mod, "ModId/Id" in that mod. Null with
        // the reason when there is none.
        private static Profile<T> Find<T>(string name, ModContent mod, IDictionary<string, ModContent> otherMods,
            Func<ModContent, List<Profile<T>>> profilesOf, string kind, string word, out string problem)
        {
            problem = null;
            ModContent owner = mod;
            string id = name;

            int slash = name.IndexOf('/');
            if (slash >= 0)
            {
                string modId = name.Substring(0, slash);
                id = name.Substring(slash + 1);
                if (modId != mod.Id && (otherMods == null || !otherMods.TryGetValue(modId, out owner)))
                {
                    problem = "no loaded mod has the id '" + modId + "'";
                    return null;
                }

                // Known, but left out for an error of its own.
                if (modId != mod.Id && owner == null)
                {
                    problem = "the content of mod '" + modId + "' is not used (see its error)";
                    return null;
                }
            }

            foreach (Profile<T> profile in profilesOf(owner))
            {
                if (profile.Id == id)
                    return profile;
            }

            string where = owner == mod ? "" : " in mod '" + owner.Id + "'";
            problem = owner.IsRejected(kind, id)
                ? "the " + word + " profile '" + id + "'" + where + " has an error of its own and can't be used"
                : "there is no " + word + " profile '" + id + "'" + where;
            return null;
        }
    }
}
