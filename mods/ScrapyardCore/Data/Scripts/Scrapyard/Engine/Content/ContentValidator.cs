using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Checks the merged content across definitions. A definition that can't work is taken
    /// out of the registry with an error, and so is whatever can't work without it; a
    /// reference to it is dropped with a message of its own. Warnings never take anything out.
    /// </summary>
    public static partial class ContentValidator
    {
        private const int NamesInAMessage = 5;

        public static void Run(ContentRegistry registry)
        {
            var run = new Validation(registry);
            run.WarnUnreferenced();
            run.WarnConditionsThatNeverHold();
            run.CheckDatapadSets();
            run.CheckLootAndProcessing();

            run.CheckCycles();

            // The anchor check looks at the pools as they end up, so dead references go
            // first; a theme it takes out can leave more of them behind.
            run.DropDeadReferences();
            run.CheckAnchorsAlwaysGiveAPiece();
            run.DropDeadReferences();
            run.RemoveUnusedSlotPools();
            run.WarnEntriesNoThemeCanUse();
            run.EmitUnreferenced();
        }

        private sealed partial class Validation
        {
            private readonly ContentRegistry _registry;
            private readonly ContentLog _log;

            // Structures and pools this run took out, for the message of a reference to them.
            // The value is the key of the processing rule set a structure went for, when
            // that is why and the structure's own id is in no error; null otherwise.
            private readonly Dictionary<string, string> _disabled = new Dictionary<string, string>();

            // Structures whose error has already said that the pool entries for them go too.
            // By structure key: the mods that error was logged at.
            private readonly Dictionary<string, HashSet<string>> _toldWith = new Dictionary<string, HashSet<string>>();

            private readonly List<KeyValuePair<Where, string>> _unreferenced = new List<KeyValuePair<Where, string>>();
            private readonly Dictionary<string, ModContent> _mods = new Dictionary<string, ModContent>();

            public Validation(ContentRegistry registry)
            {
                _registry = registry;
                _log = registry.Log;
                foreach (ModContent mod in registry.Mods)
                    _mods[mod.Id] = mod;
            }

            // --- anchors --------------------------------------------------------------

            // An anchor must always give a piece, so no pool it draws from may have a weight
            // for "nothing". On an anchor line that weight leaves gaps and is fine.
            //
            // An extension can only cost itself: an entry an extension added that leads an
            // anchor to such a pool is left out of its pool, and the theme stays.
            public void CheckAnchorsAlwaysGiveAPiece()
            {
                var gone = new List<ThemeDef>();
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Anchor.Placement is LinePlacement)
                        continue;

                    // First without what extensions added: what is found then is the
                    // theme's own, and no extension is to blame for it.
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, false, null);
                    if (nothing == null)
                    {
                        DropExtensionEntriesThatLeadToNothing(theme);
                        continue;
                    }

                    _log.Error(theme.At,
                        "the anchor draws from pool '" + ContentIds.Shown(nothing.Key, theme.Mod) + "', which has a NothingWeight. An anchor must always give a piece, so the theme is not used; "
                        + "use a pool without NothingWeight for the anchor");
                    gone.Add(theme);
                }

                foreach (ThemeDef theme in gone)
                    RemoveTheme(theme);
            }

            // The first pool with a NothingWeight that drawing from the given key can lead
            // to; null when there is none. Entries with a weight of 0 are never picked.
            // path, when given, gets the entries followed to that pool, from the start on.
            private PoolDef NothingPoolFrom(string start, bool followExtensions, List<KeyValuePair<PoolDef, PoolEntry>> path)
            {
                var cameBy = new Dictionary<string, KeyValuePair<PoolDef, PoolEntry>>();
                var seen = new HashSet<string> { start };
                var open = new Queue<string>();
                open.Enqueue(start);
                while (open.Count > 0)
                {
                    string key = open.Dequeue();
                    PoolDef pool;
                    if (!_registry.Pools.TryGetValue(key, out pool))
                        continue;

                    if (pool.NothingWeight > 0)
                    {
                        KeyValuePair<PoolDef, PoolEntry> step;
                        while (path != null && cameBy.TryGetValue(key, out step))
                        {
                            path.Insert(0, step);
                            key = step.Key.Key;
                        }
                        return pool;
                    }

                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight <= 0 || (entry.Extension && !followExtensions) || !seen.Add(entry.Ref))
                            continue;
                        cameBy[entry.Ref] = new KeyValuePair<PoolDef, PoolEntry>(pool, entry);
                        open.Enqueue(entry.Ref);
                    }
                }
                return null;
            }

            // The theme's own pools lead its anchor to no "nothing"; what does now came with
            // an extension. On each way there, the extension entry nearest the pool with the
            // NothingWeight is the one that brought it in: the entries before it only lead
            // to a pool that was fine until then. That entry is left out, at its own mod.
            private void DropExtensionEntriesThatLeadToNothing(ThemeDef theme)
            {
                while (true)
                {
                    var path = new List<KeyValuePair<PoolDef, PoolEntry>>();
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, true, path);
                    if (nothing == null)
                        return;

                    KeyValuePair<PoolDef, PoolEntry> last = path.FindLast(step => step.Value.Extension);
                    PoolDef pool = last.Key;
                    PoolEntry entry = last.Value;
                    _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, ContentIds.Shown(pool.Key, entry.Mod),
                        "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: the anchor of theme '" + ContentIds.Shown(theme.Key, entry.Mod)
                        + "' draws from this pool, and the entry leads to pool '" + ContentIds.Shown(nothing.Key, entry.Mod) + "', which has a NothingWeight. An anchor must always give a piece");
                    pool.Entries.Remove(entry);
                }
            }

            // --- references to what isn't there ---------------------------------------

            // Runs until nothing changes: taking one definition out can leave another
            // without something it needs.
            public void DropDeadReferences()
            {
                bool changed = true;
                while (changed)
                {
                    changed = false;

                    foreach (PoolDef pool in new List<PoolDef>(_registry.Pools.Values))
                    {
                        for (int i = pool.Entries.Count - 1; i >= 0; i--)
                        {
                            PoolEntry entry = pool.Entries[i];
                            if (Exists(entry.Ref))
                                continue;

                            // What goes wrong for a pool made from a slot's entries is said at the slot.
                            // Not said again to a mod that has the error about the structure itself.
                            HashSet<string> told;
                            if (!_toldWith.TryGetValue(entry.Ref, out told) || !told.Contains(entry.Mod))
                                EntryMessage(true, pool, entry, " is dropped: " + MissingPiece(entry.Ref, entry.Mod, "Ref"));
                            pool.Entries.RemoveAt(i);
                            changed = true;
                        }

                        if (HasAWeight(pool))
                            continue;

                        if (!pool.Generated)
                            _log.Error(pool.At,
                                (pool.Entries.Count > 0 ? "has no entry with a Weight above 0" : pool.HadEntries ? "none of its entries can be used" : "has no entries") + ", so it can never give a piece. It is not used");
                        RemovePool(pool);
                        changed = true;
                    }

                    foreach (StructureDef structure in new List<StructureDef>(_registry.Structures.Values))
                    {
                        if (DropSlots(structure.Slots, DefinitionBuilder.StructureKind, structure.Key, "structure", ref changed))
                            continue;

                        RemoveStructure(structure);
                        changed = true;
                    }

                    foreach (ThemeDef theme in new List<ThemeDef>(_registry.Themes.Values))
                    {
                        bool ok = true;
                        if (!Exists(theme.Anchor.Ref))
                        {
                            _log.Error(theme.At,
                                "the anchor can't be placed: " + MissingPiece(theme.Anchor.Ref, theme.Mod, "Ref") + ". A theme can't do without its anchor, so it is not used");
                            ok = false;
                        }

                        // With the theme gone for its anchor, its slots need no lines of their own.
                        ok = ok && DropSlots(theme.Slots, DefinitionBuilder.ThemeKind, theme.Key, "theme", ref changed);
                        if (ok)
                            continue;

                        RemoveTheme(theme);
                        changed = true;
                    }
                }
            }

            // False when a Required slot had to go: the owner can't do without it.
            private bool DropSlots(List<SlotDef> slots, string kind, string ownerKey, string ownerWord, ref bool changed)
            {
                string id;
                bool ok = true;
                var extensionsGone = new HashSet<string>();
                for (int i = slots.Count - 1; i >= 0; i--)
                {
                    SlotDef slot = slots[i];
                    if (Exists(slot.Ref))
                        continue;

                    // An extension's slot is in another mod's theme, which its author named with the mod id.
                    id = ContentIds.Shown(ownerKey, slot.Mod);
                    string what = MissingPiece(slot.Ref, slot.Mod, "Ref");
                    if (slot.Required && slot.Extension != null)
                    {
                        // An extension added the slot. Its mistake costs that extension,
                        // not the definition it adds to.
                        _log.Error(slot.Mod, slot.File, kind, id, "the Required slot for " + SlotTarget(slot) + " can't be placed: " + what
                            + ". So this extension of the " + ownerWord + " is not used; the " + ownerWord + " itself stays");
                        extensionsGone.Add(slot.Extension);
                        continue;
                    }

                    if (slot.Required)
                    {
                        _log.Error(slot.Mod, slot.File, kind, id, "the Required slot for " + SlotTarget(slot) + " can't be placed: " + what + ". So this " + ownerWord + " is not used either");
                        ok = false;
                    }
                    else
                    {
                        _log.Error(slot.Mod, slot.File, kind, id, "the slot for " + SlotTarget(slot) + " is dropped: " + what);
                    }

                    slots.RemoveAt(i);
                    changed = true;
                }

                if (extensionsGone.Count > 0)
                {
                    _registry.TakenOut += extensionsGone.Count;
                    slots.RemoveAll(s => s.Extension != null && extensionsGone.Contains(s.Extension));
                    changed = true;
                }

                return ok;
            }

            // A pool made from a slot's entries goes when its slot or the slot's owner went.
            public void RemoveUnusedSlotPools()
            {
                var used = new HashSet<string>();
                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    foreach (SlotDef slot in structure.Slots)
                        used.Add(slot.Ref);
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    used.Add(theme.Anchor.Ref);
                    foreach (SlotDef slot in theme.Slots)
                        used.Add(slot.Ref);
                }

                foreach (PoolDef pool in new List<PoolDef>(_registry.Pools.Values))
                {
                    if (pool.Generated && !used.Contains(pool.Key))
                        _registry.Pools.Remove(pool.Key);
                }
            }

            private static string SlotTarget(SlotDef slot)
            {
                return slot.OwnPool != null ? "its own entries (" + slot.OwnPool.SlotLabel + ")" : "'" + ContentIds.Shown(slot.Ref, slot.Mod) + "'";
            }

            private static bool HasAWeight(PoolDef pool)
            {
                foreach (PoolEntry entry in pool.Entries)
                {
                    if (entry.Weight > 0)
                        return true;
                }
                return false;
            }

            private bool Exists(string key)
            {
                return _registry.Structures.ContainsKey(key) || _registry.Pools.ContainsKey(key);
            }

            // Why a reference to a structure or pool, written in the given mod, leads nowhere.
            private string MissingPiece(string key, string mod, string attribute)
            {
                if (ContentIds.IsGenerated(key))
                    return "none of its entries can be used";

                string shown = ContentIds.Shown(key, mod);
                string reason;
                if (_disabled.TryGetValue(key, out reason))
                    return "'" + shown + "' is not used"
                        + (reason != null ? ": it names the processing rule set '" + ContentIds.Shown(reason, mod) + "', which can't be used" : " (see its error)");

                return WhyMissing(key, "structure or pool", mod, attribute, DefinitionBuilder.StructureKind, DefinitionBuilder.PoolKind);
            }

            // Why nothing of these kinds has the key that a reference written in the given
            // mod stands for.
            private string WhyMissing(string key, string word, string mod, string attribute, params string[] kinds)
            {
                string owner = ContentIds.ModOf(key);
                string id = ContentIds.IdOf(key);
                ModContent content;
                if (!_mods.TryGetValue(owner, out content))
                    return _registry.LeftOutIds.Contains(owner) ? "the content of mod '" + owner + "' is not used (see its error)" : "no loaded mod has the id '" + owner + "'";

                foreach (string kind in kinds)
                {
                    if (content.IsRejected(kind, id))
                        return (kinds.Length == 1 ? "the " + word + " " : "") + "'" + ContentIds.Shown(key, mod) + "' has an error of its own and is not used";
                }

                return (owner == mod ? "no " + word + " has the id '" + id + "'" : "mod '" + owner + "' has no " + word + " with the id '" + id + "'")
                    + RegistryMerger.ElsewhereHint(_registry, mod, key, attribute, kinds);
            }

            // A message about an entry: at its pool, or for an entry written in a slot at
            // the slot's owner, whose pool the author never named.
            private void EntryMessage(bool error, PoolDef pool, PoolEntry entry, string text)
            {
                string kind = pool.Generated ? pool.OwnerKind : DefinitionBuilder.PoolKind;
                // An extension's entry is in another mod's pool, which its author named with the mod id.
                string id = pool.Generated ? pool.OwnerId : ContentIds.Shown(pool.Key, entry.Mod);
                text = (pool.Generated ? pool.SlotLabel + ": " : "") + "entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "'" + text;
                if (error)
                    _log.Error(entry.Mod, entry.File, kind, id, text);
                else
                    _log.Warning(entry.Mod, entry.File, kind, id, text);
            }

            // --- taking definitions out -----------------------------------------------

            private void RemoveStructure(StructureDef structure, string reason = null)
            {
                if (!_registry.Structures.Remove(structure.Key))
                    return;
                _disabled[structure.Key] = reason;
                _registry.TakenOut++;
            }

            private void RemovePool(PoolDef pool)
            {
                if (!_registry.Pools.Remove(pool.Key))
                    return;
                if (pool.Generated)
                    return;

                _disabled[pool.Key] = null;
                _registry.TakenOut++;

                // Another mod's extension goes with the pool; that mod is told.
                var told = new HashSet<string>();
                foreach (PoolEntry entry in pool.Entries)
                {
                    if (entry.Mod != pool.Mod && told.Add(entry.Mod))
                        _log.Warning(entry.Mod, entry.File, DefinitionBuilder.PoolKind, pool.Key,
                            "this mod's extension is skipped: the pool of mod '" + pool.Mod + "' it adds to is not used (see its error)");
                }
            }

            private void RemoveTheme(ThemeDef theme)
            {
                if (!_registry.Themes.Remove(theme.Key))
                    return;
                _registry.TakenOut++;

                var told = new HashSet<string>();
                foreach (SlotDef slot in theme.Slots)
                {
                    if (slot.Mod != theme.Mod && told.Add(slot.Mod))
                        _log.Warning(slot.Mod, slot.File, DefinitionBuilder.ThemeKind, theme.Key,
                            "this mod's extension is skipped: the theme of mod '" + theme.Mod + "' it adds to is not used (see its error)");
                }
            }

            // "'A', 'B' and 3 more" for a long list.
            private static string Names(List<string> names)
            {
                if (names.Count <= NamesInAMessage)
                    return string.Join(", ", names);
                return string.Join(", ", names.GetRange(0, NamesInAMessage)) + " and " + (names.Count - NamesInAMessage) + " more";
            }
        }
    }
}
