namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string SlotLost = "The slot isn't used. If it is a required slot, its parent isn't used either, and that can go up to the whole theme. If you add slots to another mod's theme and a required one has a mistake, none of them are used.";
        private const string AnchorLost = "The theme isn't used.";
        private const string PlacementLost = "The placement isn't used, and neither is the slot or profile it is written in.";
        private const string OverProfile = "It replaces the whole placement from the SlotProfile.";
        private const string BothEnds = "A range such as 2-4 picks a random value from 2 to 4.";
        private const string Ring = "Measured from the edge of one grid's box to the edge of the other's, seen from above. " + BothEnds;
        private const string Facing = "0 is the way the parent faces, 90 is a quarter turn to the right of that. With FaceParent, 0 is straight at the parent and 180 is away from it.";
        private const string AnyWay = "A random direction. With FaceParent, straight at the parent.";

        private static void SlotValues(SchemaElement e)
        {
            bool anchor = e.Name == "Anchor";
            string profile = e.Name == "SlotProfile" ? "" : "From its SlotProfile, otherwise ";
            e.Field(Fields.OptionalCount, "How many grids to place.", profile + NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: BothEnds + (anchor
                    ? " More than 1 needs a Line."
                    : " With Pinned, more than 1 isn't possible. With 0 nothing spawns, and you get a warning."),
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorCount : null);
            e.Field(Fields.SlotChance, "The chance that the slot is used at all. It is rolled once, for all grids of the slot together.", profile + NumberText(Fields.Chance.Fallback) + ".",
                constraints: anchor ? "An anchor always spawns, so only 1 is possible."
                    : "0.5 means 50 %. With 0 nothing spawns, and you get a warning.",
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorChance : null);
            e.Field(Fields.Spacing, "How much space the grids of this slot keep to the other grids of the cluster.", (profile.Length == 0 ? "From Defaults, otherwise " : "From its SlotProfile, otherwise from Defaults, otherwise ") + NumberText(ContentDefaults.Spacing) + ".",
                constraints: "Between two grids, the larger of their two values counts. If it is larger than the Distance, the grid never finds room.", units: "metres");
            e.Field(Fields.Required, anchor ? "Not needed, as an anchor is always required." : "With true, the parent needs this slot: if no grid of the slot finds room, the parent isn't placed here either.",
                anchor ? "Nothing changes." : profile + BooleanText(ContentDefaults.Required) + ".",
                anchor ? Presence.Ineffective : Presence.Optional,
                anchor ? "You get a warning."
                    : e.Name == "SlotProfile" ? "One grid that finds room is enough. Slots that write Required themselves don't use this value."
                    : "One grid that finds room is enough. If the value has a mistake, it counts as true.");
            e.Field(Fields.Poses, "Whether the grids of this slot use the poses of their structure.", profile + BooleanText(ContentDefaults.Poses) + ".",
                constraints: "With false they always stand as built. "
                    + (anchor ? "Use false if a slot of the theme is pinned to the anchor and only fits the anchor as built." : "This doesn't change the slots that these grids have themselves."));
        }

        private static void Placements()
        {
            foreach (string parent in new[] { "Theme", "Structure", "Entry" })
            {
                string purpose = parent == "Theme" ? "Places something around the anchor."
                    : "Places something around this structure, or inside it.";
                var slot = Element(parent, "Slot", purpose, "Nothing else is placed there.", SlotLost,
                    parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "A slot needs to know what to place: write a Ref or Entry elements. It also needs to know where: write one of Scatter, Pinned and Line, here or in its SlotProfile."
                    + (parent == "Entry" ? " " + EntryWithPrefab : ""), repeatable: true);
                Targets(slot);
            }
            var anchor = Element("Theme", "Anchor", "The main grid in the middle of the cluster.",
                "The theme isn't used. With Mode=\"Extend\" there can't be an Anchor.", AnchorLost, Presence.Conditional,
                "Needs a Ref or Entry elements. It can have a Line, but no Scatter or Pinned. " + AnchorPool);
            Targets(anchor);

            foreach (string parent in new[] { "Slot", "SlotProfile", "Anchor" })
            {
                bool central = parent == "Anchor";
                string loss = central ? AnchorLost : parent == "Slot" ? SlotLost : SlotProfileLost;
                string missing = parent == "Slot" ? "Use another placement, or the one from its SlotProfile."
                    : central ? "The Line from its SlotProfile, otherwise a single grid." : "The profile has no such placement.";
                string onlyOne = central ? OverProfile : "Write only one of Scatter, Pinned and Line." + (parent == "Slot" ? " " + OverProfile : "");
                var scatter = Element(parent, "Scatter", "Places each grid at a random spot around the parent, on the ground.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional, onlyOne);
                scatter.Field(Fields.ScatterDistance, "How far away from the parent.", "Required.",
                    constraints: Ring + " More than " + ContentRules.ScatterWarning + " m gives a warning.", units: "metres");
                scatter.Field(Fields.Yaws, "Which way the grid faces. " + Facing,
                    AnyWay, constraints: OneOfThem, units: "degrees");
                FaceParent(scatter, false);

                var pinned = Element(parent, "Pinned", "Places one grid at a fixed spot in or on its parent. With OnGround, on the ground beside it.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional,
                    "Without OnGround=\"true\" it is only for dynamic grids, such as vehicles: no prefab that the slot can pick may have a static grid. " + onlyOne);
                pinned.Field(Fields.OnGround, "With true, the grid stands on the ground at this spot beside the parent.",
                    BooleanText(Fields.OnGround.Fallback) + ".", constraints: "Buildings need this.");
                pinned.Field(Fields.Yaws, "Which way the grid faces. 0 is the way the parent faces, 90 is a quarter turn to the right of that.",
                    "The same way as the parent, or as Up and Forward set it.", Presence.Conditional,
                    "Not allowed together with Up and Forward. " + OneOfThem, units: "degrees");

                var line = Element(parent, "Line", "A row of grids, such as a fence or a train.",
                    missing, loss, constraints: "Each grid follows the one before it, in the Direction of the row, and all face the same way. " + (central
                        ? "The Line of an anchor can't have a Distance, an Offset or a Yaw. "
                        : "It needs either a Distance or an Offset, for its first grid. " + (parent == "SlotProfile" ? "Only if an anchor uses this profile, leave out both, and also Yaw and FaceParent. " : "")) + onlyOne,
                    forbiddenChild: central ? "Offset" : null);
                line.Field(Fields.Distance, "How far away from the parent the first grid is placed. It can be on any side.",
                    central ? "It is in the middle of the cluster." : "Use Offset instead.",
                    central ? Presence.Forbidden : Presence.Conditional, "Not allowed together with Offset. " + Ring, units: "metres");
                Heading(line, central);
                line.Field(Fields.Direction, "Which way the row runs, seen from its first grid: 0 is ahead, 90 to the right, 180 behind it, 270 to the left.", NumberText(Fields.Direction.Fallback) + ".",
                    units: "degrees");
                line.Field(Fields.Gap, "How much space is between two grids of the row.", NumberText((float)Fields.Gap.Fallback.Min) + ".",
                    constraints: BothEnds, units: "metres");
            }
            Geometry();
        }

        private static void Targets(SchemaElement e)
        {
            e.Field(Fields.Ref, "The id of the structure or pool to place.", "Use Entry elements instead.",
                Presence.Conditional, "Not allowed together with Entry elements." + (e.Name == "Anchor" ? " " + AnchorPool : ""));
            e.Field(Fields.Profile, "The SlotProfile that it takes values from.", "None.",
                constraints: (e.Name == "Slot" ? "If there is no profile with this id, the slot isn't used, and neither is its parent, unless the slot itself has Required=\"false\"." : ""));
            SlotValues(e);
        }

        private static void Heading(SchemaElement e, bool anchor)
        {
            e.Field(Fields.HeadingYaw, "Which way the first grid faces. " + Facing,
                anchor ? "A random direction." : AnyWay,
                anchor ? Presence.Forbidden : Presence.Optional, units: "degrees");
            FaceParent(e, anchor);
        }

        private static void FaceParent(SchemaElement e, bool anchor)
        {
            e.Field(Fields.FaceParent, anchor ? "Not needed, as an anchor has no parent to face." : "With true, the front of the grid points at the parent.", BooleanText(Fields.FaceParent.Fallback) + ".",
                constraints: anchor ? "Only false is allowed." : "A Yaw then turns it further from there.",
                onlyChoice: anchor ? BooleanText(false) : null);
        }

        private static void Geometry()
        {
            foreach (string parent in new[] { "Structure", "Entry", "Pinned" })
            {
                bool pinned = parent == "Pinned";
                string loss = pinned ? PlacementLost : PieceLost;
                string prefab = parent == "Entry" ? " " + EntryWithPrefab : "";
                string pair = "Always write both Up and Forward, at a right angle to each other. "
                    + (pinned ? "Not allowed together with Yaw or OnGround=\"true\"." : "Not allowed together with Yaw.") + prefab;
                foreach (string name in new[] { "Up", "Forward" })
                {
                    string side = name == "Up" ? "top" : "front";
                    Vector(parent, name, pinned ? "Which way the " + side + " of the grid points, seen from the parent."
                            : "Which side of the prefab is its " + side + ", as a direction along the axes of its blocks.",
                        pinned ? "The grid is turned by Yaw, otherwise it faces the same way as the parent." : "Scrapyard finds it in the prefab, and Yaw can correct the front.",
                        loss, ContentRules.Direction, pair, true);
                }
                if (pinned) continue;
                Element(parent, "Footprint", "Your own box for the grid, instead of the box around all its blocks. Use it for a grid with a long overhang, such as a crane.",
                    "The box around all blocks is used.", loss, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "Write two opposite corners of the box, Min and Max. They are measured from the middle of the bottom of the box around all blocks. Each value of Min must be smaller than the same value of Max. The middle of the bottom of your box becomes the new pivot." + prefab);
                Vector(parent, "Pivot", "Moves the pivot, the point by which the grid is placed.", "The pivot is the middle of the bottom of the box.", loss,
                    ContentRules.Pivot, "Measured from the middle of the bottom of the box." + prefab);
            }
            foreach (string corner in new[] { "Min", "Max" })
                Vector("Footprint", corner, "The corner of the box with the " + (corner == "Min" ? "smaller values: at the bottom left, in front." : "larger values: at the top right, behind."), "The structure isn't used, as a Footprint needs both corners.", PieceLost,
                    ContentRules.Corner, "Measured from the middle of the bottom of the box around all blocks.");
            Vector("Pinned", "Offset", "The spot for the grid, measured from the pivot of the parent.", "The placement isn't used, as Pinned needs an Offset.",
                PlacementLost, ContentRules.PinnedOffset, "With OnGround=\"true\", y isn't used and you can leave it out.");
            Vector("Line", "Offset", "A fixed spot for the first grid, measured from the pivot of the parent.",
                "Use Distance instead.", PlacementLost,
                ContentRules.LineOffset, "Not allowed together with Distance, or for an anchor. y isn't used, as the grid stands on the ground. If the first grid finds no room, the later ones are still placed.");
        }

        private static void Vector(string parent, string name, string purpose, string missing,
            string invalid, VectorRule shape, string constraints, bool direction = false)
        {
            var use = parent == "Entry" ? Presence.Conditional : shape.Use;
            var vector = Element(parent, name, purpose, missing, invalid, use, constraints);
            foreach (string axis in new[] { "x", "y", "z" })
            {
                Presence component = shape.Component(axis);
                vector.Field(axis, ContentRules.Number, axis == "x" ? "To the right. A negative number is to the left." : axis == "y" ? "Up. A negative number is down." : "Backwards. A negative number is forwards.",
                    component == Presence.Conditional ? "Required, but not with OnGround=\"true\"."
                        : component == Presence.Optional ? "Nothing changes, as it isn't used." : "Required.", component,
                    units: direction ? null : "metres");
            }
        }
    }
}
