using System.Globalization;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string ModLost = "a mistake in SchemaVersion, Id or Defaults costs all content of the mod.";
        private const string PieceLost = "the structure is left out, with the entries that need it.";
        private const string ProfileLost = "the profile is lost, with every structure that uses it.";
        private const string SlotProfileLost = "the profile is lost, with every slot that uses it. Such a slot counts as required unless it writes Required itself, and then costs its parent too.";
        private const string IdRule = "If two of a kind have the same Id in this mod, both are lost.";
        private const string SharedId = " A structure and a pool can't have the same Id either.";
        private const string OwnerRule = "Without spaces around it.";
        private const string EntryWithPrefab = "Only together with Prefab. An entry with Ref and this is left out.";
        private const string ThemeOnly = "Not together with Mode=\"Extend\".";
        private const string NoLoot = "Loot=\"\" means none. If the set doesn't exist, the grid gets none.";
        private const string AnchorPool = "An anchor must always give a grid. So its pool, and any pool below that, can't have a NothingWeight, or the theme is left out. "
            + "If another mod's addition is the reason, only that entry is. "
            + "An anchor with a Line may have one: its first grid always comes, and the later ones can leave gaps.";
        private const string WeightRule = "0 means never, and gives a warning.";

        private const string OneOfThem = "With several numbers each grid takes one, all as likely. One written twice counts twice.";
        private const string PoseOrder = "Roll comes first, then Pitch, then Yaw.";

        private static string BooleanText(bool value) => value.ToString().ToLowerInvariant();
        private static string NumberText(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static void Documents()
        {
            var manifest = Element(null, ContentRules.Manifest, "The first element of " + ContentFileReader.ManifestPath + ", which makes a mod a content mod.",
                "Scrapyard takes nothing from the mod.", ModLost, Presence.Required,
                "What stands in the manifest is read first, then its files in their order. The settings of a world don't belong here.");
            manifest.Field(Fields.Version, "The version of this format, always " + ContentRules.Version.Description + ".", "Required.");
            manifest.Field(Fields.ModId, "The name of your mod, by which other mods and admins name your content.", "Required.",
                constraints: "Choose it for good. If two mods have the same, only the first is used.");
            Element(null, ContentRules.Content, "The first element of a file that the manifest lists.",
                "Required.", "the file is left out.", Presence.Required);
            var file = Element(ContentRules.Manifest, "File", "Another file with content.",
                "only what stands in the manifest is read.", "the file is left out.", repeatable: true);
            file.Field(Fields.File, "The path from the folder of your mod, such as Scrapyard/Farm.xml.", "Required.",
                constraints: "Keep it out of the Data folder. A path outside the mod isn't read, and one that stands there twice is read once.");
            var defaults = Element(ContentRules.Manifest, "Defaults", "Values that hold for your whole mod, where nothing else is written.",
                "the built-in values hold, and each theme needs an Owner of its own.", ModLost);
            defaults.Field(Fields.Owner, "The tag of the faction that owns the clusters of your themes.", "each theme needs one of its own.", constraints: OwnerRule);
            Surface(defaults, true);
            defaults.Field(Fields.Spacing, "How far the grids of a slot stay away from the others of the cluster.", NumberText(ContentDefaults.Spacing) + ".", units: "metres");
        }

        private static void Id(SchemaElement e)
        {
            e.Field(Fields.Id, "The name by which others refer to it.", "Required.", constraints: IdRule);
        }

        private static void Extend(SchemaElement e, string adds)
        {
            e.Field(Fields.Id, "The name by which others refer to it.", "Required.",
                constraints: IdRule + (e.Name == "Pool" ? SharedId : "") + " With Mode=\"Extend\" it is " + Fields.Target.Expected + ".");
            e.Field(Fields.Mode, "Mode=\"Extend\" adds " + adds + " that exists, mostly one of another mod.", "this is a definition of its own.",
                constraints: "Nothing else of it can be changed.", invalid: "the addition is left out. What it should add to stays as it is.");
        }

        private static void Definitions(string root)
        {
            var profile = Element(root, "StructureProfile", "A named set of values that several structures share.",
                "structures have their own values and those from Defaults.", ProfileLost, repeatable: true);
            Id(profile);
            Surface(profile, false);
            var slotProfile = Element(root, "SlotProfile", "A named set of values that several slots share, with one placement at most.",
                "slots have their own values.", SlotProfileLost, repeatable: true, exclusiveChildren: true);
            Id(slotProfile);
            SlotValues(slotProfile);

            var structure = Element(root, "Structure", "A building or vehicle, made from a prefab.",
                "a structure can also be written in an Entry with Prefab.", PieceLost, repeatable: true);
            Structure(structure);
            var pool = Element(root, "Pool", "Gives one of its entries, by chance.",
                "a slot can also name a structure, or have entries itself.", "the pool or the addition is left out.", repeatable: true);
            Extend(pool, "entries to a pool");
            pool.Field(Fields.PoolProfile, "The StructureProfile for the entries with Prefab that name none.",
                "none.", constraints: "Entries with Ref don't get it.",
                invalid: "a name that can't be read costs the pool, together with these structures. If there is no such profile, only these structures are left out.");
            pool.Field(Fields.NothingWeight, "How often the pool gives no grid, compared with the weights of its entries.", NumberText(Fields.NothingWeight.Fallback) + ".",
                Presence.Conditional, ThemeOnly + " " + AnchorPool);

            var theme = Element(root, "Theme", "A whole cluster: an anchor and the slots around it.",
                "the director has no such cluster to place.", "the theme or the addition is left out.", repeatable: true);
            Extend(theme, "slots to a theme");
            theme.Field(Fields.Owner, "The tag of the faction that owns the clusters of this theme.", "from Defaults. Without one there either, the theme is left out.",
                Presence.Conditional, ThemeOnly + " " + OwnerRule);
            theme.Field(Fields.Weight, "How often the theme comes, compared with all themes of all mods that fit the planet.", NumberText(Fields.Weight.Fallback) + ".",
                Presence.Conditional, ThemeOnly + " " + WeightRule);
            theme.Field(Fields.Loot, "The loot for structures that name none themselves.", "from Defaults, else none.",
                Presence.Conditional, ThemeOnly + " " + NoLoot);
        }

        // These attributes describe a prefab even when written on an inline Entry.
        private static void PieceField(SchemaElement e, Field field, string purpose, string omission,
            string constraints = null, string units = null, Presence? use = null)
        {
            if (e.Name == "Entry")
            {
                use = Presence.Conditional;
                constraints = (string.IsNullOrEmpty(constraints) ? "" : constraints + " ") + EntryWithPrefab;
            }
            e.Field(field, purpose, omission, use, constraints, units: units);
        }

        private static void Surface(SchemaElement e, bool defaults)
        {
            string from = defaults ? "" : e.Name == "StructureProfile" ? "from Defaults, else "
                : "from its Profile, else from Defaults, else ";
            PieceField(e, Fields.GroundOffset, "Sinks a building or lifts a dynamic grid, counted from the highest ground below its box.", from + NumberText(ContentDefaults.GroundOffset) + ".",
                constraints: "A building takes only values below 0. As it is sunk by 0.5 m anyway, 0 to -0.5 changes nothing. A dynamic grid takes only values above 0.", units: "metres");
            PieceField(e, Fields.MaxSlope, "The steepest ground the grid may stand on.",
                from + NumberText(ContentDefaults.MaxSlope) + ".", constraints: "90 switches the check off.", units: "degrees");
            PieceField(e, Fields.MaxHeightVariation, "How far the ground below the box may go up and down.",
                from + NumberText(ContentDefaults.MaxHeightVariation) + ".", constraints: "For a dynamic grid it counts from the slope it lies on.", units: "metres");
            PieceField(e, Fields.Processing, "The ProcessingRules that change the prefab, with commas between them.",
                from + "none.", constraints: (defaults ? "A profile or structure with a Processing of its own doesn't get these. "
                    : "They take the place of those from " + (e.Name == "StructureProfile" ? "" : "the Profile and ") + "Defaults, they aren't added. ")
                    + "Processing=\"\" means none. If a set doesn't exist, the structure is left out.");
            string loot = defaults ? "none." : (e.Name == "StructureProfile" ? "" : "from its Profile, else ")
                + "from the theme. If placed alone, from Defaults.";
            PieceField(e, Fields.Loot, defaults ? "The LootRules for your themes, and for your structures when they are placed alone." : e.Name == "StructureProfile" ? "The LootRules for the structures with this profile." : "The LootRules for this structure.",
                loot, constraints: NoLoot);
        }

        private static void Structure(SchemaElement e)
        {
            bool entry = e.Name == "Entry";
            e.Field(Fields.Prefab, "The name of the prefab: its SubtypeId in the prefab file, not the name of the file.", entry ? "Ref says what comes." : "Required.",
                entry ? Presence.Conditional : (Presence?)null);
            PieceField(e, Fields.StructureId, "The id of the structure.", "the name of the prefab.",
                IdRule + SharedId, use: Presence.Conditional);
            PieceField(e, Fields.Profile, "The StructureProfile whose values it takes.",
                e.Parent == "Pool" ? "that of the pool, else none." : "none.");
            PieceField(e, Fields.ForceStatic, "Makes the base of a building static if the prefab was saved without a station.", "false.",
                "Needs exactly one large grid that holds all others by rotors, hinges, pistons or wheels.");
            PieceField(e, Fields.Yaw, "Says where the front is if Scrapyard takes the wrong side, clockwise seen from above.",
                "the front stays where it was found, or as Up and Forward say.",
                "180 turns round a vehicle that faces backwards. Without it a cockpit or Remote Control says where the front is, else the grid. Not together with Up and Forward.", units: "degrees", use: Presence.Conditional);
            Surface(e, false);
        }

        // The ways a piece can lie. One that turns it has points of its own on the piece, which
        // is why it can't go with settings that name such a point.
        private static void Pose(string parent)
        {
            bool profile = parent == "StructureProfile";
            var pose = Element(parent, "Pose", "One way the grid can lie, such as on its side. Each grid draws one of them.",
                profile ? "structures stand as built, or have their own poses." : "from its Profile, else as built.",
                profile ? ProfileLost : PieceLost, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                "Angles count from how the grid stands without a pose. The poses of a structure replace all of its profile's. "
                + "A single Pose without attributes is the grid as built. Poses that turn the grid can't go together with a Footprint, a Pivot, a pinned slot or a Line with an Offset on it.",
                repeatable: true);
            pose.Field(Fields.Roll, "Rolls the grid to its right. 90 lays it on its right side, 180 on its roof.",
                NumberText(Fields.Roll.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.Pitch, "Lifts the front. 90 stands the grid on its tail.",
                NumberText(Fields.Pitch.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.PoseYaw, "Turns the grid clockwise, seen from above.",
                NumberText(Fields.PoseYaw.Fallback) + ".", constraints: PoseOrder + " The Yaw of a structure goes the other way, as it says where the front is.", units: "degrees");
            pose.Field(Fields.Weight, "How often this pose comes, compared with the others of the structure.",
                NumberText(Fields.Weight.Fallback) + ".", constraints: "Doesn't change how often the grid itself comes. " + WeightRule + " One pose needs a Weight above 0.");
        }

        private static void Pieces()
        {
            foreach (string parent in new[] { "StructureProfile", "Structure", "Entry" })
                Pose(parent);
            foreach (string parent in new[] { "Pool", "Slot", "Anchor" })
            {
                var e = Element(parent, "Entry", "One choice of the " + parent.ToLowerInvariant() + ".",
                    parent == "Pool" ? "Required. A pool needs at least one of its own with a Weight above 0. An addition without any gives a warning." : "Ref says what comes.",
                    "the entry is left out. If the mistake is in the settings of its structure, that is lost too.",
                    Presence.Conditional, "Write either Ref for something defined elsewhere, or Prefab for a structure on the spot, which can have everything that a Structure has.", repeatable: true);
                Structure(e);
                e.Field(Fields.Ref, "The id of a structure or a pool.", "Prefab says what comes.",
                    Presence.Conditional, "Pools can't lead back to themselves.");
                e.Field(Fields.Weight, "How often the entry comes, compared with the others.",
                    NumberText(Fields.Weight.Fallback) + " for a structure. A pool weighs as much as all its entries together, with its NothingWeight, "
                    + "except where a grid must come.", constraints: WeightRule);
            }

            var builtin = new SignalDef();
            foreach (string parent in new[] { "Defaults", "Theme" })
            {
                bool theme = parent == "Theme";
                string fallback = theme ? "from Defaults.Signal, else " : "";
                var signal = Element(parent, "Signal", "The marker on the HUD that leads players to a cluster nobody has visited yet.",
                    theme ? "from Defaults.Signal, else the built-in one." : "the built-in one.",
                    "the inherited value is used, with a warning. Of two Signal elements neither counts.",
                    theme ? Presence.Conditional : Presence.Optional, "The admin decides whether markers show at all." + (theme ? " " + ThemeOnly : ""));
                signal.Field(Fields.Enabled, theme ? "Whether the clusters of this theme have a marker." : "Whether the clusters of your themes have a marker.", fallback + BooleanText(builtin.Enabled) + ".");
                signal.Field(Fields.Label, "The name a player reads when looking near the marker.", fallback + builtin.Label + ".",
                    constraints: "A plain letter is one byte, é or ü two.");
                signal.Field(Fields.Colour, "The colour of the marker.", fallback + "#" + builtin.Colour.ToString("X6", CultureInfo.InvariantCulture) + ".");
            }
        }
    }
}
