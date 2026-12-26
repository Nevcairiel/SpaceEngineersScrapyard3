namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string SlotLost = "the slot is left out. A required one costs its parent too, up to the whole theme. In an addition to another mod's theme it costs all slots of the addition.";
        private const string AnchorLost = "the theme is left out.";
        private const string PlacementLost = "the placement can't be used, nor can the slot or profile that has it.";
        private const string OverProfile = "It takes the place of the whole placement in the SlotProfile.";
        private const string Ring = "Counts from box to box, seen from above. " + BothEnds;
        private const string BothEnds = "Both ends of a range can come up.";
        private const string Rotation = "Clockwise, seen from above.";
        private const string Facing = "faces, counted from where the parent faces, or with FaceParent from facing the parent.";
        private const string AnyWay = "any way, or straight at the parent with FaceParent.";

        private static void SlotValues(SchemaElement e)
        {
            bool anchor = e.Name == "Anchor";
            string profile = e.Name == "SlotProfile" ? "" : "from its SlotProfile, else ";
            e.Field(Fields.OptionalCount, "How many grids.", profile + NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: BothEnds + (anchor
                    ? " More than one needs a Line."
                    : " A Pinned slot takes 1 at most. With 0 nothing comes, which gives a warning."),
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorCount : null);
            e.Field(Fields.SlotChance, "The chance that the slot is used at all, for all its grids together.", profile + NumberText(Fields.Chance.Fallback) + ".",
                constraints: anchor ? "An anchor always comes."
                    : "With 0 nothing comes, which gives a warning.",
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorChance : null);
            e.Field(Fields.Spacing, "How far its grids stay away from the others of the cluster.", profile + "from Defaults, else " + NumberText(ContentDefaults.Spacing) + ".",
                constraints: "Between two grids the larger value counts. If it is larger than the Distance, the grid never finds room.", units: "metres");
            e.Field(Fields.Required, anchor ? "Not needed, as an anchor is always required." : "The parent can't stand here without this slot.",
                anchor ? "nothing changes." : profile + BooleanText(ContentDefaults.Required) + ".",
                anchor ? Presence.Ineffective : Presence.Optional,
                anchor ? "Gives a warning."
                    : e.Name == "SlotProfile" ? "One grid that stands is enough. Holds for the slots that don't write Required."
                    : "One grid that stands is enough. A value that can't be read counts as true.");
            e.Field(Fields.Poses, "Lets each grid draw one of its structure's poses.", profile + BooleanText(ContentDefaults.Poses) + ".",
                constraints: "With false the grids come as built. "
                    + (anchor ? "Use it when a theme's slot is pinned to an anchor that has poses." : "Slots that the grids have themselves aren't affected."));
        }

        private static void Placements()
        {
            foreach (string parent in new[] { "Theme", "Structure", "Entry" })
            {
                string purpose = parent == "Theme" ? "Places something around the anchor."
                    : "Places something around this structure, or in it.";
                var slot = Element(parent, "Slot", purpose, "nothing more comes.", SlotLost,
                    parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "Needs a Ref or Entry elements, and one placement: Scatter, Pinned or Line, here or in its SlotProfile."
                    + (parent == "Entry" ? " " + EntryWithPrefab : ""), repeatable: true);
                Targets(slot);
            }
            var anchor = Element("Theme", "Anchor", "The main grid in the middle of the cluster.",
                "Required, except with Mode=\"Extend\", where none is allowed.", AnchorLost, Presence.Conditional,
                "Needs a Ref or Entry elements. It can be a Line, but no other placement. " + AnchorPool);
            Targets(anchor);

            foreach (string parent in new[] { "Slot", "SlotProfile", "Anchor" })
            {
                bool central = parent == "Anchor";
                string loss = central ? AnchorLost : parent == "Slot" ? SlotLost : SlotProfileLost;
                string missing = parent == "Slot" ? "another placement, or that of its SlotProfile."
                    : central ? "a single grid, or the Line of its SlotProfile." : "the profile has no such placement.";
                string onlyOne = central ? OverProfile : "Only one of Scatter, Pinned and Line." + (parent == "Slot" ? " " + OverProfile : "");
                var scatter = Element(parent, "Scatter", "Puts each grid at a random spot around the parent, on the ground there.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional, onlyOne);
                scatter.Field(Fields.ScatterDistance, "How far from the parent.", "Required.",
                    constraints: Ring + " More than " + ContentRules.ScatterWarning + " m gives a warning.", units: "metres");
                scatter.Field(Fields.Yaws, "Which way it " + Facing,
                    AnyWay, constraints: Rotation + " " + OneOfThem, units: "degrees");
                FaceParent(scatter, false);

                var pinned = Element(parent, "Pinned", "Puts one grid at a fixed spot in or on its parent.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional,
                    "Without OnGround=\"true\" only for dynamic grids: no prefab that the slot can give may have a static grid. " + onlyOne);
                pinned.Field(Fields.OnGround, "Puts it at this spot beside the parent, on the ground there.",
                    BooleanText(Fields.OnGround.Fallback) + ".", constraints: "Needed for buildings.");
                pinned.Field(Fields.Yaws, "Turns it clockwise from the way its parent faces.",
                    "it looks the way its parent does, or as Up and Forward say.", Presence.Conditional,
                    "90 is a quarter to the right. Not together with Up and Forward. " + OneOfThem, units: "degrees");

                var line = Element(parent, "Line", "A row of grids, such as a fence or a train.",
                    missing, loss, constraints: "Each stands behind the last and looks the same way. " + (central
                        ? "Takes neither a Distance nor an Offset, nor a Yaw. "
                        : "Needs either a Distance or an Offset for its first grid. " + (parent == "SlotProfile" ? "For an anchor it takes neither, nor a Yaw. " : "")) + onlyOne,
                    forbiddenChild: central ? "Offset" : null);
                line.Field(Fields.Distance, "How far from the parent the first grid stands, somewhere around it.",
                    central ? "it is in the middle of the cluster." : "Offset says where it stands.",
                    central ? Presence.Forbidden : Presence.Conditional, "Not together with Offset. " + Ring, units: "metres");
                Heading(line, central);
                line.Field(Fields.Direction, "Which way the line runs, from the front of the first grid: 0 ahead, 90 to its right.", NumberText(Fields.Direction.Fallback) + ".",
                    constraints: Rotation, units: "degrees");
                line.Field(Fields.Gap, "The open space between two grids.", NumberText((float)Fields.Gap.Fallback.Min) + ".",
                    constraints: BothEnds, units: "metres");
            }
            Geometry();
        }

        private static void Targets(SchemaElement e)
        {
            e.Field(Fields.Ref, "The id of a structure or a pool.", "Entry elements say what comes.",
                Presence.Conditional, "Not together with Entry elements." + (e.Name == "Anchor" ? " " + AnchorPool : ""));
            e.Field(Fields.Profile, "The SlotProfile whose values it takes.", "none.",
                constraints: (e.Name == "Slot" ? "If there is no such profile, the slot counts as required, unless Required is written here." : ""));
            SlotValues(e);
        }

        private static void Heading(SchemaElement e, bool anchor)
        {
            e.Field(Fields.HeadingYaw, "Which way the first grid " + Facing,
                anchor ? "any way." : AnyWay,
                anchor ? Presence.Forbidden : Presence.Optional, Rotation, units: "degrees");
            FaceParent(e, anchor);
        }

        private static void FaceParent(SchemaElement e, bool anchor)
        {
            e.Field(Fields.FaceParent, "Turns the front to the parent.", BooleanText(Fields.FaceParent.Fallback) + ".",
                constraints: anchor ? "An anchor has no parent, so only false is allowed." : "A Yaw then counts from there.",
                onlyChoice: anchor ? BooleanText(false) : null);
        }

        private static void Geometry()
        {
            foreach (string parent in new[] { "Structure", "Entry", "Pinned" })
            {
                bool pinned = parent == "Pinned";
                string loss = pinned ? PlacementLost : PieceLost;
                string prefab = parent == "Entry" ? " " + EntryWithPrefab : "";
                string frame = pinned ? "counted from where the parent faces." : "along the axes of the grid's blocks.";
                string pair = "Write both Up and Forward, at a right angle to each other. "
                    + (pinned ? "Not together with Yaw or OnGround=\"true\"." : "Not together with Yaw.") + prefab;
                foreach (string name in new[] { "Up", "Forward" })
                    Vector(parent, name, "Which way is " + (name == "Up" ? "up, " : "ahead, ") + frame,
                        pinned ? "Yaw says it, else it looks the way its parent does." : "Yaw says it, else the prefab.", loss, ContentRules.Direction, pair, true);
                if (pinned) continue;
                Element(parent, "Footprint", "A box in place of the one around all blocks, for a grid with a long overhang.",
                    "the box around all blocks.", loss, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "Its two corners count from the pivot, and each value of Min is smaller than that of Max. The middle of its bottom becomes the pivot." + prefab);
                Vector(parent, "Pivot", "Moves the point by which the grid is placed.", "the middle of the bottom of the box.", loss,
                    ContentRules.Pivot, prefab.Length == 0 ? null : EntryWithPrefab);
            }
            foreach (string corner in new[] { "Min", "Max" })
                Vector("Footprint", corner, "The corner with the " + (corner == "Min" ? "smaller" : "larger") + " values.", "Required.", PieceLost,
                    ContentRules.Corner, "Counts from the pivot.");
            Vector("Pinned", "Offset", "The spot, counted from the pivot of the parent: x to the right, y up, -z ahead.", "Required.",
                PlacementLost, ContentRules.PinnedOffset, "With OnGround y doesn't count and can be left out.");
            Vector("Line", "Offset", "A fixed spot for the first grid, counted from the pivot of the parent.",
                "Distance says where it stands.", PlacementLost,
                ContentRules.LineOffset, "Not together with Distance, and not for an anchor. y doesn't count. If the first grid finds no room, the later ones still come.");
        }

        private static void Vector(string parent, string name, string purpose, string missing,
            string invalid, VectorRule shape, string constraints, bool direction = false)
        {
            var use = parent == "Entry" ? Presence.Conditional : shape.Use;
            var vector = Element(parent, name, purpose, missing, invalid, use, constraints);
            foreach (string axis in new[] { "x", "y", "z" })
            {
                Presence component = shape.Component(axis);
                vector.Field(axis, ContentRules.Number, axis == "x" ? "To the right." : axis == "y" ? "Up." : "To the back, so ahead is negative.",
                    component == Presence.Conditional ? "Required without OnGround. With it y doesn't count."
                        : component == Presence.Optional ? "nothing changes, as it doesn't count." : "Required.", component,
                    units: direction ? null : "metres");
            }
        }
    }
}
