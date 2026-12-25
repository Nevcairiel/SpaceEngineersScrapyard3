using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    // What can only be checked with the prefabs measured: pinned slots and loot.
    public static partial class ContentValidator
    {
        private sealed partial class Validation
        {
            private const string WhyNoStaticPiece = "A pinned piece touches no terrain, and the game doesn't keep such a grid static; "
                + "a static piece beside its parent is pinned with OnGround=\"true\"";

            // --- pinned slots and static grids ----------------------------------------

            // A plain pinned slot places fully dynamic pieces only. What the slot's own mod
            // wrote costs the slot; what another mod added to a pool the slot draws from
            // costs that entry. So neither the order the mods are loaded in nor the order
            // of the files changes what stays.
            //
            // First the slots that structures and themes have of their own: one that is
            // Required takes its owner with it, and what named that owner goes after it.
            public void CheckOwnPinnedSlots()
            {
                if (DropPinnedSlotsThatPlaceStatic(false))
                    DropDeadReferences();
            }

            // Then, with the themes that stay known, the slots other mods added to them, and
            // last the entries other mods added to pools.
            public void CheckAddedPinnedSlotsAndEntries()
            {
                DropPinnedSlotsThatPlaceStatic(true);
                foreach (var pinned in PlainPinnedSlots())
                    DropExtensionEntriesThatLeadToStatic(pinned.Key, pinned.Value);
            }

            private bool DropPinnedSlotsThatPlaceStatic(bool addedByOtherMods)
            {
                // Everything is found before anything is taken out: one slot's owner going must not hide another slot's mistake.
                var found = new List<KeyValuePair<KeyValuePair<Definition, SlotDef>, string>>();
                foreach (var pinned in PlainPinnedSlots())
                {
                    if ((pinned.Value.Extension != null) != addedByOtherMods)
                        continue;

                    string structure = StaticFrom(pinned.Value.Ref);
                    if (structure != null)
                        found.Add(new KeyValuePair<KeyValuePair<Definition, SlotDef>, string>(pinned, structure));
                }

                foreach (var one in found)
                    DropPinnedSlot(one.Key.Key, one.Key.Value, one.Value);
                return found.Count > 0;
            }

            // Every pinned slot without OnGround, with what it belongs to, by that one's key.
            private List<KeyValuePair<Definition, SlotDef>> PlainPinnedSlots()
            {
                var owners = new List<Definition>();
                owners.AddRange(_registry.Structures.Values);
                owners.AddRange(_registry.Themes.Values);

                // A structure and a theme may have one key.
                owners.Sort((a, b) => a.Key != b.Key ? string.CompareOrdinal(a.Key, b.Key) : string.CompareOrdinal(a.Kind, b.Kind));

                var slots = new List<KeyValuePair<Definition, SlotDef>>();
                foreach (Definition owner in owners)
                {
                    var structure = owner as StructureDef;
                    foreach (SlotDef slot in structure != null ? structure.Slots : ((ThemeDef)owner).Slots)
                    {
                        var placement = slot.Placement as PinnedPlacement;
                        if (placement != null && !placement.OnGround)
                            slots.Add(new KeyValuePair<Definition, SlotDef>(owner, slot));
                    }
                }

                return slots;
            }

            // The first structure with a static grid that drawing from the given key can
            // give, leaving aside what other mods added; null when there is none.
            private string StaticFrom(string start)
            {
                foreach (StructureDef structure in StructuresFrom(start, false))
                {
                    if (structure.Piece.HasStatic)
                        return structure.Key;
                }

                return null;
            }

            // Every structure that drawing from the given key can give, nearest first.
            // Entries with a weight of 0 are never picked.
            private List<StructureDef> StructuresFrom(string start, bool followExtensions)
            {
                var found = new List<StructureDef>();
                var seen = new HashSet<string> { start };
                var open = new Queue<string>();
                open.Enqueue(start);
                while (open.Count > 0)
                {
                    string key = open.Dequeue();
                    StructureDef structure;
                    PoolDef pool;
                    if (_registry.Structures.TryGetValue(key, out structure))
                    {
                        found.Add(structure);
                    }
                    else if (_registry.Pools.TryGetValue(key, out pool))
                    {
                        foreach (PoolEntry entry in pool.Entries)
                        {
                            if (entry.Weight > 0 && (followExtensions || !entry.Extension) && seen.Add(entry.Ref))
                                open.Enqueue(entry.Ref);
                        }
                    }
                }

                return found;
            }

            private void DropPinnedSlot(Definition owner, SlotDef slot, string structure)
            {
                var theme = owner as ThemeDef;
                bool extension = slot.Extension != null;
                string cost = !slot.Required ? "The slot is not used"
                    : extension ? "So this extension of the theme is not used; the theme itself stays"
                    : "So this " + owner.Kind.ToLowerInvariant() + " is not used either";

                _log.Error(new Where(slot.Mod, slot.File, owner.Kind, ContentIds.Shown(owner.Key, slot.Mod)),
                    "the " + (slot.Required ? "Required " : "") + "pinned slot for " + SlotTarget(slot) + " can place structure '" + ContentIds.Shown(structure, slot.Mod)
                    + "', which has a static grid. " + WhyNoStaticPiece + ". " + cost);

                if (!slot.Required)
                {
                    RemoveSlotPools(slot);
                    (theme != null ? theme.Slots : ((StructureDef)owner).Slots).Remove(slot);
                }
                else if (extension)
                {
                    // Once for the extension, however many of its slots are wrong.
                    List<SlotDef> gone = theme.Slots.FindAll(s => s.Extension == slot.Extension);
                    foreach (SlotDef other in gone)
                    {
                        RemoveSlotPools(other);
                        theme.Slots.Remove(other);
                    }

                    if (gone.Count > 0)
                    {
                        _registry.TakenOut++;
                        ForgetExtension(theme, slot);
                    }
                }
                else if (theme != null && _registry.Themes.ContainsKey(theme.Key))
                {
                    RemoveTheme(theme);
                }
                else if (theme == null && _registry.Structures.ContainsKey(owner.Key))
                {
                    RemoveStructure((StructureDef)owner);
                }
            }

            // The slot's own content gives nothing static; what does now came with another
            // mod's entry. On each way there, the entry nearest the static structure is the
            // one that brought it in, and it is left out at its own mod.
            private void DropExtensionEntriesThatLeadToStatic(Definition owner, SlotDef slot)
            {
                var seen = new HashSet<string> { slot.Ref };
                var open = new Queue<string>();
                open.Enqueue(slot.Ref);
                while (open.Count > 0)
                {
                    PoolDef pool;
                    if (!_registry.Pools.TryGetValue(open.Dequeue(), out pool))
                        continue;

                    foreach (PoolEntry entry in new List<PoolEntry>(pool.Entries))
                    {
                        if (entry.Weight <= 0)
                            continue;

                        string structure = entry.Extension ? StaticFrom(entry.Ref) : null;
                        if (structure == null)
                        {
                            if (seen.Add(entry.Ref))
                                open.Enqueue(entry.Ref);
                            continue;
                        }

                        _log.Error(entry.Mod, entry.File, Kinds.Pool, ContentIds.Shown(pool.Key, entry.Mod),
                            "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: a pinned slot of " + owner.Kind.ToLowerInvariant() + " '"
                            + ContentIds.Shown(owner.Key, entry.Mod) + "' can draw from this pool, and the entry "
                            + (structure == entry.Ref ? "is a structure with a static grid" : "leads to structure '" + ContentIds.Shown(structure, entry.Mod) + "', which has a static grid")
                            + ". " + WhyNoStaticPiece);
                        pool.Entries.Remove(entry);
                    }
                }
            }

            // --- pinned offsets -------------------------------------------------------

            // An offset far from the parent is most likely a wrong sign or a swapped axis.
            public void WarnPinnedOffsetsFarOutside()
            {
                foreach (var pinned in PlainPinnedSlots())
                {
                    SlotDef slot = pinned.Value;
                    Vector3 offset = ((PinnedPlacement)slot.Placement).Offset;
                    var theme = pinned.Key as ThemeDef;
                    List<StructureDef> parents = theme == null ? new List<StructureDef> { (StructureDef)pinned.Key } : StructuresFrom(theme.Anchor.Ref, true);

                    // For a theme: only when it is so whatever the anchor turns out to be.
                    bool asBuilt = theme == null || !theme.Anchor.Poses, poses = theme == null || theme.Anchor.Poses;
                    if (parents.Count == 0 || !parents.TrueForAll(parent => FarOutside(parent, asBuilt, poses, offset)))
                        continue;

                    _log.Warning(new Where(slot.Mod, slot.File, pinned.Key.Kind, ContentIds.Shown(pinned.Key.Key, slot.Mod)),
                        "the pinned slot for " + SlotTarget(slot) + ": its Offset puts the piece far outside "
                        + (theme == null ? "this structure" : parents.Count == 1 ? "the anchor's structure" : "every structure the anchor can be")
                        + ". Check its signs and its axes: y is up and -z is forward");
                }
            }

            // Whether it is so however the parent can lie: as built, in each of its poses, or both
            // for one that a slot can give either way. Without poses it is always as built.
            private static bool FarOutside(StructureDef parent, bool asBuilt, bool poses, Vector3 offset)
            {
                if ((asBuilt || parent.Poses.Count == 0) && !FarOutside(parent.Piece, offset))
                    return false;
                return !poses || parent.Poses.TrueForAll(pose => FarOutside(pose.Structure.Piece, offset));
            }

            // Outside the parent's box, measured and written together, grown on every side by its longest side.
            private static bool FarOutside(PieceMeasure parent, Vector3 offset)
            {
                BoundingBox box = BoundingBox.CreateMerged(parent.Box, parent.MeasuredBox);
                Vector3 size = box.Max - box.Min;
                box.Inflate(Math.Max(size.X, Math.Max(size.Y, size.Z)));
                return box.Contains(offset) == ContainmentType.Disjoint;
            }

            // --- loot and processing against the game ---------------------------------

            // A rule whose container type the game doesn't have, or has without items, would
            // fill nothing: it is left out.
            public void CheckContainerTypes(IGameData game)
            {
                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    foreach (LootRule rule in new List<LootRule>(set.Rules))
                    {
                        ContainerTypeState state = game.ContainerType(rule.Container);
                        if (state == ContainerTypeState.WithItems)
                            continue;

                        string container = "rule " + rule.Number + ": Container=\"" + rule.Container + "\": ";
                        _log.Error(set.At, container + (state == ContainerTypeState.Missing
                            ? "the game has no container type with this name. The rule is left out"
                            : "the game's container type with this name holds no items, so the rule would fill nothing. The rule is left out"));
                        set.Rules.Remove(rule);
                    }
                }
            }

            // A block type the game doesn't know matches nothing. It may be a block mod's
            // that isn't loaded, so the rule stays as it is.
            public void WarnUnknownBlockTypes(IGameData game)
            {
                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    foreach (LootRule rule in set.Rules)
                    {
                        foreach (BlockMatch block in rule.Blocks)
                        {
                            if (!game.HasBlockType(block.Type, block.Subtype))
                                _log.Warning(set.At, "rule " + rule.Number + ": " + UnknownBlock("Block", block.Type, block.Subtype));
                        }
                    }
                }

                foreach (ProcessingRuleSet set in _registry.ProcessingRuleSets.Values)
                {
                    WarnUnknownBlockTypes(game, set, "RemoveBlocks", set.RemoveBlocks);
                    WarnUnknownBlockTypes(game, set, "ClearInventories", set.ClearInventories);
                }
            }

            // Each kind of rule is numbered on its own. A rule with a name only, or with no
            // part at all, names no block type.
            private void WarnUnknownBlockTypes(IGameData game, ProcessingRuleSet set, string element, IEnumerable<BlockSelector> rules)
            {
                int number = 0;
                foreach (BlockSelector rule in rules)
                {
                    number++;
                    if ((rule.Type != null || rule.Subtype != null) && !game.HasBlockType(rule.Type, rule.Subtype))
                        _log.Warning(set.At, "rule " + number + ": " + UnknownBlock(element, rule.Type, rule.Subtype));
                }
            }

            private static string UnknownBlock(string element, string type, string subtype)
            {
                return "<" + element + (type == null ? "" : " Type=\"" + type + "\"") + (subtype == null ? "" : " Subtype=\"" + subtype + "\"")
                    + ">: the game has no such block, so this matches nothing. A block mod may be missing";
            }

            // A loot rule none of whose blocks is in any structure that can get the set is
            // most likely a mistyped subtype. Not said where an error may have taken out the
            // structure the rule was written for.
            public void WarnLootThatFillsNothing(IGameData game)
            {
                HashSet<string> unsure = ModsWithErrors();

                // A structure gets its own set or its profile's; one without takes the loot of
                // the theme it is spawned in, or, in a cluster spawned without a theme, that of
                // the Defaults of the anchor's mod.
                var users = new Dictionary<string, List<StructureDef>>();
                foreach (StructureDef structure in _registry.Structures.Values)
                {
                    if (!string.IsNullOrEmpty(structure.Loot))
                        GetsLoot(users, structure.Loot, structure);
                }

                foreach (ThemeDef theme in _registry.Themes.Values)
                {
                    if (theme.Loot == null)
                        continue;
                    foreach (StructureDef structure in StructuresOf(theme))
                    {
                        if (structure.Loot == null)
                            GetsLoot(users, theme.Loot, structure);
                    }
                }

                // A structure can be spawned alone, as the anchor of its own cluster, when its
                // mod's Defaults name the Owner such a cluster belongs to (/sy structure).
                foreach (StructureDef anchor in _registry.Structures.Values)
                {
                    if (anchor.DefaultLoot == null || !CanSpawnAlone(anchor))
                        continue;
                    foreach (StructureDef structure in StructuresWith(anchor))
                    {
                        if (structure.Loot == null)
                            GetsLoot(users, anchor.DefaultLoot, structure);
                    }
                }

                foreach (LootRuleSet set in _registry.LootRuleSets.Values)
                {
                    // A set nothing can get has its own warning.
                    List<StructureDef> structures;
                    if (unsure.Contains(set.Mod) || !users.TryGetValue(set.Key, out structures) || structures.Exists(s => unsure.Contains(s.Mod)))
                        continue;

                    foreach (LootRule rule in set.Rules)
                    {
                        // An unknown block type has its own warning, which says why nothing matches.
                        if (rule.Blocks.Count == 0 || rule.Blocks.Exists(b => !game.HasBlockType(b.Type, b.Subtype))
                            || structures.Exists(s => s.Piece.BlockTypes.Exists(have => rule.Blocks.Exists(b => Matches(b, have)))))
                            continue;

                        _log.Warning(set.At, "rule " + rule.Number + ": none of the structures that can get this loot has a block the rule names, once processing has removed what it removes. "
                            + "So the rule fills nothing; check the Type and Subtype of its blocks");
                    }
                }
            }

            private static void GetsLoot(Dictionary<string, List<StructureDef>> users, string set, StructureDef structure)
            {
                List<StructureDef> structures;
                if (!users.TryGetValue(set, out structures))
                    users[set] = structures = new List<StructureDef>();
                if (!structures.Contains(structure))
                    structures.Add(structure);
            }

            // Every structure a cluster of the theme can hold: what its anchor and slots can
            // give, and what the slots of those structures can give.
            private List<StructureDef> StructuresOf(ThemeDef theme)
            {
                var open = new Queue<SlotDef>();
                open.Enqueue(theme.Anchor);
                foreach (SlotDef slot in theme.Slots)
                    open.Enqueue(slot);
                return StructuresReached(new List<StructureDef>(), open);
            }

            // Every structure a cluster with this anchor and no theme can hold: the anchor,
            // what its slots can give, and what the slots of those structures can give.
            private List<StructureDef> StructuresWith(StructureDef anchor)
            {
                var open = new Queue<SlotDef>(anchor.Slots);
                return StructuresReached(new List<StructureDef> { anchor }, open);
            }

            // Without an Owner in its mod's Defaults, /sy structure refuses it.
            private bool CanSpawnAlone(StructureDef structure)
            {
                ModContent mod;
                return _registry.Known.TryGetValue(structure.Mod, out mod) && mod != null && mod.Defaults.Owner != null;
            }

            // found, with every structure the open slots can give added, and in turn what the
            // slots of those structures can give. A slot that never places anything gives nothing.
            private List<StructureDef> StructuresReached(List<StructureDef> found, Queue<SlotDef> open)
            {
                while (open.Count > 0)
                {
                    SlotDef slot = open.Dequeue();
                    if (slot.Count.Max < 1 || slot.Chance <= 0)
                        continue;

                    foreach (StructureDef structure in StructuresFrom(slot.Ref, true))
                    {
                        if (found.Contains(structure))
                            continue;
                        found.Add(structure);
                        foreach (SlotDef next in structure.Slots)
                            open.Enqueue(next);
                    }
                }

                return found;
            }

            // have: "Type/Subtype", as a measure lists it.
            private static bool Matches(BlockMatch block, string have)
            {
                string type = BlockRemoval.TypeName(block.Type);
                return block.Subtype == null
                    ? have.StartsWith(type + "/", StringComparison.Ordinal)
                    : string.Equals(have, type + "/" + block.Subtype, StringComparison.Ordinal);
            }
        }
    }
}
