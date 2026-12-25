using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // The values an item, a profile or the mod defaults state, and the profiles and defaults themselves.
    public static partial class DefinitionBuilder
    {
        // What is written is parsed; what isn't stays null. False after an error.
        private static bool StructureValues(StructureValuesXml xml, Where at, ContentLog log, out StructureValues values)
        {
            values = new StructureValues();
            bool ok = true;
            values.GroundOffset = Fields.GroundOffset.Read(xml.GroundOffset, at, log, ref ok);
            values.MaxSlope = Fields.MaxSlope.Read(xml.MaxSlope, at, log, ref ok);
            values.MaxHeightVariation = Fields.MaxHeightVariation.Read(xml.MaxHeightVariation, at, log, ref ok);
            values.Processing = Fields.Processing.Read(xml.Processing, at, log, ref ok);
            values.Loot = Fields.Loot.Read(xml.Loot, at, log, ref ok);
            return ok;
        }

        private static bool SlotValues(SlotValuesXml xml, string which, Where at, ContentLog log, out SlotValues values)
        {
            values = new SlotValues();
            bool ok = true;
            values.Count = Fields.OptionalCount.Read(xml.Count, at, log, ref ok, which);
            values.Chance = Fields.SlotChance.Read(xml.Chance, at, log, ref ok, which);
            values.Spacing = Fields.Spacing.Read(xml.Spacing, at, log, ref ok, which);
            values.Required = Fields.Required.Read(xml.Required, at, log, ref ok, which);
            values.Poses = Fields.Poses.Read(xml.Poses, at, log, ref ok, which);
            ok &= Placement(xml, which, at, log, out values.Placement);
            return ok;
        }

        private static void AddStructureProfile(ModContent content, StructureProfileXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.StructureProfile, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
                return;

            content.Wrote(Kinds.StructureProfile, xml.Id, file);

            StructureValues values;
            if (!StructureValues(xml, at, log, out values) | !Poses(xml.Poses, at, log, out values.Poses) | HasUnknownName(content, file, path))
            {
                content.Reject(Kinds.StructureProfile, xml.Id);
                return;
            }

            content.StructureProfiles.Add(new Profile<StructureValues> { Id = xml.Id, Mod = content.Id, File = file, Values = values });
        }

        private static void AddSlotProfile(ModContent content, SlotProfileXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.SlotProfile, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
                return;

            content.Wrote(Kinds.SlotProfile, xml.Id, file);

            SlotValues values;
            LeaveOutMistypedPlacements(content, file, path, xml);
            if (!SlotValues(xml, "", at, log, out values) | HasUnknownName(content, file, path))
            {
                content.Reject(Kinds.SlotProfile, xml.Id);
                return;
            }

            content.SlotProfiles.Add(new Profile<SlotValues> { Id = xml.Id, Mod = content.Id, File = file, Values = values });
        }

        // False when a default is written wrongly; each mistake has its own error. The caller
        // then leaves the whole mod out: using a built-in value instead would change nearly
        // every item of the mod without the author having asked for it.
        private static bool ReadDefaults(ModContent content, DefaultsXml xml, string file, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.Defaults, null);
            var defaults = content.Defaults;

            bool ok = !HasUnknownName(content, file, "Defaults[0]");
            defaults.Signal = ReadSignal(content, xml.Signal, at, "Defaults[0]", log);
            ok &= StructureValues(xml, at, log, out defaults.Structure);

            defaults.Owner = Fields.Owner.Read(xml.Owner, at, log, ref ok);
            defaults.Spacing = Fields.Spacing.Read(xml.Spacing, at, log, ref ok);
            ok &= Conditions(xml.Conditions, "", at, log, out defaults.Conditions);
            return ok;
        }
    }
}
