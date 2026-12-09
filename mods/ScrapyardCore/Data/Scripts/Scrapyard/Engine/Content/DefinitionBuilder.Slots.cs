using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    // Slots, their placements, and themes.
    public static partial class DefinitionBuilder
    {
        private const float MaxAngle = 360;

        // Always returns the slot. One that is written wrongly is marked Invalid, after an
        // error: whether its owner can do without it depends on Required, which may come
        // from a profile.
        private static RawSlot Slot(ModContent content, SlotXml xml, Where owner, string label, string generatedPoolId, bool isAnchor, string path, ContentLog log)
        {
            string which = label + ": ";
            // A name the schema doesn't have, on the slot or in its placement or conditions.
            bool ok = !HasUnknownName(content, owner.File, path);

            bool profileRead = xml.Profile == null || ValueParser.Reference(xml.Profile, which + "Profile", owner, log);
            ok &= profileRead;
            var slot = new RawSlot
            {
                Profile = profileRead ? xml.Profile : null,
                Label = label,
                IsAnchor = isAnchor,
                Def = new SlotDef { Mod = content.Id, File = owner.File },
            };

            if (xml.Ref != null && xml.Entries.Count > 0)
            {
                log.Error(owner, which + "has both Ref=\"" + xml.Ref + "\" and <Entry> elements; a slot names a pool or lists its own entries");
                ok = false;
                DefineStructuresIn(content, xml.Entries, null, label + " of " + owner.Kind.ToLowerInvariant() + " '" + owner.Id + "'", owner.File, path, log);
            }
            else if (xml.Ref != null)
            {
                if (ValueParser.Reference(xml.Ref, which + "Ref", owner, log))
                    slot.Def.Ref = ContentIds.Qualify(xml.Ref, content.Id);
                else
                    ok = false;
            }
            else if (xml.Entries.Count > 0)
            {
                // The entries become a pool of their own, so that a slot always has one Ref.
                var pool = new PoolDef { Id = generatedPoolId, Mod = content.Id, File = owner.File, HadEntries = true, SlotLabel = label, OwnerKind = owner.Kind, OwnerId = owner.Id };
                string inlineIn = label + " of " + owner.Kind.ToLowerInvariant() + " '" + owner.Id + "'";
                var seen = new HashSet<string>();
                for (int i = 0; i < xml.Entries.Count; i++)
                {
                    PoolEntry entry = Entry(content, xml.Entries[i], which + "entry " + (i + 1) + ": ", null, inlineIn, owner, path + "/Entry[" + i + "]", log);
                    if (entry == null)
                    {
                        pool.LostEntries = true;
                        continue;
                    }

                    if (!seen.Add(entry.Ref))
                        log.Warning(owner, which + "'" + ContentIds.Shown(entry.Ref, content.Id) + "' is listed more than once; use Weight to make an entry more likely");
                    pool.Entries.Add(entry);
                }

                // The pool goes where the slot goes: it reaches the registry only with it.
                slot.Def.OwnPool = pool;
                slot.Def.Ref = pool.Key;
            }
            else
            {
                // A mistyped Ref is reported as the unknown name it is.
                if (!MistypedAt(content, owner.File, path))
                    log.Error(owner, which + "needs a Ref (a pool or a structure) or <Entry> elements");
                ok = false;
            }

            ok &= SlotValues(xml, which, owner, log, out slot.Values);
            // Unreadable, or not stated while the profile that may state it can't be read.
            slot.RequiredUnsure = xml.Required != null ? slot.Values.Required == null : !profileRead;
            ok &= Conditions(xml.Conditions, which, owner, log, out slot.Def.Conditions);

            slot.Invalid = !ok;
            return slot;
        }

        // False after an error. True with a null placement when none is written.
        private static bool Placement(SlotValuesXml xml, string which, Where at, ContentLog log, out Placement placement)
        {
            placement = null;
            int written = (xml.Scatter != null ? 1 : 0) + (xml.Pinned != null ? 1 : 0) + (xml.Line != null ? 1 : 0);
            if (written > 1)
            {
                log.Error(at, which + "has more than one placement; write one of <Scatter>, <Pinned> and <Line>");
                return false;
            }

            if (xml.Scatter != null)
                placement = Scatter(xml.Scatter, which + "<Scatter> ", at, log);
            else if (xml.Pinned != null)
                placement = Pinned(xml.Pinned, which + "<Pinned> ", at, log);
            else if (xml.Line != null)
                placement = Line(xml.Line, which + "<Line> ", at, log);
            else
                return true;

            return placement != null;
        }

        private static ScatterPlacement Scatter(ScatterXml xml, string which, Where at, ContentLog log)
        {
            var scatter = new ScatterPlacement();
            bool ok = true;

            if (xml.Distance == null)
            {
                log.Error(at, which + "needs a Distance, such as Distance=\"5-10\"");
                ok = false;
            }
            else
            {
                ok &= ValueParser.Distance(xml.Distance, which + "Distance", at, log, out scatter.Distance);
            }

            ok &= Heading(xml.Yaw, xml.FaceParent, which, at, log, out scatter.Yaw, out scatter.FaceParent);
            return ok ? scatter : null;
        }

        private static PinnedPlacement Pinned(PinnedXml xml, string which, Where at, ContentLog log)
        {
            var pinned = new PinnedPlacement();
            bool ok = true;

            // Everything else is read by it, so with OnGround unreadable nothing more can be said.
            if (xml.OnGround != null && !ValueParser.Bool(xml.OnGround, which + "OnGround", at, log, out pinned.OnGround))
                return null;

            // On the ground only the horizontal part is used, so y may be left out. One that
            // is written is dropped here, so that nothing later can use it by accident.
            ok &= ValueParser.Vector(xml.Offset, which + "Offset", at, log, out pinned.Offset, pinned.OnGround);
            if (pinned.OnGround)
                pinned.Offset.Y = 0;

            if (pinned.OnGround)
            {
                if (xml.Forward != null || xml.Up != null)
                {
                    log.Error(at, which + "with OnGround the piece stands upright by gravity, so <Forward> and <Up> don't apply; turn it with Yaw");
                    ok = false;
                }

                if (xml.Yaw != null)
                    ok &= ValueParser.Float(xml.Yaw, which + "Yaw", -MaxAngle, MaxAngle, at, log, out pinned.Yaw);
            }
            else
            {
                if (xml.Yaw != null)
                {
                    log.Error(at, which + "Yaw applies with OnGround only; turn a pinned piece with <Forward> and <Up>");
                    ok = false;
                }

                if (xml.Forward != null || xml.Up != null)
                {
                    Vector3 up;
                    Vector3 forward;
                    if (ValueParser.Directions(xml.Up, xml.Forward, at, log, out up, out forward, which))
                    {
                        pinned.Up = up;
                        pinned.Forward = forward;
                    }
                    else
                    {
                        ok = false;
                    }
                }
            }

            return ok ? pinned : null;
        }

        private static LinePlacement Line(LineXml xml, string which, Where at, ContentLog log)
        {
            var line = new LinePlacement();
            bool ok = true;

            if (xml.Distance != null && xml.Offset != null)
            {
                log.Error(at, which + "has both a Distance and an <Offset>; the first piece is placed by one or the other");
                ok = false;
            }
            else if (xml.Distance != null)
            {
                line.Distance = Stated<FloatRange>(ValueParser.Distance, xml.Distance, which + "Distance", at, log, ref ok);
            }
            else if (xml.Offset != null)
            {
                Vector3 offset;
                if (ValueParser.Vector(xml.Offset, which + "Offset", at, log, out offset, true))
                    line.Offset = new Vector3(offset.X, 0, offset.Z);
                else
                    ok = false;
            }

            ok &= Heading(xml.Yaw, xml.FaceParent, which, at, log, out line.Yaw, out line.FaceParent);

            if (xml.Direction != null)
                ok &= ValueParser.Float(xml.Direction, which + "Direction", -MaxAngle, MaxAngle, at, log, out line.Direction);

            if (xml.Gap != null)
                ok &= ValueParser.Distance(xml.Gap, which + "Gap", at, log, out line.Gap);

            return ok ? line : null;
        }

        // Yaw and FaceParent, of which a piece can have one.
        private static bool Heading(string yawText, string faceParentText, string which, Where at, ContentLog log, out float? yaw, out bool faceParent)
        {
            faceParent = false;
            bool ok = true;
            yaw = Number(yawText, which + "Yaw", -MaxAngle, MaxAngle, at, log, ref ok);

            if (faceParentText != null)
                ok &= ValueParser.Bool(faceParentText, which + "FaceParent", at, log, out faceParent);

            if (yaw != null && faceParent)
            {
                log.Error(at, which + "has both Yaw and FaceParent; a piece faces one way");
                ok = false;
            }

            return ok;
        }

        private static void AddTheme(ModContent content, ThemeXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.Theme, xml.Id);
            bool extend;
            bool modeRead = Mode(xml.Mode, at, log, out extend);
            if (!HasId(content, xml.Id, at, path, log, extend))
            {
                if (xml.Anchor != null)
                    DefineStructuresIn(content, xml.Anchor.Entries, null, "the anchor of a theme without an id", file, path + "/Anchor[0]", log);
                DefineStructuresIn(content, xml.Slots, file, path, log);
                return;
            }

            var theme = new RawTheme { Id = xml.Id, File = file, Extend = extend, Def = new ThemeDef { Id = xml.Id, Mod = content.Id, File = file } };
            bool ok = modeRead;
            if (!theme.Extend)
                content.Wrote(Kinds.Theme, xml.Id, file);
            ok &= !HasUnknownName(content, file, path);

            // A mod may extend one theme from several places; the number keeps the ids of
            // the pools made for their slots apart.
            string mark = ThemeSlotMark;
            if (theme.Extend)
            {
                int extensions;
                content.ThemeExtensions.TryGetValue(xml.Id, out extensions);
                content.ThemeExtensions[xml.Id] = extensions + 1;
                mark += "extension" + (extensions + 1) + "-";

                var settings = new List<string>();
                if (xml.Weight != null) settings.Add("Weight");
                if (xml.Owner != null) settings.Add("Owner");
                if (xml.Loot != null) settings.Add("Loot");
                if (xml.Anchor != null) settings.Add("<Anchor>");
                if (xml.Conditions != null) settings.Add("<Conditions>");

                // With the Mode unreadable there is one error already, and no telling what is allowed.
                if (settings.Count > 0 && modeRead)
                {
                    log.Error(at, string.Join(", ", settings) + " can't be set by an extension; " + (settings.Count == 1 ? "it belongs" : "they belong")
                        + " to the theme that is extended. An extension only adds slots, and this one is not used");
                    ok = false;
                }
                else if (ok && xml.Slots.Count == 0)
                {
                    log.Warning(at, "this extension has no slots, so it adds nothing");
                }
            }
            else
            {
                if (xml.Weight != null)
                    ok &= ValueParser.Weight(xml.Weight, "Weight", at, log, out theme.Def.Weight);

                if (xml.Owner != null)
                {
                    theme.Owner = Owner(xml.Owner, at, log);
                    ok &= theme.Owner != null;
                }

                if (xml.Loot != null)
                {
                    // An empty text states "no loot in this theme".
                    if (xml.Loot.Length == 0 || ValueParser.Reference(xml.Loot, "Loot", at, log))
                        theme.Loot = xml.Loot;
                    else
                        ok = false;
                }

                ok &= Conditions(xml.Conditions, "", at, log, out theme.Conditions);

                if (xml.Anchor == null)
                {
                    log.Error(at, "a theme needs an <Anchor>: the pool or structure for its central piece");
                    ok = false;
                }
            }

            // Structures written in the slots are defined even when the theme is rejected.
            if (xml.Anchor != null)
                theme.Anchor = Slot(content, xml.Anchor, at, "anchor", GeneratedPoolId(xml.Id, mark) + "anchor", true, path + "/Anchor[0]", log);

            for (int i = 0; i < xml.Slots.Count; i++)
            {
                RawSlot slot = Slot(content, xml.Slots[i], at, "slot " + (i + 1), GeneratedPoolId(xml.Id, mark) + "slot" + (i + 1), false,
                    path + "/Slot[" + i + "]", log);
                // One name per <Theme Mode="Extend"> for another mod's theme: its slots stand
                // or fall together. What a mod adds to its own theme counts as written in it.
                if (theme.Extend && ContentIds.ModOf(ContentIds.Qualify(xml.Id, content.Id)) != content.Id)
                    slot.Def.Extension = ContentIds.Key(content.Id, GeneratedPoolId(xml.Id, mark));
                theme.Slots.Add(slot);
            }

            // A theme can't do without its anchor; the anchor's own error is already logged.
            if (!theme.Extend && theme.Anchor != null && theme.Anchor.Invalid)
                ok = false;

            if (!ok)
            {
                // A wrong extension is not a wrong theme: the theme it adds to may be fine.
                if (theme.Extend)
                    content.RejectedUnnamed++;
                else
                    content.Reject(Kinds.Theme, theme.Id);
                return;
            }

            content.Themes.Add(theme);
        }

        private static bool Mode(string text, Where at, ContentLog log, out bool extend)
        {
            extend = text == "Extend";
            if (text == null || extend)
                return true;

            // Mode is only ever written to extend, so that is what the rest is read as:
            // no message about an anchor the element was never meant to have.
            extend = true;
            log.Error(at, "Mode=\"" + text + "\": the only Mode is Extend, which adds to another definition; without a Mode this is a definition of its own. As written it is not used");
            return false;
        }
    }
}
