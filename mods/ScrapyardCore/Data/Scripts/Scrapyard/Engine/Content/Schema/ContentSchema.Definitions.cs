using System.Globalization;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string ModLost = "An error in the manifest header or defaults excludes this mod's content.";
        private const string PieceLost = "An invalid structure is rejected along with entries that need it.";
        private const string ProfileLost = "An invalid profile cannot supply values to its users.";
        private const string IdRule = "Duplicate definitions of the same kind lose all copies.";
        private const string SharedId = " Pools and structures, including inline prefabs, share names within a mod. A collision removes both.";
        private const string OwnerRule = "Write a nonempty faction tag without surrounding whitespace.";
        private const string ThemeOnly = "Only on a theme definition. Extensions can add slots only.";
        private const string NoLoot = "An empty string suppresses inherited loot. A missing set leaves the piece without that loot.";
        private const string AnchorPool = "A non-line anchor cannot reach a pool with positive NothingWeight through positive-weight entries, even indirectly. "
            + "This removes the theme, or the offending entry if a foreign pool extension introduced the path. "
            + "An anchor line skips the nothing option on its first draw only. Later draws can leave gaps.";
        private const string WeightRule = "Zero disables selection and produces a warning.";

        private const string OneOfThem = "With several numbers each piece takes one, all as likely; one written twice counts twice.";
        private const string PoseOrder = "Applied in the order Roll, Pitch, Yaw about the level axes of the piece's frame.";

        private static string BooleanText(bool value) => value.ToString().ToLowerInvariant();
        private static string NumberText(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static void Documents()
        {
            var manifest = Element(null, ContentRules.Manifest, "Defines a content mod in " + ContentFileReader.ManifestPath + ".",
                "The loader skips mods without a manifest.", ModLost, Presence.Required,
                "The manifest supplies definitions first, followed by its listed files in order. World settings belong in world storage.");
            manifest.Field(Fields.Version, "Selects the supported content format.", "Required.");
            manifest.Field(Fields.ModId, "Qualifies local definitions and references.", "Required.",
                constraints: "The first mod with this Id wins.");
            Element(null, ContentRules.Content, "Groups definitions in one file listed by a manifest.",
                "Each listed file needs this root.", "The file is skipped.", Presence.Required);
            var file = Element(ContentRules.Manifest, "File", "Loads another ScrapyardContent document.",
                "Only inline definitions are read if no files are listed.", "A bad path or unreadable file is skipped.", repeatable: true);
            file.Field(Fields.File, "Path relative to the mod root.", "Required.",
                constraints: "Outer whitespace is trimmed. Stay inside the mod. A repeated path is read once.");
            var defaults = Element(ContentRules.Manifest, "Defaults", "Supplies fallback values to this mod's definitions.",
                "Use built-in behaviour. Themes must supply their own owner.", ModLost);
            defaults.Field(Fields.Owner, "Default faction tag for themes.", "Every theme must supply its own.", constraints: OwnerRule);
            Surface(defaults, true);
            defaults.Field(Fields.Spacing, "Minimum clearance for slots.", NumberText(ContentDefaults.Spacing) + ".", units: "m");
        }

        private static void Id(SchemaElement e)
        {
            e.Field(Fields.Id, "Names this definition.", "Required.", constraints: IdRule);
        }

        private static void Extend(SchemaElement e, string adds)
        {
            e.Field(Fields.Id, "Names the definition or extension target.", "Required.",
                constraints: IdRule + (e.Name == "Pool" ? SharedId : "") + " On an extension use " + Fields.Target.Expected + ".");
            e.Field(Fields.Mode, "Adds " + adds + " to an existing definition.", "Define a new one.",
                constraints: "Extensions keep the original definition's other settings.", invalid: "The extension is rejected. The target is unchanged.");
        }

        private static void Definitions(string root)
        {
            var profile = Element(root, "StructureProfile", "Reusable terrain, processing and loot settings.",
                "Structures can use their own values and mod defaults.", ProfileLost, repeatable: true);
            Id(profile);
            Surface(profile, false);
            var slotProfile = Element(root, "SlotProfile", "Reusable slot settings and at most one placement.",
                "Slots supply their own values.", ProfileLost, repeatable: true, exclusiveChildren: true);
            Id(slotProfile);
            SlotValues(slotProfile);

            var structure = Element(root, "Structure", "Defines a reusable piece from a game prefab.",
                "Pieces can also be defined inside entries.", PieceLost, repeatable: true);
            Structure(structure);
            var pool = Element(root, "Pool", "Groups weighted alternatives for a slot, anchor or entry.",
                "Reference a structure directly or write entries in the slot.", "An invalid pool or extension is discarded.", repeatable: true);
            Extend(pool, "entries");
            pool.Field(Fields.PoolProfile, "Structure profile for inline prefabs in this block without their own profile.",
                "No pool profile.", constraints: "Does not affect Ref entries.",
                invalid: "A malformed reference rejects the pool or extension and dependent inline structures. An unresolved valid name rejects only the inline structures relying on it. A pool still needs a usable entry.");
            pool.Field(Fields.NothingWeight, "Relative weight of choosing no piece.", NumberText(Fields.NothingWeight.Fallback) + ".",
                Presence.Conditional, "Forbidden on extensions. " + AnchorPool);

            var theme = Element(root, "Theme", "Groups an anchor and its surrounding slots into a cluster.",
                "No such cluster is available to the director.", "An invalid theme or extension is rejected.", repeatable: true);
            Extend(theme, "slots");
            theme.Field(Fields.Owner, "Faction tag for the cluster's grids.", "Use Defaults.Owner. Without either owner the theme is rejected.",
                Presence.Conditional, ThemeOnly + " " + OwnerRule);
            theme.Field(Fields.Weight, "Relative chance among eligible themes.", NumberText(Fields.Weight.Fallback) + ".",
                Presence.Conditional, ThemeOnly + " " + WeightRule);
            theme.Field(Fields.Loot, "Loot for pieces without their own choice.", "Use Defaults.Loot, then no loot.",
                Presence.Conditional, ThemeOnly + " " + NoLoot);
        }

        // These attributes describe a prefab even when written on an inline Entry.
        private static void PieceField(SchemaElement e, Field field, string purpose, string omission,
            string constraints = null, string units = null, Presence? use = null)
        {
            if (e.Name == "Entry")
            {
                use = Presence.Conditional;
                constraints = "Only with Prefab. Using this on a Ref entry drops the entry."
                    + (string.IsNullOrEmpty(constraints) ? "" : " " + constraints);
            }
            e.Field(field, purpose, omission, use, constraints, units: units);
        }

        private static void Surface(SchemaElement e, bool defaults)
        {
            string from = defaults ? "" : e.Name == "StructureProfile" ? "Use mod defaults, then "
                : "Use the selected profile, then mod defaults, then ";
            PieceField(e, Fields.GroundOffset, "Adjusts height from the highest ground below the footprint.", from + NumberText(ContentDefaults.GroundOffset) + ".",
                constraints: "Negative sinks a static piece. Positive lifts a dynamic one. The opposite sign has no effect.", units: "m");
            PieceField(e, Fields.MaxSlope, "Steepest fitted ground plane allowed.",
                from + NumberText(ContentDefaults.MaxSlope) + ".", units: "degrees");
            PieceField(e, Fields.MaxHeightVariation, "Largest allowed difference in ground height.",
                from + NumberText(ContentDefaults.MaxHeightVariation) + ".", units: "m");
            PieceField(e, Fields.Processing, "Processing sets to apply before measurement and spawning.",
                from + "no processing.", constraints: "Comma-separated. An empty list clears inheritance. Missing sets invalidate affected pieces.");
            string loot = defaults ? "No fallback loot." : (e.Name == "StructureProfile" ? "" : "Try the selected profile. ")
                + "Use theme loot or, without a theme, the anchor mod's default.";
            PieceField(e, Fields.Loot, defaults ? "Default loot for themes and standalone clusters." : "Loot choice for this piece.",
                loot, constraints: NoLoot);
        }

        private static void Structure(SchemaElement e)
        {
            bool entry = e.Name == "Entry";
            e.Field(Fields.Prefab, "Game prefab subtype to place.", entry ? "Supply Ref instead." : "Required.",
                entry ? Presence.Conditional : (Presence?)null, "The prefab must exist and be usable.");
            PieceField(e, Fields.StructureId, "Local structure name.", "Use the prefab name if it is a valid Id.",
                IdRule + SharedId, use: Presence.Conditional);
            PieceField(e, Fields.Profile, "Selects a structure profile.",
                e.Parent == "Pool" ? "Try the enclosing pool's profile." : "No structure profile.");
            PieceField(e, Fields.ForceStatic, "Makes the base grid static.", "Keep the prefab's static flags.",
                "Requires one unambiguous large base grid after processing.");
            PieceField(e, Fields.Yaw, "Turns the front of the piece clockwise about its up axis, from the facing it has without Yaw.",
                "Keep the facing of the prefab, or give Up and Forward.",
                "Excludes Up and Forward. The prefab's cockpit or Remote Control gives the facing, else its main grid.", units: "degrees", use: Presence.Conditional);
            Surface(e, false);
        }

        // The ways a piece can lie. One that turns it has points of its own on the piece, which
        // is why it can't go with settings that name such a point.
        private static void Pose(string parent)
        {
            bool profile = parent == "StructureProfile";
            var pose = Element(parent, "Pose", "One way the piece can lie, such as on its side. Each piece draws one of them.",
                profile ? "Structures stand as built, or have their own poses." : "Use the poses of the selected profile, else stand as built.",
                profile ? ProfileLost : PieceLost, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                "Angles count from how the piece stands without a pose. A piece's own poses replace all of its profile's. "
                + "A single Pose without attributes is the piece as built. Poses that turn the piece exclude Footprint, Pivot, pinned slots and lines with an Offset on it.",
                repeatable: true);
            pose.Field(Fields.Roll, "Rolls the piece to its right. 90 lays it on its right side, 180 on its roof.",
                NumberText(Fields.Roll.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.Pitch, "Lifts the front. 90 stands the piece on its tail.",
                NumberText(Fields.Pitch.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.PoseYaw, "Turns the piece clockwise on the map, like the Yaw of a slot.",
                NumberText(Fields.PoseYaw.Fallback) + ".", constraints: PoseOrder + " The Yaw of a structure instead says which side is its front.", units: "degrees");
            pose.Field(Fields.Weight, "How likely this pose is among the poses of the piece.",
                NumberText(Fields.Weight.Fallback) + ".", constraints: "Doesn't change how often the piece itself comes. " + WeightRule + " One pose needs a weight above zero.");
        }

        private static void Pieces()
        {
            foreach (string parent in new[] { "StructureProfile", "Structure", "Entry" })
                Pose(parent);
            foreach (string parent in new[] { "Pool", "Slot", "Anchor" })
            {
                var e = Element(parent, "Entry", "Offers a reference or defines an inline structure.",
                    parent == "Pool" ? "A pool needs a usable positive-weight entry of its own. An empty extension warns." : "Supply Ref on the parent instead.",
                    "A bad entry is skipped. Invalid inline structure settings can also cost the structure.",
                    Presence.Conditional, "Exactly one of Ref and Prefab. Only a prefab entry takes structure attributes, geometry or slots.", repeatable: true);
                Structure(e);
                e.Field(Fields.Ref, "Selects a pool or structure.", "Supply Prefab instead.",
                    Presence.Conditional, "Cycles are invalid.");
                e.Field(Fields.Weight, "Relative selection weight in this pool.",
                    NumberText(Fields.Weight.Fallback) + " for a structure. For a pool, the sum of its entries' weights and its NothingWeight. "
                    + "The NothingWeight is left out where a piece must be given.", constraints: WeightRule);
            }

            var builtin = new SignalDef();
            foreach (string parent in new[] { "Defaults", "Theme" })
            {
                bool theme = parent == "Theme";
                string fallback = theme ? "Try Defaults.Signal, then " : "";
                var signal = Element(parent, "Signal", "Sets marker properties independently of the world switch.",
                    theme ? "Inherit each field from Defaults.Signal, then built-ins." : "Use built-in marker properties.",
                    "A bad field warns and falls back independently. Duplicate elements lose all copies.",
                    theme ? Presence.Conditional : Presence.Optional, theme ? ThemeOnly : null);
                signal.Field(Fields.Enabled, "Allows a marker for this theme.", fallback + BooleanText(builtin.Enabled) + ".");
                signal.Field(Fields.Label, "Name shown near the crosshair.", fallback + builtin.Label + ".",
                    constraints: "Outer spaces are trimmed. Line separators are invalid.",
                    units: "UTF-8 bytes");
                signal.Field(Fields.Colour, "Marker colour.", fallback + "#" + builtin.Colour.ToString("X6", CultureInfo.InvariantCulture) + ".");
            }
        }
    }
}
