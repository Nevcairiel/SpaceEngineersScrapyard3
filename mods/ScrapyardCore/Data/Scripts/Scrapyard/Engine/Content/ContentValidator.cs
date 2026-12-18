using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;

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

        public static void Run(ContentRegistry registry, IGameData game, float staticBurial = StaticBurial)
        {
            var run = new Validation(registry);
            run.WarnUnreferenced();
            run.WarnConditionsThatNeverHold();
            run.CheckDatapadSets();
            run.CheckLootAndProcessing();

            // After the processing sets are known to be there: what they remove is not measured.
            run.MeasureStructures(game, staticBurial);
            run.CheckContainerTypes(game);

            run.CheckCycles();

            // The anchor check looks at the pools as they end up, so dead references go first.
            run.NeedWhatSkippedExtensionsName();
            run.DropDeadReferences();

            // Before the anchors: a theme that goes for its own pinned slot costs no
            // extension an entry. What other mods added is looked at when the themes are settled.
            run.CheckOwnPinnedSlots();
            run.CheckAnchorsAlwaysGiveAPiece();
            run.CheckAddedPinnedSlotsAndEntries();

            // Last, when it is known which pools and themes stay: what an extension of one
            // that goes had wrong need not be said, and one that loses a part is told that
            // its target stays.
            run.DropDeadExtensionEntries();
            run.DropDeadExtensionSlots();
            run.RemoveUnusedSlotPools();
            run.WarnEntriesNoThemeCanUse();
            run.WarnWhatNeverDoesAnything();
            run.EmitStructureWarnings();
            run.WarnPinnedOffsetsFarOutside();
            run.WarnUnknownBlockTypes(game);
            run.WarnLootThatFillsNothing(game);
            run.EmitUnreferenced();
        }

        private sealed partial class Validation
        {
            private readonly ContentRegistry _registry;
            private readonly ContentLog _log;

            // Structures and pools this run took out.
            private readonly HashSet<string> _disabled = new HashSet<string>();

            // Structures and pools this run took out for nothing but a mod that isn't there,
            // with that mod: a reference to one of them is part of the one error about the mod.
            private readonly Dictionary<string, string> _goneFor = new Dictionary<string, string>();

            // Pools that lost an entry here to a mod that isn't there, with that mod. One
            // lost to an error is noted at the pool (PoolDef.LostEntries).
            private readonly Dictionary<string, string> _lostToAMod = new Dictionary<string, string>();

            // Structures whose error has already said that the pool entries for them go too:
            // the structure's key and the mod that error was logged at, as "key\nmod".
            private readonly HashSet<string> _told = new HashSet<string>();

            private readonly List<KeyValuePair<Where, string>> _unreferenced = new List<KeyValuePair<Where, string>>();

            public Validation(ContentRegistry registry)
            {
                _registry = registry;
                _log = registry.Log;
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
            //
            // Which way is found first depends on the order of the entries. So all cuts are
            // made before any is said, and one in a pool the anchor no longer reaches goes
            // back without a word: it only led to "nothing" through an entry that is gone.
            // What follows a cut entry on its way holds no extension entry, so it still
            // leads there; only whether the anchor reaches its pool can change.
            private void DropExtensionEntriesThatLeadToNothing(ThemeDef theme)
            {
                var cuts = new List<KeyValuePair<PoolDef, PoolEntry>>();
                var nothings = new List<PoolDef>();
                var places = new List<int>();
                while (true)
                {
                    var path = new List<KeyValuePair<PoolDef, PoolEntry>>();
                    PoolDef nothing = NothingPoolFrom(theme.Anchor.Ref, true, path);
                    if (nothing == null)
                        break;

                    KeyValuePair<PoolDef, PoolEntry> last = path.FindLast(step => step.Value.Extension);
                    cuts.Add(last);
                    nothings.Add(nothing);
                    places.Add(last.Key.Entries.IndexOf(last.Value));
                    last.Key.Entries.Remove(last.Value);
                }

                if (cuts.Count == 0)
                    return;

                // What the anchor still draws from, following entries as NothingPoolFrom does.
                var reached = new HashSet<string> { theme.Anchor.Ref };
                var open = new Queue<string>(reached);
                while (open.Count > 0)
                {
                    PoolDef pool;
                    if (!_registry.Pools.TryGetValue(open.Dequeue(), out pool))
                        continue;
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight > 0 && reached.Add(entry.Ref))
                            open.Enqueue(entry.Ref);
                    }
                }

                // Back in reverse, so that each goes to the place it was cut from. All cuts in
                // one pool go back or stay out together.
                var told = new bool[cuts.Count];
                for (int i = cuts.Count - 1; i >= 0; i--)
                {
                    told[i] = reached.Contains(cuts[i].Key.Key);
                    if (!told[i])
                        cuts[i].Key.Entries.Insert(places[i], cuts[i].Value);
                }

                for (int i = 0; i < cuts.Count; i++)
                {
                    if (!told[i])
                        continue;
                    PoolDef pool = cuts[i].Key;
                    PoolEntry entry = cuts[i].Value;
                    _log.Error(entry.Mod, entry.File, Kinds.Pool, ContentIds.Shown(pool.Key, entry.Mod),
                        "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: the anchor of theme '" + ContentIds.Shown(theme.Key, entry.Mod)
                        + "' draws from this pool, and the entry leads to pool '" + ContentIds.Shown(nothings[i].Key, entry.Mod) + "', which has a NothingWeight. An anchor must always give a piece, "
                        + "and any theme may use a pool for its anchor: what is added to another mod's pool must always give one");
                }
            }

            // --- references to what isn't there ---------------------------------------

            // Runs until nothing changes: taking one definition out can leave another
            // without something it needs. What another mod's extension added is left alone
            // here: it never decides whether a definition stays.
            public void DropDeadReferences()
            {
                bool changed = true;
                while (changed)
                {
                    changed = false;

                    foreach (PoolDef pool in new List<PoolDef>(_registry.Pools.Values))
                    {
                        foreach (PoolEntry entry in pool.Entries.FindAll(e => !e.Extension && !Exists(e.Ref)))
                        {
                            string lostTo = DropEntry(pool, entry);
                            // One with a Weight of 0 was never going to be picked: the pool is not empty for the mod alone.
                            if (lostTo != null && entry.Weight > 0)
                                _lostToAMod[pool.Key] = lostTo;
                            else
                                pool.LostEntries = true;
                            changed = true;
                        }

                        // A pool has to work on its own: whether it does must not depend on
                        // which other mods are loaded and add to it.
                        int own = 0;
                        bool ownWeight = false;
                        bool otherWeight = false;
                        foreach (PoolEntry entry in pool.Entries)
                        {
                            if (!entry.Extension)
                                own++;
                            if (entry.Weight > 0 && entry.Extension)
                                otherWeight = true;
                            else if (entry.Weight > 0)
                                ownWeight = true;
                        }

                        if (ownWeight)
                            continue;

                        // Empty for nothing but a mod that isn't there: the error about that mod covers it.
                        string lacked;
                        bool lostToAMod = _lostToAMod.TryGetValue(pool.Key, out lacked);
                        if (own == 0 && !pool.LostEntries && lostToAMod)
                            _goneFor[pool.Key] = lacked;
                        else if (!pool.Generated)
                            _log.Error(pool.At,
                                (own > 0 ? "has no entry with a Weight above 0" : pool.LostEntries || lostToAMod ? "none of its entries can be used" : "has no entries") + ", so it can never give a piece. It is not used"
                                + (otherWeight ? "; what other mods add to it doesn't count, a pool has to work on its own" : ""));
                        RemovePool(pool);
                        changed = true;
                    }

                    foreach (StructureDef structure in new List<StructureDef>(_registry.Structures.Values))
                    {
                        if (DropSlots(structure, structure.Slots, ref changed))
                            continue;

                        RemoveStructure(structure);
                        changed = true;
                    }

                    foreach (ThemeDef theme in new List<ThemeDef>(_registry.Themes.Values))
                    {
                        bool ok = true;
                        bool anchorError = false;
                        if (!Exists(theme.Anchor.Ref))
                        {
                            string needed = NeededMod(theme.Anchor.Ref, theme.Mod);
                            anchorError = needed == null;
                            if (needed != null)
                                Need(theme.Mod, needed, theme.At, "the anchor, " + SlotTarget(theme.Anchor), theme.Anchor.Ref);
                            else
                                _log.Error(theme.At,
                                    "the anchor can't be placed: " + MissingPiece(theme.Anchor.Ref, theme.Mod) + ". A theme can't do without its anchor, so it is not used");
                            ok = false;
                        }

                        // With the theme gone for an error at its anchor, its slots need no lines of
                        // their own. An anchor that only lacks a mod doesn't hide what else is wrong.
                        if (!anchorError)
                            ok &= DropSlots(theme, theme.Slots, ref changed);
                        if (ok)
                            continue;

                        RemoveTheme(theme);
                        changed = true;
                    }
                }
            }

            // An extension skipped because the mod of what it adds to isn't there is only a
            // warning as long as it names nothing else of that mod: a structure or pool of
            // that mod named in it is part of the error about the mod, as anywhere else.
            public void NeedWhatSkippedExtensionsName()
            {
                foreach (Definition extension in _registry.SkippedForAMod)
                {
                    string missing = ContentIds.ModOf(ContentIds.Qualify(extension.Id, extension.Mod));
                    var pool = extension as PoolDef;
                    if (pool != null)
                    {
                        foreach (PoolEntry entry in pool.Entries)
                            NeedOf(missing, entry.Mod, new Where(entry.Mod, entry.File, Kinds.Pool, extension.Id), "entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "'", entry.Ref);
                        continue;
                    }

                    foreach (SlotDef slot in ((ThemeDef)extension).Slots)
                    {
                        if (slot.OwnPool == null)
                            NeedOf(missing, slot.Mod, new Where(slot.Mod, slot.File, Kinds.Theme, extension.Id),
                                "the " + (slot.Required ? "Required " : "") + "slot for " + SlotTarget(slot), slot.Ref);
                        else
                        {
                            foreach (PoolEntry entry in slot.OwnPool.Entries)
                                NeedOf(missing, entry.Mod, EntryAt(slot.OwnPool, entry), EntryName(slot.OwnPool, entry), entry.Ref);
                        }
                    }
                }
            }

            private void NeedOf(string missing, string mod, Where at, string what, string key)
            {
                if (key != null && ContentIds.ModOf(key) == missing)
                    Need(mod, missing, at, what, key);
            }

            // Drops an entry that leads nowhere, and says so. Returns the mod that isn't there, when that is why.
            private string DropEntry(PoolDef pool, PoolEntry entry)
            {
                // What goes wrong for a pool made from a slot's entries is said at the slot.
                // Not said again to a mod that has the error about the structure itself.
                string needed = NeededMod(entry.Ref, entry.Mod);
                if (needed != null)
                    Need(entry.Mod, needed, EntryAt(pool, entry), EntryName(pool, entry), entry.Ref);
                else if (!_told.Contains(entry.Ref + "\n" + entry.Mod))
                    _log.Error(EntryAt(pool, entry), EntryName(pool, entry) + " is dropped: " + MissingPiece(entry.Ref, entry.Mod));
                pool.Entries.Remove(entry);
                return needed;
            }

            // The entries another mod's extension added to a pool that stays.
            public void DropDeadExtensionEntries()
            {
                foreach (PoolDef pool in _registry.Pools.Values)
                {
                    foreach (PoolEntry entry in pool.Entries.FindAll(e => e.Extension && !Exists(e.Ref)))
                        DropEntry(pool, entry);
                }
            }

            // Drops the owner's own slots that lead nowhere. False when a Required slot had
            // to go: the owner can't do without it.
            private bool DropSlots(Definition owner, List<SlotDef> slots, ref bool changed)
            {
                string ownerWord = owner.Kind.ToLowerInvariant();
                bool ok = true;
                bool ownError = false;
                string neededMod = null;
                foreach (SlotDef slot in slots.FindAll(s => s.Extension == null && !Exists(s.Ref)))
                {
                    string needed = SayDeadSlot(owner, slot, ownerWord + " is not used either");
                    if (slot.Required)
                    {
                        ok = false;
                        neededMod = needed ?? neededMod;
                        ownError |= needed == null;
                    }

                    slots.Remove(slot);
                    changed = true;
                }

                // Gone for nothing but a mod that isn't there: the error about that mod covers
                // it. Noted for a structure, which others refer to; a theme may have the same id.
                if (!ok && !ownError && owner is StructureDef)
                    _goneFor[owner.Key] = neededMod;
                return ok;
            }

            // Says that a slot leads nowhere. Returns the mod that isn't there, when that is why.
            // soThis: what follows from a Required slot, after "So this ".
            private string SayDeadSlot(Definition owner, SlotDef slot, string soThis)
            {
                // An extension's slot is in another mod's theme, which its author named with the mod id.
                var at = new Where(slot.Mod, slot.File, owner.Kind, ContentIds.Shown(owner.Key, slot.Mod));
                string needed = NeededMod(slot.Ref, slot.Mod);
                if (needed != null)
                    Need(slot.Mod, needed, at, "the " + (slot.Required ? "Required " : "") + "slot for " + SlotTarget(slot), slot.Ref);
                else if (slot.Required)
                    _log.Error(at, "the Required slot for " + SlotTarget(slot) + " can't be placed: " + MissingPiece(slot.Ref, slot.Mod) + ". So this " + soThis);
                else
                    _log.Error(at, "the slot for " + SlotTarget(slot) + " is dropped: " + MissingPiece(slot.Ref, slot.Mod));
                return needed;
            }

            // The slots another mod's extension added to a theme. Its mistake costs that
            // extension, not the theme it adds to: one Required slot that can't be placed
            // takes the slots of its <Theme Mode="Extend"> with it.
            public void DropDeadExtensionSlots()
            {
                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    var gone = new HashSet<string>();
                    foreach (SlotDef slot in theme.Slots.FindAll(s => s.Extension != null && !Exists(s.Ref)))
                    {
                        SayDeadSlot(theme, slot, "extension of the theme is not used; the theme itself stays");
                        if (!slot.Required)
                            theme.Slots.Remove(slot);
                        else if (gone.Add(slot.Extension))
                            ForgetExtension(theme, slot);
                    }

                    _registry.TakenOut += gone.Count;
                    theme.Slots.RemoveAll(s => s.Extension != null && gone.Contains(s.Extension));
                }
            }

            // An extension taken out as a whole no longer adds to its theme, so a later
            // RemoveTheme does not tell its mod again or count it again. The entries of one
            // mod's extensions in one file are alike, so any one of them will do. The
            // extension itself is no longer merged, which the inventory reports.
            private void ForgetExtension(ThemeDef theme, SlotDef slot)
            {
                int at = theme.ExtendedFrom.FindIndex(w => w.Mod == slot.Mod && w.File == slot.File);
                if (at >= 0)
                    theme.ExtendedFrom.RemoveAt(at);
                foreach (Definition extension in _registry.Known[slot.Mod].Extensions)
                {
                    var written = extension as ThemeDef;
                    if (written != null && written.Slots.Contains(slot))
                        written.ExtensionMerged = false;
                }
            }

            // A pool made from a slot's entries goes when its slot or the slot's owner went.
            public void RemoveUnusedSlotPools()
            {
                var used = new HashSet<string>();
                foreach (SlotDef slot in _registry.Slots())
                    used.Add(slot.Ref);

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

            private bool Exists(string key)
            {
                return _registry.Structures.ContainsKey(key) || _registry.Pools.ContainsKey(key);
            }

            // The mod that isn't there and is why this structure or pool isn't either: its
            // own mod, or one that is all it lacked. Null when it is gone for another reason.
            // forMod: the mod that refers to it. What another mod's definition lacked is
            // that mod's business, and this one is told that the definition is not used.
            private string NeededMod(string key, string forMod)
            {
                string needed = Missing.Mod(key, _registry.Known);
                if (needed != null)
                    return needed;
                return ContentIds.ModOf(key) == forMod ? LackedBy(key) : null;
            }

            // The mod that isn't there and is all this structure or pool of a mod that is there lacked.
            private string LackedBy(string key)
            {
                string needed;
                if (_goneFor.TryGetValue(key, out needed))
                    return needed;
                return _registry.Known[ContentIds.ModOf(key)].NeededBy(Kinds.Structure, ContentIds.IdOf(key));
            }

            // One error per mod and mod it needs, whatever needs it (see ModContent.Needs).
            // key: what the place names.
            private void Need(string mod, string neededMod, Where at, string what, string key)
            {
                _registry.Known[mod].Needs(neededMod, at, what, ContentIds.ModOf(key) == neededMod, _registry.Known, _log);
            }

            // Why a reference to a structure or pool, written in the given mod, leads nowhere.
            private string MissingPiece(string key, string mod)
            {
                if (ContentIds.IsGenerated(key))
                    return "none of its entries can be used";

                string lacked = LackedBy(key);
                if (lacked != null)
                    return "'" + ContentIds.Shown(key, mod) + "' is not used: it needs content of mod '" + lacked + "', " + Missing.ModState(lacked, _registry.Known);

                if (_disabled.Contains(key))
                    return "'" + ContentIds.Shown(key, mod) + "' is not used (see its error)";

                return _registry.WhyMissing(key, "structure or pool", mod, "Ref", Kinds.Structure, Kinds.Pool);
            }

            // A message about an entry is at its pool, or for an entry written in a slot at
            // the slot's owner, whose pool the author never named.
            private static Where EntryAt(PoolDef pool, PoolEntry entry)
            {
                // An extension's entry is in another mod's pool, which its author named with the mod id.
                return pool.Generated
                    ? new Where(entry.Mod, entry.File, pool.OwnerKind, pool.OwnerId)
                    : new Where(entry.Mod, entry.File, Kinds.Pool, ContentIds.Shown(pool.Key, entry.Mod));
            }

            private static string EntryName(PoolDef pool, PoolEntry entry)
            {
                return (pool.Generated ? pool.SlotLabel + ": " : "") + "entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "'";
            }

            // --- taking definitions out -----------------------------------------------

            private void RemoveStructure(StructureDef structure)
            {
                _registry.Structures.Remove(structure.Key);
                _disabled.Add(structure.Key);
                _registry.TakenOut++;
                foreach (SlotDef slot in structure.Slots)
                    RemoveSlotPools(slot);
            }

            private void RemovePool(PoolDef pool)
            {
                _registry.Pools.Remove(pool.Key);
                if (pool.Generated)
                    return;

                _disabled.Add(pool.Key);
                _registry.TakenOut++;

                // Another mod's extension goes with the pool; that mod is told.
                foreach (Where extension in pool.ExtendedFrom)
                    _registry.ExtensionGoesWith(extension, pool);
            }

            private void RemoveTheme(ThemeDef theme)
            {
                _registry.RemoveTheme(theme);
            }

            // A pool made from a slot's entries goes with the slot's owner: nothing more
            // is to be said about what is written in something that is not used.
            private void RemoveSlotPools(SlotDef slot)
            {
                if (slot.OwnPool != null)
                    _registry.Pools.Remove(slot.OwnPool.Key);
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
