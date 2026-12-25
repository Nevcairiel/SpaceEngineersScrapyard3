using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Content
{
    // Slots, their placements, and themes.
    public static partial class DefinitionBuilder
    {
        // Always returns the slot. One that is written wrongly is marked Invalid, after an
        // error: whether its owner can do without it depends on Required, which may come
        // from a profile.
        private static RawSlot Slot(ModContent content, SlotXml xml, Where owner, string label, string generatedPoolId, bool isAnchor, string path, ContentLog log)
        {
            string which = label + ": ";
            string inlineIn = label + " of " + owner.Kind.ToLowerInvariant() + " '" + owner.Id + "'";
            // A name the schema doesn't have, on the slot or in its placement or conditions.
            bool ok = !HasUnknownName(content, owner.File, path);

            string profile;
            bool profileRead = Fields.Profile.TryRead(xml.Profile, owner, log, out profile, which);
            ok &= profileRead;
            var slot = new RawSlot
            {
                Profile = profile,
                Label = label,
                IsAnchor = isAnchor,
                Def = new SlotDef { Mod = content.Id, File = owner.File },
            };

            if (xml.Ref != null && xml.Entries.Count > 0)
            {
                log.Error(owner, which + "has both Ref=\"" + xml.Ref + "\" and <Entry> elements; a slot names a pool or lists its own entries");
                ok = false;
                DefineStructuresIn(content, xml.Entries, null, inlineIn, owner.File, path, log);
            }
            else if (xml.Ref != null)
            {
                string reference = Fields.Ref.Read(xml.Ref, owner, log, ref ok, which);
                if (reference != null) slot.Def.Ref = ContentIds.Qualify(reference, content.Id);
            }
            else if (xml.Entries.Count > 0)
            {
                // The entries become a pool of their own, so that a slot always has one Ref.
                var pool = new PoolDef { Id = generatedPoolId, Mod = content.Id, File = owner.File, SlotLabel = label, OwnerKind = owner.Kind, OwnerId = owner.Id };
                AddEntries(content, xml.Entries, pool, which, null, inlineIn, owner, path, log);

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

            LeaveOutMistypedPlacements(content, owner.File, path, xml);
            ok &= SlotValues(xml, which, owner, log, out slot.Values);
            // Unreadable, or not stated while the profile that may state it can't be read.
            slot.RequiredUnsure = xml.Required != null ? slot.Values.Required == null : !profileRead;
            ok &= Conditions(xml.Conditions, which, owner, log, out slot.Def.Conditions);

            slot.Invalid = !ok;
            return slot;
        }

        // A placement with a name the schema doesn't have is not read: the unknown name is
        // the error, and what seems to be missing in it may be there under that name.
        private static void LeaveOutMistypedPlacements(ModContent content, string file, string path, SlotValuesXml xml)
        {
            if (HasUnknownName(content, file, path + "/Scatter[0]"))
                xml.Scatter = null;
            if (HasUnknownName(content, file, path + "/Pinned[0]"))
                xml.Pinned = null;
            if (HasUnknownName(content, file, path + "/Line[0]"))
                xml.Line = null;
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
            var scatter = new ScatterPlacement { HasFaceParent = xml.FaceParent != null };
            bool ok = Fields.ScatterDistance.TryRead(xml.Distance, at, log, out scatter.Distance, which);
            List<float> yaws = Fields.Yaws.Read(xml.Yaw, at, log, ref ok, which);
            if (yaws != null)
                scatter.Yaw = yaws[0];
            scatter.Yaws = Several(yaws);
            scatter.FaceParent = Fields.FaceParent.Read(xml.FaceParent, at, log, ref ok, which);
            if (ok && scatter.Distance.Max > ContentRules.ScatterWarning)
                log.Warning(at, which + "Distance=\"" + xml.Distance + "\" exceeds " + ContentRules.ScatterWarning
                    + " m between footprints. Check the units. The value is used as written.");
            return ok ? scatter : null;
        }

        internal static PinnedPlacement Pinned(PinnedXml xml, string which, Where at, ContentLog log)
        {
            var pinned = new PinnedPlacement { HasOnGround = xml.OnGround != null, HasYaw = xml.Yaw != null };
            bool ok = true;

            // Everything else is read by it, so with OnGround unreadable nothing more can be said.
            if (!Fields.OnGround.TryRead(xml.OnGround, at, log, out pinned.OnGround, which))
                return null;

            // On the ground only the horizontal part is used, so y may be left out. One that
            // is written is dropped here, so that nothing later can use it by accident.
            ok &= ValueParser.Vector(ContentRules.PinnedOffset, xml.Offset, which + "Offset", at, log, out pinned.Offset, pinned.OnGround);
            if (pinned.OnGround)
            {
                pinned.Offset.Y = 0;
                if (xml.Forward != null || xml.Up != null)
                {
                    log.Error(at, which + "with OnGround the piece stands upright by gravity, so <Forward> and <Up> don't apply; turn it with Yaw");
                    ok = false;
                }

                List<float> yaws = Fields.Yaws.Read(xml.Yaw, at, log, ref ok, which);
                if (yaws != null)
                    pinned.Yaw = yaws[0];
                pinned.Yaws = Several(yaws);
            }
            else if (xml.Yaw != null)
            {
                if (xml.Forward != null || xml.Up != null)
                {
                    log.Error(at, which + "use either Yaw or the pair <Forward> and <Up>. Remove one form of rotation");
                    return null;
                }
                List<float> yaws;
                if (!Fields.Yaws.TryRead(xml.Yaw, at, log, out yaws, which))
                    return null;
                pinned.Yaw = yaws[0];
                pinned.Yaws = Several(yaws);
                pinned.Up = Vector3.Up;
                pinned.Forward = OrientationPick.YawForward(pinned.Yaw);
            }
            else
            {
                ok &= ValueParser.Directions(xml.Up, xml.Forward, at, log, out pinned.Up, out pinned.Forward, which);
            }

            return ok ? pinned : null;
        }

        private static LinePlacement Line(LineXml xml, string which, Where at, ContentLog log)
        {
            var line = new LinePlacement { HasDirection = xml.Direction != null, HasGap = xml.Gap != null,
                HasFaceParent = xml.FaceParent != null };
            bool ok = true;

            if (xml.Distance != null && xml.Offset != null)
            {
                log.Error(at, which + "has both a Distance and an <Offset>; the first piece is placed by one or the other");
                ok = false;
            }
            else if (xml.Distance != null)
            {
                line.Distance = Fields.Distance.Read(xml.Distance, at, log, ref ok, which);
            }
            else if (xml.Offset != null)
            {
                Vector3 offset;
                if (ValueParser.Vector(ContentRules.LineOffset, xml.Offset, which + "Offset", at, log, out offset))
                    line.Offset = new Vector3(offset.X, 0, offset.Z);
                else
                    ok = false;
            }

            // One only, also for a piece that faces its parent: it sets the heading of the whole line.
            line.Yaw = Fields.HeadingYaw.Read(xml.Yaw, at, log, ref ok, which);
            line.FaceParent = Fields.FaceParent.Read(xml.FaceParent, at, log, ref ok, which);

            line.Direction = Fields.Direction.Read(xml.Direction, at, log, ref ok, which);
            line.Gap = Fields.Gap.Read(xml.Gap, at, log, ref ok, which);
            return ok ? line : null;
        }

        // What a piece has to draw from; one yaw is no choice.
        private static List<float> Several(List<float> yaws)
        {
            return yaws != null && yaws.Count > 1 ? yaws : null;
        }

        private static void AddTheme(ModContent content, ThemeXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.Theme, xml.Id);
            bool extend;
            bool modeRead = Fields.Mode.TryRead(xml.Mode, at, log, out extend);
            if (!HasId(content, xml.Id, at, path, log, extend ? Fields.Target : Fields.Id))
            {
                if (xml.Anchor != null)
                    DefineStructuresIn(content, xml.Anchor.Entries, null, "the anchor of a theme without an id", file, path + "/Anchor[0]", log);
                DefineStructuresIn(content, xml.Slots, file, path, log);
                return;
            }

            var theme = new RawTheme { Id = xml.Id, File = file, Extend = extend, Def = new ThemeDef { Id = xml.Id, Mod = content.Id, File = file } };
            if (extend) content.Extensions.Add(theme.Def);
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
                if (xml.Signal != null) settings.Add("<Signal>");

                // With the Mode unreadable there is one error already, and no telling what is allowed.
                if (settings.Count > 0 && modeRead)
                {
                    log.Error(at, string.Join(", ", settings) + " can't be set by an extension; " + (settings.Count == 1 ? "it belongs" : "they belong")
                        + " to the theme that is extended. An extension only adds slots, and this one is not used");
                    ok = false;
                }
                else if (ok && xml.Slots.Count == 0)
                {
                    var warning = log.Warning(at, "this extension has no slots, so it adds nothing");
                    warning.EmptyExtension = true;
                    warning.Detail = "This extension leaves the theme unchanged because it has no <Slot> elements.";
                    warning.Remedy = "Add a <Slot> inside the <Theme> element or remove the empty extension.";
                }
            }
            else
            {
                theme.Def.ExplicitWeight = xml.Weight != null;
                theme.Def.Weight = Fields.Weight.Read(xml.Weight, at, log, ref ok);
                theme.Owner = Fields.Owner.Read(xml.Owner, at, log, ref ok);
                theme.Loot = Fields.Loot.Read(xml.Loot, at, log, ref ok);
                theme.Signal = ReadSignal(content, xml.Signal, at, path, log);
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
    }
}
