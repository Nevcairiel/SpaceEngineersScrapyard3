using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // The values an item, a profile or the mod defaults state, and the profiles and defaults themselves.
    public static partial class DefinitionBuilder
    {
        private const float MaxSlopeDegrees = 90;

        // What is written is parsed; what isn't stays null. False after an error.
        private static bool StructureValues(StructureValuesXml xml, Where at, ContentLog log, out StructureValues values)
        {
            values = new StructureValues();
            bool ok = true;
            values.GroundOffset = Number(xml.GroundOffset, "GroundOffset", float.MinValue, float.MaxValue, at, log, ref ok);
            values.MaxSlope = Number(xml.MaxSlope, "MaxSlope", 0, MaxSlopeDegrees, at, log, ref ok);
            values.MaxHeightVariation = Number(xml.MaxHeightVariation, "MaxHeightVariation", 0, float.MaxValue, at, log, ref ok);

            if (xml.Processing != null)
            {
                values.Processing = new System.Collections.Generic.List<string>(ValueParser.IdList(xml.Processing));
                foreach (string id in values.Processing)
                    ok &= ValueParser.Reference(id, "Processing", at, log);
            }

            if (xml.Loot != null)
            {
                // An empty text states "no loot here".
                if (xml.Loot.Length == 0 || ValueParser.Reference(xml.Loot, "Loot", at, log))
                    values.Loot = xml.Loot;
                else
                    ok = false;
            }

            return ok;
        }

        private delegate bool Parse<T>(string text, string name, Where at, ContentLog log, out T value);

        // What an attribute states: null when it isn't written. Null after an error too,
        // which also clears ok.
        private static T? Stated<T>(Parse<T> parse, string text, string name, Where at, ContentLog log, ref bool ok)
            where T : struct
        {
            T value;
            if (text == null)
                return null;
            if (parse(text, name, at, log, out value))
                return value;

            ok = false;
            return null;
        }

        // The same for a number from min to max.
        private static float? Number(string text, string name, float min, float max, Where at, ContentLog log, ref bool ok)
        {
            float value;
            if (text == null)
                return null;
            if (ValueParser.Float(text, name, min, max, at, log, out value))
                return value;

            ok = false;
            return null;
        }

        private static bool SlotValues(SlotValuesXml xml, string which, Where at, ContentLog log, out SlotValues values)
        {
            values = new SlotValues();
            bool ok = true;

            values.Count = Stated<IntRange>(ValueParser.Count, xml.Count, which + "Count", at, log, ref ok);
            values.Chance = Stated<float>(ValueParser.Chance, xml.Chance, which + "Chance", at, log, ref ok);
            values.Spacing = Number(xml.Spacing, which + "Spacing", 0, float.MaxValue, at, log, ref ok);
            values.Required = Stated<bool>(ValueParser.Bool, xml.Required, which + "Required", at, log, ref ok);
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
            if (!StructureValues(xml, at, log, out values) | HasUnknownName(content, file, path))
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

            if (xml.Owner != null)
            {
                defaults.Owner = Owner(xml.Owner, at, log);
                ok &= defaults.Owner != null;
            }

            defaults.Spacing = Number(xml.Spacing, "Spacing", 0, float.MaxValue, at, log, ref ok);
            ok &= Conditions(xml.Conditions, "", at, log, out defaults.Conditions);
            return ok;
        }

        // A faction tag, or null after an error.
        private static string Owner(string text, Where at, ContentLog log)
        {
            if (text.Length > 0 && text.Trim() == text)
                return text;

            log.Error(at, "Owner=\"" + text + "\": expected a faction tag, such as SCRAP");
            return null;
        }
    }
}
