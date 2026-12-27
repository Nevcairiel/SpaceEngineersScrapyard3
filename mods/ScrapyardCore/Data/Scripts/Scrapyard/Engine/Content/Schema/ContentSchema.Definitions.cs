using System.Globalization;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content.Schema
{
    // Players read these texts in their editor and in the wiki. Use whole, short sentences and the words of the
    // wiki, and explain what a value does before what it is limited to.
    public static partial class ContentSchema
    {
        private const string ModLost = "Nothing from your mod is used.";
        private const string PieceLost = "The structure isn't used, and neither is anything that needs it.";
        private const string ProfileLost = "The profile isn't used, and neither is any structure that uses it.";
        private const string SlotProfileLost = "The profile isn't used, and neither is any slot that names it. The parent of such a slot isn't used either, unless the slot itself has Required=\"false\".";
        private const string IdRule = "Two of the same kind in your mod can't have the same Id. If they do, neither is used.";
        private const string SharedId = " A structure and a pool can't have the same Id either.";
        private const string OwnerRule = "Write it without spaces at the start or end.";
        private const string EntryWithPrefab = "Only together with Prefab. An entry with Ref that has this isn't used.";
        private const string ThemeOnly = "Not allowed together with Mode=\"Extend\".";
        private const string NoLoot = "Loot=\"\" means no loot. If there are no LootRules with this id, there is no loot either.";
        private const string AnchorPool = "An anchor must always spawn a grid. So its pool can't have a NothingWeight, and neither can a pool inside that pool. Otherwise the theme isn't used. "
            + "If an entry that another mod added is the reason, only that entry isn't used. "
            + "An anchor with a Line may use such a pool: its first grid always spawns, and the later ones can leave gaps.";
        private const string WeightRule = "With 0 it is never picked, and you get a warning.";

        private const string OneOfThem = "With several numbers, each grid picks one at random. Write a number twice to make it twice as likely.";
        private const string PoseOrder = "The grid is turned by Roll first, then by Pitch, then by Yaw.";

        private static string BooleanText(bool value) => value.ToString().ToLowerInvariant();
        private static string NumberText(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static void Documents()
        {
            var manifest = Element(null, ContentRules.Manifest, "The first element of the file " + ContentFileReader.ManifestPath + ". This file makes your mod a content mod.",
                "Scrapyard uses nothing from your mod.", "If it is in SchemaVersion, Id or Defaults, nothing from your mod is used.", Presence.Required,
                "You can write content here or in the files you list. What is written here is read first, then the files in their order. The settings of a world can't be written here.");
            manifest.Field(Fields.Version, "The version of this file format.", "Required.");
            manifest.Field(Fields.ModId, "The name of your mod. Other mods and admins use it to name your content.", "Required.",
                constraints: "Don't change it later. If two mods have the same Id, only the first one is used.");
            Element(null, ContentRules.Content, "The first element of every file that the manifest lists.",
                "The file isn't used.", "The file isn't used.", Presence.Required);
            var file = Element(ContentRules.Manifest, "File", "Names another file with content.",
                "Only what is written in the manifest is read.", "The file isn't used.", repeatable: true);
            file.Field(Fields.File, "The path of the file. It starts at the folder of your mod, such as Scrapyard/Farm.xml.", "Required.",
                constraints: "Don't put the file into the Data folder. A file outside your mod isn't read. A file that you list twice is read once.");
            var defaults = Element(ContentRules.Manifest, "Defaults", "Values for your whole mod. They are used wherever you write nothing else.",
                "The built-in values are used, and each theme needs its own Owner.", ModLost);
            defaults.Field(Fields.Owner, "The tag of the faction that owns the clusters of your themes.", "Each theme needs its own Owner.", constraints: OwnerRule);
            Surface(defaults, true);
            defaults.Field(Fields.Spacing, "How much space the grids of a slot keep to the other grids of the cluster.", NumberText(ContentDefaults.Spacing) + ".", units: "metres");
        }

        private static void Id(SchemaElement e)
        {
            e.Field(Fields.Id, "The name by which you use it elsewhere.", "Required.", constraints: IdRule);
        }

        private static void Extend(SchemaElement e, string adds, string example)
        {
            string kind = e.Name.ToLowerInvariant();
            e.Field(Fields.Id, "The name by which you use it elsewhere.", "Required.",
                constraints: IdRule + (e.Name == "Pool" ? SharedId : "") + " Only with Mode=\"Extend\" it has a slash: then write the id of the " + kind + " you add to, such as " + example + ".");
            e.Field(Fields.Mode, "Write Extend to add " + adds + " to a " + kind + " that already exists, usually one from another mod.", "This is a new " + kind + ".",
                constraints: "You can only add. You can't change what is already there.", invalid: "What you add isn't used. The " + kind + " you add to stays as it is.");
        }

        private static void Definitions(string root)
        {
            var profile = Element(root, "StructureProfile", "A named set of values that several structures can share.",
                "Structures use their own values and those from Defaults.", ProfileLost, repeatable: true);
            Id(profile);
            Surface(profile, false);
            var slotProfile = Element(root, "SlotProfile", "A named set of values that several slots can share. It can also hold one placement: Scatter, Pinned or Line.",
                "Slots use their own values.", SlotProfileLost, repeatable: true, exclusiveChildren: true);
            Id(slotProfile);
            SlotValues(slotProfile);

            var structure = Element(root, "Structure", "A building or vehicle, made from a prefab.",
                "You can also write a structure directly in an Entry, with Prefab.", PieceLost, repeatable: true);
            Structure(structure);
            var pool = Element(root, "Pool", "A list of things that can spawn. One of its entries is picked at random.",
                "A slot can also name a structure, or have its own Entry elements.", "The pool isn't used. With Mode=\"Extend\", only what you add isn't used.", repeatable: true);
            Extend(pool, "entries", "OtherMod/Sheds");
            pool.Field(Fields.PoolProfile, "The StructureProfile for all entries with Prefab that don't name one themselves.",
                "None.", constraints: "Entries with Ref don't use it.",
                invalid: "If this isn't a valid id, the pool isn't used, and neither are these structures. If there is no profile with this id, only these structures aren't used.");
            pool.Field(Fields.NothingWeight, "How often the pool gives nothing, compared with the Weight of its entries.", NumberText(Fields.NothingWeight.Fallback) + ".",
                Presence.Conditional, ThemeOnly + " " + AnchorPool);

            var theme = Element(root, "Theme", "A whole cluster: an anchor in the middle, and slots around it.",
                "There is no such cluster to spawn.", "The theme isn't used. With Mode=\"Extend\", only what you add isn't used.", repeatable: true);
            Extend(theme, "slots", "OtherMod/Farm");
            theme.Field(Fields.Owner, "The tag of the faction that owns the clusters of this theme.", "From Defaults. If there is none either, the theme isn't used.",
                Presence.Conditional, ThemeOnly + " " + OwnerRule);
            theme.Field(Fields.Weight, "How often the theme spawns, compared with all other themes that fit the planet, from all mods.", NumberText(Fields.Weight.Fallback) + ".",
                Presence.Conditional, ThemeOnly + " " + WeightRule);
            theme.Field(Fields.Loot, "The LootRules for all structures that don't name any themselves.", "From Defaults, otherwise no loot.",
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
            bool profile = e.Name == "StructureProfile";
            string from = defaults ? "" : profile ? "From Defaults, otherwise "
                : "From its Profile, otherwise from Defaults, otherwise ";
            PieceField(e, Fields.GroundOffset, "Sinks a building deeper into the ground, or lifts a vehicle or other dynamic grid above it.", from + NumberText(ContentDefaults.GroundOffset) + ".",
                constraints: "Measured from the highest ground below the grid. For a building, use a value below 0. A building always sinks by at least 0.5 m, so 0 to -0.5 changes nothing. For a dynamic grid, use a value above 0.", units: "metres");
            PieceField(e, Fields.MaxSlope, "The steepest ground the grid may stand on.",
                from + NumberText(ContentDefaults.MaxSlope) + ".", constraints: "0 is flat ground. 90 allows any slope.", units: "degrees");
            PieceField(e, Fields.MaxHeightVariation, "How uneven the ground below the grid may be: the difference in height between its lowest and its highest point.",
                from + NumberText(ContentDefaults.MaxHeightVariation) + ".", constraints: "For a dynamic grid the slope itself doesn't count, only the bumps on it.", units: "metres");
            PieceField(e, Fields.Processing, "The ProcessingRules that change the prefab when it spawns.",
                from + (defaults ? "None." : "none."), constraints: (defaults ? "A profile or structure with its own Processing doesn't use these. "
                    : "They replace the ones from " + (profile ? "" : "the Profile and from ") + "Defaults. They aren't added to them. ")
                    + "Processing=\"\" means none. If there are no ProcessingRules with one of the ids, " + (e.Name == "Structure" || e.Name == "Entry" ? "the structure isn't used."
                        : "structures that get it from here aren't used."));
            string loot = defaults ? "No loot." : profile ? "From the theme. If the structure is placed alone, from Defaults."
                : "From its Profile, otherwise from the theme. If the structure is placed alone, from Defaults.";
            PieceField(e, Fields.Loot, defaults ? "The LootRules for your themes, and for your structures when an admin places them alone." : profile ? "The LootRules for the structures with this profile." : "The LootRules for this structure.",
                loot, constraints: NoLoot);
        }

        private static void Structure(SchemaElement e)
        {
            bool entry = e.Name == "Entry";
            e.Field(Fields.Prefab, "The name of the prefab. This is its SubtypeId in the prefab file, not the name of the file.", entry ? "Use Ref instead." : "Required.",
                entry ? Presence.Conditional : (Presence?)null);
            PieceField(e, Fields.StructureId, "The name by which you use this structure elsewhere.", "The name of the prefab.",
                IdRule + SharedId, use: Presence.Conditional);
            PieceField(e, Fields.Profile, "The StructureProfile that this structure takes values from.",
                e.Parent == "Pool" ? "The Profile of the pool, otherwise none." : "None.");
            PieceField(e, Fields.ForceStatic, "With true, the base of a building becomes static, for a prefab that wasn't saved as a station.", "false.",
                "The prefab needs exactly one large grid that holds all others by rotors, hinges, pistons or wheels.");
            PieceField(e, Fields.Yaw, "Corrects which side is the front, if Scrapyard picks the wrong one.",
                "The front stays as Scrapyard finds it, or as Up and Forward set it.",
                "180 turns a vehicle around that faces backwards. Angles count clockwise, seen from above: 90 says that the front is on the right side of what Scrapyard has found. Scrapyard finds the front by a cockpit, a Remote Control, a seat, a bed or an AI flight block, otherwise by the grid itself. Not allowed together with Up and Forward.", units: "degrees", use: Presence.Conditional);
            Surface(e, false);
        }

        // The ways a piece can lie. One that turns it has points of its own on the piece, which
        // is why it can't go with settings that name such a point.
        private static void Pose(string parent)
        {
            bool profile = parent == "StructureProfile";
            var pose = Element(parent, "Pose", "One way the grid can lie, such as on its side. If you write several, each grid picks one at random.",
                profile ? "Structures stand as built, or use their own poses." : "From its Profile, otherwise the grid stands as built.",
                profile ? ProfileLost : PieceLost, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                "Angles count from how the grid stands without a pose. The poses of a structure replace all poses of its profile. "
                + "A Pose without attributes is the grid as built. If a pose turns the grid, the structure can't have a Footprint, a Pivot, a slot with Pinned, or a slot with a Line that has an Offset."
                + (parent == "Entry" ? " " + EntryWithPrefab : ""),
                repeatable: true);
            pose.Field(Fields.Roll, "Tips the grid over to its right. 90 lays it on its right side, 180 on its roof.",
                NumberText(Fields.Roll.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.Pitch, "Lifts the front of the grid. 90 stands it on its tail.",
                NumberText(Fields.Pitch.Fallback) + ".", constraints: PoseOrder, units: "degrees");
            pose.Field(Fields.PoseYaw, "Turns the grid clockwise, seen from above. 90 is a quarter turn to the right.",
                NumberText(Fields.PoseYaw.Fallback) + ".", constraints: PoseOrder + " The Yaw of a structure works the other way round, as it says where the front is.", units: "degrees");
            pose.Field(Fields.Weight, "How often this pose is picked, compared with the other poses.",
                NumberText(Fields.Weight.Fallback) + ".", constraints: "It doesn't change how often the grid itself spawns. " + WeightRule + " At least one pose needs a Weight above 0.");
        }

        private static void Pieces()
        {
            foreach (string parent in new[] { "StructureProfile", "Structure", "Entry" })
                Pose(parent);
            foreach (string parent in new[] { "Pool", "Slot", "Anchor" })
            {
                var e = Element(parent, "Entry", "One of the things that can spawn. If there are several entries, one is picked at random for each grid.",
                    parent == "Pool" ? "The pool isn't used, as it needs at least one entry of its own with a Weight above 0. With Mode=\"Extend\" you only get a warning." : "Use Ref instead.",
                    "The entry isn't used. If the mistake is in the settings of its structure, the structure can't be used elsewhere either.",
                    Presence.Conditional, "Needs either Ref or Prefab. Ref names a structure or pool that is written elsewhere. Prefab makes a new structure right here, with everything a Structure can have.", repeatable: true);
                Structure(e);
                e.Field(Fields.Ref, "The id of a structure or pool.", "Use Prefab instead.",
                    Presence.Conditional, "A pool can't contain itself, not even through another pool.");
                e.Field(Fields.Weight, "How often this entry is picked, compared with the other entries.",
                    NumberText(Fields.Weight.Fallback) + " for a structure. For a pool, the Weight of all its entries together, plus its NothingWeight. "
                    + "Where a grid must spawn, the NothingWeight isn't added.", constraints: WeightRule);
            }

            var builtin = new SignalDef();
            foreach (string parent in new[] { "Defaults", "Theme" })
            {
                bool theme = parent == "Theme";
                string fallback = theme ? "From Signal in Defaults, otherwise " : "";
                var signal = Element(parent, "Signal", "The marker on the HUD that leads players to a cluster nobody has visited yet.",
                    theme ? "From Defaults, otherwise the built-in marker." : "The built-in marker.",
                    (theme ? "The value from Defaults or the built-in value" : "The built-in value") + " is used instead, and you get a warning. If you write two Signal elements, neither is used.",
                    theme ? Presence.Conditional : Presence.Optional, "Markers only show if the admin has turned them on." + (theme ? " " + ThemeOnly : ""));
                signal.Field(Fields.Enabled, theme ? "Whether the clusters of this theme have a marker." : "Whether the clusters of your themes have a marker.", fallback + BooleanText(builtin.Enabled) + ".");
                signal.Field(Fields.Label, "The name a player sees when looking near the marker.", fallback + builtin.Label + ".",
                    constraints: "A plain letter counts as one byte, a letter such as é or ü as two.");
                signal.Field(Fields.Colour, "The colour of the marker.", fallback + "#" + builtin.Colour.ToString("X6", CultureInfo.InvariantCulture) + ".");
            }
        }
    }
}
