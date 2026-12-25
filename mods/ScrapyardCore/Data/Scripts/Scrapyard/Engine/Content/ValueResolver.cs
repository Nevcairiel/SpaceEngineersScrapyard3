using System.Collections.Generic;
using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Gives every structure, slot and theme of one mod its final values. For each setting
    /// the first place that states it wins: the item, its profile (for a structure written in
    /// a pool without one: the pool's), the mod defaults, the built-in default.
    /// </summary>
    public static class ValueResolver
    {
        /// <summary>
        /// Fills the definitions of this mod. An item that can't get its values is taken out,
        /// with an error. mods: every mod that was read, this one too, by manifest id, with
        /// null for one whose content is left out; searched for a profile named as
        /// "ModId/ProfileId".
        /// </summary>
        public static void Resolve(ModContent mod, IDictionary<string, ModContent> mods, ContentLog log)
        {
            new Run(mod, mods, log).All();
        }

        /// <summary>
        /// The loot rule set for a piece of a cluster, or null for none: the piece's own or
        /// its profile's, else the theme's. A cluster spawned without a theme (theme null)
        /// takes the loot of the Defaults of its anchor's mod in the theme's place, for every
        /// piece, also one a slot brought from another mod. anchor: the cluster's anchor,
        /// which is the piece itself for the anchor; read only when theme is null.
        /// </summary>
        public static string LootFor(StructureDef piece, StructureDef anchor, ThemeDef theme)
        {
            string loot = piece.Loot ?? (theme != null ? theme.Loot : anchor.DefaultLoot);
            return string.IsNullOrEmpty(loot) ? null : loot;
        }

        /// <summary>As for LootFor, with an explicit empty selector still winning.</summary>
        public static ValueOrigin LootOriginFor(StructureDef piece, StructureDef anchor, ThemeDef theme)
        {
            if (piece.Loot != null) return piece.Origins["Loot"];
            return theme != null ? theme.Origins["Loot"] : anchor.Origins["DefaultLoot"];
        }

        private sealed class Run
        {
            private readonly ModContent _mod;
            private readonly IDictionary<string, ModContent> _mods;
            private readonly ContentLog _log;

            // For the item being resolved: the errors logged about it here, and a mod it
            // needs that isn't there. An item that fails with no error of its own fails for
            // that mod, which the one error about the mod has said (ModContent.Needs).
            private int _errors;
            private string _needed;

            public Run(ModContent mod, IDictionary<string, ModContent> mods, ContentLog log)
            {
                _mod = mod;
                _mods = mods;
                _log = log;
            }

            public void All()
            {
                // A pool's profile is for the structures written in it. One that doesn't exist is
                // reported once, at the pool, and not again for each of those structures.
                var reported = new HashSet<string>();
                foreach (RawPool pool in _mod.Pools)
                {
                    if (pool.Profile == null)
                        continue;

                    string problem;
                    string needed;
                    Profile<StructureValues> named = Find(pool.Profile, m => m.StructureProfiles, Kinds.StructureProfile, "structure profile", out problem, out needed);
                    if (named != null)
                    {
                        // Named, even if no structure is written in the pool to take values from it.
                        named.Used = true;
                        continue;
                    }

                    var at = new Where(_mod.Id, pool.File, Kinds.Pool, pool.Id);
                    if (needed != null)
                        Need(needed, at, "Profile=\"" + pool.Profile + "\"");
                    else
                        Error(at, "Profile=\"" + pool.Profile + "\": " + problem + ". The structures written in this pool without a Profile of their own are not used");
                    reported.Add(pool.Profile);
                }

                var structures = new List<RawStructure>();
                foreach (RawStructure structure in _mod.Structures)
                {
                    Start();
                    if (Structure(structure, reported))
                        structures.Add(structure);
                    else
                        _mod.Reject(Kinds.Structure, structure.Id, NeededOnly);
                }
                _mod.Structures = structures;

                // What the mod adds to its own theme counts as written in that theme: an
                // extension that can't be used costs the theme. By the theme's id: the mod
                // that is all the extensions lacked, or null.
                var lostWithOwnExtension = new Dictionary<string, string>();
                var themes = new List<RawTheme>();
                foreach (RawTheme theme in _mod.Themes)
                {
                    Start();
                    if (Theme(theme))
                    {
                        themes.Add(theme);
                    }
                    else if (theme.Extend && AddsToAThemeWrittenHere(theme))
                    {
                        string id = ContentIds.IdOf(ContentIds.Qualify(theme.Id, _mod.Id));
                        string before;
                        lostWithOwnExtension[id] = lostWithOwnExtension.TryGetValue(id, out before) && before == null ? null : NeededOnly;
                    }
                    else if (theme.Extend)
                    {
                        _mod.SkipExtension();
                    }
                    else
                    {
                        _mod.Reject(Kinds.Theme, theme.Id, NeededOnly);
                    }
                }

                foreach (var lost in lostWithOwnExtension)
                {
                    // When the theme is out already, its own error has said so.
                    if (themes.RemoveAll(theme => !theme.Extend && theme.Id == lost.Key) > 0)
                        _mod.Reject(Kinds.Theme, lost.Key, lost.Value);
                }
                _mod.Themes = themes;

                DropEntriesOfRejectedStructures();
            }

            // Whether the extension adds to a theme this mod wrote, used or not: it is then
            // part of that theme, and not an extension to be skipped or counted on its own.
            private bool AddsToAThemeWrittenHere(RawTheme theme)
            {
                string key = ContentIds.Qualify(theme.Id, _mod.Id);
                return ContentIds.ModOf(key) == _mod.Id && _mod.HasWritten(Kinds.Theme, ContentIds.IdOf(key));
            }

            private void Start()
            {
                _errors = 0;
                _needed = null;
            }

            // The mod the item needs, when that is all that is wrong with it.
            private string NeededOnly
            {
                get { return _errors == 0 ? _needed : null; }
            }

            private void Error(Where at, string text)
            {
                _errors++;
                _log.Error(at, text);
            }

            private void Need(string neededMod, Where at, string what)
            {
                _needed = neededMod;
                _mod.Needs(neededMod, at, what, true, _mods, _log);
            }

            // A structure written in an entry that has an error takes its entry with it:
            // the structure's own error has said what is wrong, and the entry needs no
            // message of its own. (One that only lacks a mod keeps its entry until the
            // mods are merged, where the entry becomes part of the error about that mod.)
            private void DropEntriesOfRejectedStructures()
            {
                foreach (RawPool pool in _mod.Pools)
                    DropEntriesOfRejectedStructures(pool.Def);

                foreach (RawStructure structure in _mod.Structures)
                {
                    foreach (RawSlot slot in structure.Slots)
                        DropEntriesOfRejectedStructures(slot.Def.OwnPool);
                }

                foreach (RawTheme theme in _mod.Themes)
                {
                    if (theme.Anchor != null)
                        DropEntriesOfRejectedStructures(theme.Anchor.Def.OwnPool);
                    foreach (RawSlot slot in theme.Slots)
                        DropEntriesOfRejectedStructures(slot.Def.OwnPool);
                }
            }

            private void DropEntriesOfRejectedStructures(PoolDef pool)
            {
                if (pool != null && pool.Entries.RemoveAll(entry => entry.Inline && HasAnError(ContentIds.IdOf(entry.Ref))) > 0)
                    pool.LostEntries = true;
            }

            private bool HasAnError(string structure)
            {
                return _mod.IsRejected(Kinds.Structure, structure) && _mod.NeededBy(Kinds.Structure, structure) == null;
            }

            private bool Structure(RawStructure structure, HashSet<string> poolProfilesReported)
            {
                var at = new Where(_mod.Id, structure.File, Kinds.Structure, structure.Id);
                StructureValues own = structure.Values;
                StructureValues profile = null;
                StructureValues defaults = _mod.Defaults.Structure;

                Where? fromProfile = null;
                bool fromPool = structure.Profile == null && structure.PoolProfile != null;
                string profileName = structure.Profile ?? structure.PoolProfile;
                if (profileName != null)
                {
                    string problem;
                    string needed;
                    Profile<StructureValues> found = Find(profileName, m => m.StructureProfiles, Kinds.StructureProfile, "structure profile", out problem, out needed);
                    if (found == null)
                    {
                        // Said at the pool, when the pool has said it.
                        bool said = fromPool && poolProfilesReported.Contains(profileName);
                        if (needed != null && said)
                            _needed = needed;
                        else if (needed != null)
                            Need(needed, at, "Profile=\"" + profileName + "\"" + (fromPool ? " of " + structure.InlineIn : ""));
                        else if (!said)
                            Error(at, "Profile=\"" + profileName + "\"" + (fromPool ? " of " + structure.InlineIn : "") + ": " + problem);
                        return false;
                    }

                    found.Used = true;
                    structure.Def.Profile = found;
                    structure.Def.PoolProfile = fromPool;
                    profile = found.Values;
                    fromProfile = new Where(found.Mod, found.File, Kinds.StructureProfile, found.Id);
                }

                StructureDef def = structure.Def;
                var origins = def.Origins = new ValueOrigins(at, fromProfile, fromPool);
                def.GroundOffsetIsOwn = own.GroundOffset != null;
                def.GroundOffset = origins.Pick("GroundOffset", own.GroundOffset, profile?.GroundOffset, defaults.GroundOffset) ?? ContentDefaults.GroundOffset;
                def.MaxSlope = origins.Pick("MaxSlope", own.MaxSlope, profile?.MaxSlope, defaults.MaxSlope) ?? ContentDefaults.MaxSlope;
                def.MaxHeightVariation = origins.Pick("MaxHeightVariation", own.MaxHeightVariation, profile?.MaxHeightVariation, defaults.MaxHeightVariation) ?? ContentDefaults.MaxHeightVariation;

                Where? fromDefaults = DefaultsOf(_mod.Id);

                // A name means the set of the mod it is written in: the profile's mod for a
                // value taken from a profile, whoever takes it.
                List<string> processing = origins.Pick("Processing", own.Processing, profile?.Processing, defaults.Processing);
                def.ProcessingFrom = own.Processing != null ? null : profile?.Processing != null ? fromProfile : fromDefaults;
                def.Processing = new List<string>();
                if (processing != null)
                {
                    foreach (string id in processing)
                        def.Processing.Add(ContentIds.Qualify(id, def.ProcessingFrom?.Mod ?? _mod.Id));
                }

                // The mod defaults play no part: after the profile comes the theme the structure is spawned in.
                def.Loot = origins.Pick("Loot", own.Loot, profile?.Loot);
                def.LootFrom = own.Loot != null ? null : fromProfile;
                if (!string.IsNullOrEmpty(def.Loot))
                    def.Loot = ContentIds.Qualify(def.Loot, def.LootFrom?.Mod ?? _mod.Id);

                // Spawned alone, with no theme around it, the defaults stand where the theme would.
                string defaultLoot = origins.Pick("DefaultLoot", null, defaults: defaults.Loot);
                def.DefaultLoot = string.IsNullOrEmpty(defaultLoot) ? null : ContentIds.Qualify(defaultLoot, _mod.Id);

                bool ok = Slots(structure.Slots, at, def.Slots, "structure");

                // Poses that come from a profile are measured for each structure that takes them.
                def.Poses = new List<PoseDef>();
                foreach (PoseDef pose in origins.Pick("Poses", own.Poses, profile?.Poses) ?? def.Poses)
                    def.Poses.Add(pose.ForAnother());

                string fitsOnePose = def.HasTurnedPose ? PointOnThePiece(structure) : null;
                if (fitsOnePose == null)
                    return ok;

                Error(at, "its poses turn it, so it can't have " + fitsOnePose
                    + ", which fits one pose only. Take that out, or write a single <Pose /> to have the piece as built");
                return false;
            }

            // What the structure states that names a point on the piece as built, or null.
            private static string PointOnThePiece(RawStructure structure)
            {
                StructureDef def = structure.Def;
                if (def.Footprint != null)
                    return "a <Footprint>";
                if (def.Pivot != null)
                    return "a <Pivot>";
                foreach (RawSlot slot in structure.Slots)
                {
                    // One that can't be used has its own error and is gone.
                    if (!def.Slots.Contains(slot.Def))
                        continue;
                    var line = slot.Def.Placement as LinePlacement;
                    if (slot.Def.Placement is PinnedPlacement || line != null && line.Offset != null)
                        return (line == null ? "a pinned slot" : "a line with an <Offset>") + " (" + slot.Label + ")";
                }

                return null;
            }

            private bool Theme(RawTheme theme)
            {
                var at = new Where(_mod.Id, theme.File, Kinds.Theme, theme.Id);
                ThemeDef def = theme.Def;
                bool ok = true;

                // An extension only adds slots; the rest belongs to the theme it extends.
                if (!theme.Extend)
                {
                    var origins = def.Origins = new ValueOrigins(at);
                    def.Owner = origins.Pick("Owner", theme.Owner, defaults: _mod.Defaults.Owner);
                    if (def.Owner == null)
                    {
                        Error(at, "a theme needs an Owner, the faction its grids belong to: its own, or the Owner of the mod's <Defaults>");
                        ok = false;
                    }
                    def.Conditions = origins.Pick("Conditions", theme.Conditions, defaults: _mod.Defaults.Conditions);

                    SignalValues defaults = _mod.Defaults.Signal;
                    def.Signal.Enabled = origins.Pick("Signal.Enabled", theme.Signal.Enabled, defaults: defaults.Enabled) ?? def.Signal.Enabled;
                    def.Signal.Label = origins.Pick("Signal.Label", theme.Signal.Label, defaults: defaults.Label) ?? def.Signal.Label;
                    def.Signal.Colour = origins.Pick("Signal.Colour", theme.Signal.Colour, defaults: defaults.Colour) ?? def.Signal.Colour;
                    theme.Signal.DescribeFallback(def.Signal, origins);

                    string loot = origins.Pick("Loot", theme.Loot, defaults: _mod.Defaults.Structure.Loot);
                    def.Loot = string.IsNullOrEmpty(loot) ? null : ContentIds.Qualify(loot, _mod.Id);
                    def.LootFrom = theme.Loot != null ? (Where?)null : DefaultsOf(_mod.Id);

                    // A theme can't do without its anchor; the anchor's error says why.
                    bool required;
                    bool forNeededOnly;
                    if (Slot(theme.Anchor, at, out required, out forNeededOnly))
                        def.Anchor = theme.Anchor.Def;
                    else
                        ok = false;
                }

                ok &= Slots(theme.Slots, at, def.Slots, theme.Extend && !AddsToAThemeWrittenHere(theme) ? "extension" : "theme", theme.Extend);
                return ok;
            }

            // Puts the usable slots into the list. False when a Required slot isn't usable: its
            // owner can't do without it.
            private bool Slots(List<RawSlot> slots, Where owner, List<SlotDef> into, string ownerWord, bool extension = false)
            {
                bool ok = true;
                foreach (RawSlot slot in slots)
                {
                    bool required;
                    bool forNeededOnly;
                    if (Slot(slot, owner, out required, out forNeededOnly, extension))
                    {
                        into.Add(slot.Def);
                        continue;
                    }

                    if (!required)
                        continue;

                    // For a slot that only lacks a mod, the one error about that mod covers its owner too.
                    if (!forNeededOnly)
                        Error(owner,
                            (slot.RequiredUnsure
                                ? slot.Label + " can't be used (see its error), and whether it is Required can't be told, so it is taken as Required and this "
                                : slot.Label + " is Required and can't be used (see its error), so this ")
                            + ownerWord + " is not used either");
                    ok = false;
                }

                return ok;
            }

            // False when the slot can't be used; the error is logged here or was logged where the
            // slot was read. required is set either way, as far as it is known. forNeededOnly:
            // all that is wrong is that its profile is in a mod that isn't there.
            private bool Slot(RawSlot slot, Where owner, out bool required, out bool forNeededOnly, bool extension = false)
            {
                SlotValues own = slot.Values;
                SlotValues profile = null;
                Where? fromProfile = null;
                bool ok = !slot.Invalid;
                bool profileUnknown = false;
                forNeededOnly = false;

                if (slot.Profile != null)
                {
                    string problem;
                    string needed;
                    Profile<SlotValues> found = Find(slot.Profile, m => m.SlotProfiles, Kinds.SlotProfile, "slot profile", out problem, out needed);
                    if (found == null)
                    {
                        if (needed != null)
                        {
                            Need(needed, owner, slot.Label + ": Profile=\"" + slot.Profile + "\"");
                            forNeededOnly = ok;
                        }
                        else
                        {
                            Error(owner, slot.Label + ": Profile=\"" + slot.Profile + "\": " + problem);
                        }

                        ok = false;
                        profileUnknown = true;
                    }
                    else
                    {
                        found.Used = true;
                        slot.Def.Profile = found;
                        profile = found.Values;
                        fromProfile = new Where(found.Mod, found.File, Kinds.SlotProfile, found.Id);
                    }
                }

                // The author wrote something about it that can't be read, or the profile that
                // can't be found may have said so: the slot is then taken as one its owner can't
                // do without, not as an optional one.
                slot.RequiredUnsure |= own.Required == null && profileUnknown;
                var origins = new ValueOrigins(owner, fromProfile, extension: extension);
                required = slot.RequiredUnsure || (origins.Pick("Required", own.Required, profile?.Required) ?? ContentDefaults.Required);
                if (!ok)
                    return false;

                SlotDef def = slot.Def;
                def.Origins = origins;
                def.Count = origins.Pick("Count", own.Count, profile?.Count) ?? Fields.Count.Fallback;
                def.Chance = origins.Pick("Chance", own.Chance, profile?.Chance) ?? Fields.Chance.Fallback;
                def.Spacing = origins.Pick("Spacing", own.Spacing, profile?.Spacing, _mod.Defaults.Spacing) ?? ContentDefaults.Spacing;
                def.Required = required;
                def.Poses = origins.Pick("Poses", own.Poses, profile?.Poses) ?? ContentDefaults.Poses;

                // The slot's own placement replaces its profile's as a whole.
                def.Placement = origins.Pick("Placement", own.Placement, profile?.Placement);

                string wrong = SlotRules.Check(def, slot.IsAnchor);
                if (wrong == null)
                {
                    string noEffect = SlotRules.WithoutEffect(def, slot.IsAnchor, own.Required != null);
                    if (noEffect != null)
                        _log.Warning(owner, slot.Label + ": " + noEffect);
                    return true;
                }

                Error(owner, slot.Label + ": " + wrong);
                return false;
            }

            // The profile a name refers to: "Id" in this mod, "ModId/Id" in that mod. Null
            // when there is none: with the mod it is in when that mod isn't there, else with
            // the reason.
            private Profile<T> Find<T>(string name, Func<ModContent, List<Profile<T>>> profilesOf, string kind, string word, out string problem, out string needed)
            {
                problem = null;
                string key = ContentIds.Qualify(name, _mod.Id);
                needed = Missing.Mod(key, _mods);
                if (needed != null)
                    return null;

                string id = ContentIds.IdOf(key);
                foreach (Profile<T> profile in profilesOf(_mods[ContentIds.ModOf(key)]))
                {
                    if (profile.Id == id)
                        return profile;
                }

                problem = Missing.Why(key, word, _mod.Id, "Profile", _mods, kind);
                return null;
            }
        }

        /// <summary>Where a mod's Defaults are written.</summary>
        public static Where DefaultsOf(string mod)
        {
            return new Where(mod, ContentFileReader.ManifestPath, Kinds.Defaults, null);
        }
    }
}
