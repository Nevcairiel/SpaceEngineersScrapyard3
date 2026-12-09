using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // The values an item, a profile or the mod defaults state, and the profiles and defaults themselves.
    public static partial class DefinitionBuilder
    {
        public const string StructureProfileKind = "StructureProfile";
        public const string SlotProfileKind = "SlotProfile";
        public const string DefaultsKind = "Defaults";

        private const float MaxSlopeDegrees = 90;

        // What is written is parsed; what isn't stays null. False after an error.
        private static bool StructureValues(StructureValuesXml xml, Where at, ContentLog log, out StructureValues values)
        {
            values = new StructureValues();
            return StructureValues(xml.GroundOffset, xml.MaxSlope, xml.MaxHeightVariation, xml.Processing, xml.Loot, at, log, values);
        }

        private static bool StructureValues(string groundOffset, string maxSlope, string maxHeightVariation, string processing, string loot,
            Where at, ContentLog log, StructureValues values)
        {
            bool ok = true;
            float number;

            if (groundOffset != null)
            {
                if (ValueParser.Float(groundOffset, "GroundOffset", float.MinValue, float.MaxValue, at, log, out number))
                    values.GroundOffset = number;
                else
                    ok = false;
            }

            if (maxSlope != null)
            {
                if (ValueParser.Float(maxSlope, "MaxSlope", 0, MaxSlopeDegrees, at, log, out number))
                    values.MaxSlope = number;
                else
                    ok = false;
            }

            if (maxHeightVariation != null)
            {
                if (ValueParser.Float(maxHeightVariation, "MaxHeightVariation", 0, float.MaxValue, at, log, out number))
                    values.MaxHeightVariation = number;
                else
                    ok = false;
            }

            if (processing != null)
            {
                values.Processing = new System.Collections.Generic.List<string>(ValueParser.IdList(processing));
                foreach (string id in values.Processing)
                    ok &= ValueParser.Reference(id, "Processing", at, log);
            }

            if (loot != null)
            {
                // An empty text states "no loot here".
                if (loot.Length == 0 || ValueParser.Reference(loot, "Loot", at, log))
                    values.Loot = loot;
                else
                    ok = false;
            }

            return ok;
        }

        private static bool SlotValues(SlotValuesXml xml, string which, Where at, ContentLog log, out SlotValues values)
        {
            values = new SlotValues();
            bool ok = true;

            if (xml.Count != null)
            {
                IntRange count;
                if (ValueParser.Count(xml.Count, which + "Count", at, log, out count))
                    values.Count = count;
                else
                    ok = false;
            }

            if (xml.Chance != null)
            {
                float chance;
                if (ValueParser.Chance(xml.Chance, which + "Chance", at, log, out chance))
                    values.Chance = chance;
                else
                    ok = false;
            }

            if (xml.Spacing != null)
            {
                float spacing;
                if (ValueParser.Float(xml.Spacing, which + "Spacing", 0, float.MaxValue, at, log, out spacing))
                    values.Spacing = spacing;
                else
                    ok = false;
            }

            if (xml.Required != null)
            {
                bool required;
                if (ValueParser.Bool(xml.Required, which + "Required", at, log, out required))
                {
                    values.Required = required;
                }
                else
                {
                    // The author wrote something about it, so the slot is taken as one its
                    // owner can't do without, not as an optional one.
                    values.Required = true;
                    ok = false;
                }
            }

            ok &= Placement(xml, which, at, log, out values.Placement);
            return ok;
        }

        private static void AddStructureProfile(ModContent content, StructureProfileXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, StructureProfileKind, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
            {
                content.RejectedWithoutId++;
                return;
            }
            content.Wrote(StructureProfileKind, xml.Id, file);

            StructureValues values;
            if (!StructureValues(xml, at, log, out values) | HasUnknownName(content, file, path))
            {
                content.Reject(StructureProfileKind, xml.Id);
                return;
            }

            content.StructureProfiles.Add(new Profile<StructureValues> { Id = xml.Id, File = file, Values = values });
        }

        private static void AddSlotProfile(ModContent content, SlotProfileXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, SlotProfileKind, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
            {
                content.RejectedWithoutId++;
                return;
            }
            content.Wrote(SlotProfileKind, xml.Id, file);

            SlotValues values;
            if (!SlotValues(xml, "", at, log, out values) | HasUnknownName(content, file, path))
            {
                content.Reject(SlotProfileKind, xml.Id);
                return;
            }

            content.SlotProfiles.Add(new Profile<SlotValues> { Id = xml.Id, File = file, Values = values });
        }

        // False when a default is written wrongly; each mistake has its own error. The caller
        // then leaves the whole mod out: using a built-in value instead would change nearly
        // every item of the mod without the author having asked for it.
        private static bool ReadDefaults(ModContent content, DefaultsXml xml, string file, ContentLog log)
        {
            var at = new Where(content.Id, file, DefaultsKind, null);
            var defaults = content.Defaults;

            bool ok = !HasUnknownName(content, file, "Defaults[0]");
            ok &= StructureValues(xml.GroundOffset, xml.MaxSlope, xml.MaxHeightVariation, xml.Processing, xml.Loot, at, log, defaults.Structure);

            if (xml.Owner != null)
            {
                defaults.Owner = Owner(xml.Owner, at, log);
                ok &= defaults.Owner != null;
            }

            if (xml.Spacing != null)
            {
                float spacing;
                if (ValueParser.Float(xml.Spacing, "Spacing", 0, float.MaxValue, at, log, out spacing))
                    defaults.Spacing = spacing;
                else
                    ok = false;
            }

            ok &= Conditions(xml.Conditions, "", at, log, out defaults.Conditions);
            return ok;
        }

        // A faction tag, or null after an error.
        private static string Owner(string text, Where at, ContentLog log)
        {
            if (text.Length > 0 && text.Trim() == text)
                return text;

            log.Error(at.Mod, at.File, at.Kind, at.Id, "Owner=\"" + text + "\": expected a faction tag, such as SCRAP");
            return null;
        }
    }
}
