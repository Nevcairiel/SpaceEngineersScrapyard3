using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content.Schema
{
    /// <summary>Bindings used both at the DTO read site and where its XML context is documented.</summary>
    public static class Fields
    {
        public static Field<float> Number(string name, ValueRule rule, float fallback = 0, Presence? use = null)
        {
            return new Field<float>(name, rule, ValueParser.Describe(rule),
                (string raw, out float value, out string reason) =>
                {
                    reason = null;
                    return ValueParser.Float(raw, rule, out value);
                }, fallback, use);
        }

        public static Field<T> Choice<T>(string name, ChoiceRule<T> rule, T fallback = default(T),
            string inherit = null, bool text = false, string failure = null, T invalid = default(T))
        {
            return new Field<T>(name, rule, rule.Description,
                (string raw, out T value, out string reason) =>
                {
                    reason = null;
                    return rule.TryRead(raw, out value);
                }, fallback, text: text, inherit: inherit, failure: failure, invalid: invalid);
        }

        private static Field<string> Text(string name, TextRule rule, string expected, Presence? use = null,
            string missing = null, string remedy = null, string suffix = null, bool text = false, string failure = null)
        {
            return new Field<string>(name, rule, expected,
                (string raw, out string value, out string reason) =>
                {
                    reason = null;
                    value = raw;
                    return rule.Accepts(raw);
                }, use: use, text: text, missing: missing, remedy: remedy, suffix: suffix, failure: failure);
        }

        // Bind omission at declaration time. Absent candidates stay null until profile resolution.
        private static Field<T?> Candidate<T>(Field<T> source) where T : struct
        {
            return new Field<T?>(source.Name, source.Rule, source.Expected,
                (string raw, out T? value, out string reason) =>
                {
                    T parsed;
                    bool valid = source.Parse(raw, out parsed, out reason);
                    value = parsed;
                    return valid;
                }, inherit: source.Inherit);
        }

        private const string ModCharacters = "letters, digits, '_' and '-'";
        private const string Local = "a name without '/' or ',' and without spaces at the start or end";
        private const string Qualified = ", or ModId/Id for one from another mod, without ',' and without spaces at the start or end";
        private const string Reference = "an id" + Qualified;
        private const string Metres = "a number or a range such as 5-10, without spaces";

        public static readonly Field<string> Version = Choice("SchemaVersion", ContentRules.Version,
            failure: "this engine reads SchemaVersion=\"" + ContentRules.Version.Description + "\" only. This mod's content is not used");
        public static readonly Field<string> ModId = Text("Id", ContentRules.ModId, "letters without accents, digits, '_' and '-'",
            failure: "the manifest needs an Id made of " + ModCharacters);
        public static readonly Field<string> File = Text("File", ContentRules.Path, "a path", text: true, remedy: "an empty <File> entry");
        public static readonly Field<string> Id = Text("Id", ContentRules.Id, Local);
        public static readonly Field<string> StructureId = Text("Id", ContentRules.Id, Local, Presence.Optional);
        public static readonly Field<string> Target = Text("Id", ContentRules.RequiredReference, "the id of what to add to" + Qualified);
        public static readonly Field<string> Prefab = Text("Prefab", ContentRules.Nonempty, "a prefab name", remedy: "a structure needs a Prefab");
        // Even a misspelt Mode signals an extension. Do not diagnose it as a new definition.
        public static readonly Field<bool> Mode = Choice("Mode", ContentRules.Mode, invalid: true,
            failure: "the only Mode is " + ContentRules.Mode.Description + ", which adds to another definition; without a Mode this is a definition of its own. As written it is not used");
        public static readonly Field<string> Owner = Text("Owner", ContentRules.Owner, "a faction tag, such as SCRAP");
        public static readonly Field<string> Ref = Text("Ref", ContentRules.Reference, Reference);
        public static readonly Field<string> Profile = Text("Profile", ContentRules.Reference, Reference);
        public static readonly Field<string> PoolProfile = Text("Profile", ContentRules.Reference, Reference,
            suffix: ". The structures written in this pool without a Profile of their own are not used");
        public static readonly ReferenceList Processing = new ReferenceList("Processing", ContentRules.References, Reference);
        public static readonly Field<string> Loot = Text("Loot", ContentRules.Loot, Reference);

        public static readonly Field<float?> GroundOffset = Candidate(Number("GroundOffset", ContentRules.Number));
        public static readonly Field<float?> MaxSlope = Candidate(Number("MaxSlope", ContentRules.Slope));
        public static readonly Field<float?> MaxHeightVariation = Candidate(Number("MaxHeightVariation", ContentRules.Nonnegative));
        public static readonly Field<float?> Spacing = Candidate(Number("Spacing", ContentRules.Nonnegative));
        public static readonly Field<float> Weight = Number("Weight", ContentRules.Weight, ContentDefaults.Weight);
        public static readonly Field<float> NothingWeight = Number("NothingWeight", ContentRules.Weight, ContentDefaults.NothingWeight);
        public static readonly Field<float> Chance = Number("Chance", ContentRules.Probability, ContentDefaults.Chance);
        public static readonly Field<float?> Fraction = Candidate(Number("Fraction", ContentRules.Probability));
        public static readonly Field<float> Yaw = Number("Yaw", ContentRules.Angle);
        public static readonly Field<List<float>> Yaws = new Field<List<float>>("Yaw", ContentRules.Angles,
            "one or more numbers from -360 to 360, with spaces between them",
            (string raw, out List<float> value, out string reason) =>
            {
                reason = null;
                return ValueParser.Floats(raw, ContentRules.Angles, out value);
            });
        public static readonly Field<float> Roll = Number("Roll", ContentRules.Angle);
        public static readonly Field<float> Pitch = Number("Pitch", ContentRules.Angle);
        public static readonly Field<float> PoseYaw = Number("Yaw", ContentRules.Angle);
        public static readonly Field<float> Direction = Number("Direction", ContentRules.Angle);
        public static readonly Field<bool?> Required = Candidate(Choice("Required", ContentRules.Boolean));
        public static readonly Field<bool?> Poses = Candidate(Choice("Poses", ContentRules.Boolean));
        public static readonly Field<bool> ForceStatic = Choice("ForceStatic", ContentRules.Boolean);
        public static readonly Field<bool> FaceParent = Choice("FaceParent", ContentRules.Boolean);
        public static readonly Field<bool> OnGround = Choice("OnGround", ContentRules.Boolean);
        public static readonly Field<IntRange> Count = new Field<IntRange>("Count", ContentRules.Count,
            "a whole number or a range such as 3-4, without spaces", ValueParser.Count, ContentDefaults.SinglePiece);
        public static readonly Field<FloatRange> Gap = new Field<FloatRange>("Gap", ContentRules.Distance, Metres, ValueParser.Distance);
        public static readonly Field<FloatRange?> Distance = Candidate(new Field<FloatRange>("Distance", ContentRules.Distance, Metres, ValueParser.Distance));
        public static readonly Field<FloatRange> ScatterDistance = new Field<FloatRange>("Distance", ContentRules.ScatterDistance, Metres,
            ValueParser.Distance, missing: "needs a Distance, such as Distance=\"5-10\"");

        public static readonly Field<IntRange?> OptionalCount = Candidate(Count);
        public static readonly Field<float?> SlotChance = Candidate(Chance);
        public static readonly Field<float?> HeadingYaw = Candidate(Yaw);

        public static readonly Field<AtmosphereRule> Atmosphere = Choice("Atmosphere", ContentRules.Atmosphere, text: true);
        public static readonly Field<string> Container = Text("Container", ContentRules.Nonempty, "a name",
            remedy: "needs a Container: the id of a container type definition");
        public static readonly Field<string> BlockType = Text("Type", ContentRules.Nonempty, "a name",
            remedy: "a <Block> needs a Type, such as CargoContainer");
        public static readonly Field<string> From = Text("From", ContentRules.RequiredReference, Reference,
            missing: "needs From: the id of a datapad set");
        public static readonly Field<string> Title = Text("Title", ContentRules.Title, "a title",
            remedy: "needs a Title: the datapad's name in the inventory");

        public static readonly Field<bool?> Enabled = Candidate(Choice("Enabled", ContentRules.Boolean, inherit: "setting"));
        public static readonly Field<string> Label = new Field<string>("Label", ContentRules.Label,
            "one line of text without tabs or invisible characters, at most "
                + DefinitionBuilder.MaxLabelBytes + " bytes",
            (string raw, out string value, out string reason) =>
            {
                reason = null;
                value = DefinitionBuilder.SignalLabel(raw);
                return value != null;
            }, inherit: "label");
        public static readonly Field<int?> Colour = Candidate(new Field<int>("Colour", ContentRules.Colour, "# and six digits from 0-9 and A-F, two each for red, green and blue",
            (string raw, out int value, out string reason) =>
            {
                reason = null;
                value = 0;
                return ContentRules.Colour.Accepts(raw)
                    && int.TryParse(raw.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
            }, inherit: "colour"));
    }
}
