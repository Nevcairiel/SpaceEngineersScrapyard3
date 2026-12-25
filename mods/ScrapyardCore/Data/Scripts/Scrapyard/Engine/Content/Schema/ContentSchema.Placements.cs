namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string SlotLost = "An invalid optional slot is dropped. A failed required slot removes its owner, including a theme extended by its own mod. In another mod's extension it removes that extension's slots together.";
        private const string AnchorLost = "An invalid anchor rejects the theme.";
        private const string OnePlacement = "Choose at most one placement. A local placement replaces the entire profile placement.";
        private const string Ring = "Distances are edge to edge. Ranges include both ends.";
        private const string Rotation = "Clockwise as seen from above.";

        private static void SlotValues(SchemaElement e)
        {
            bool anchor = e.Name == "Anchor";
            string profile = e.Name == "SlotProfile" ? "" : "Try the slot profile, then ";
            e.Field(Fields.OptionalCount, "Number of pieces to request.", profile + NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: "Ranges include both ends. " + (anchor
                    ? "Multiple pieces require a line."
                    : "A pinned placement allows at most one piece. A maximum of zero leaves an ordinary slot valid but produces a warning because it places nothing."),
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorCount : null);
            e.Field(Fields.SlotChance, "Probability of using the entire slot.", profile + NumberText(Fields.Chance.Fallback) + ".",
                constraints: anchor ? "An anchor always participates."
                    : "Zero leaves an ordinary slot valid but produces a warning because it places nothing.",
                effectiveMinimum: anchor ? (float?)SlotRules.AnchorChance : null);
            e.Field(Fields.Spacing, "Minimum open ground to other pieces.", profile + "try Defaults.Spacing, then " + NumberText(ContentDefaults.Spacing) + ".",
                units: "m");
            e.Field(Fields.Required, "Makes successful placement necessary for the parent to stand.",
                anchor ? "Anchors are always necessary." : profile + BooleanText(ContentDefaults.Required) + ".",
                anchor ? Presence.Ineffective : Presence.Optional,
                anchor ? "Explicit Required warns and has no effect on a valid anchor."
                    : e.Name == "SlotProfile" ? "One placed piece of the slot is enough. Applies when the slot omits Required."
                    : "One placed piece of the slot is enough. An unreadable Required counts as true. If Required is omitted and the named profile is malformed or missing, the slot also counts as required.");
            e.Field(Fields.Poses, "Lets each piece draw one of its structure's poses.", profile + BooleanText(ContentDefaults.Poses) + ".",
                constraints: "With false the pieces come as built. "
                    + (anchor ? "Use it when a theme's slot is pinned to an anchor that has poses." : "Slots that the pieces have themselves aren't affected."));
        }

        private static void Placements()
        {
            foreach (string parent in new[] { "Theme", "Structure", "Entry" })
            {
                string purpose = parent == "Theme" ? "Places pieces relative to the anchor. Extensions can add slots."
                    : parent == "Entry" ? "Adds children to an inline prefab. Forbidden on Ref entries."
                    : "Adds children relative to this structure.";
                var slot = Element(parent, "Slot", purpose, "No additional pieces.", SlotLost,
                    parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "Supply Ref or inline entries and one placement directly or through a profile.", repeatable: true);
                Targets(slot);
            }
            var anchor = Element("Theme", "Anchor", "Selects the central piece or row at the site.",
                "Required on a definition and forbidden on an extension.", AnchorLost, Presence.Conditional,
                "Supply Ref or inline entries. The only possible placement is a Line, including through a profile. " + AnchorPool);
            Targets(anchor);

            foreach (string parent in new[] { "Slot", "SlotProfile", "Anchor" })
            {
                bool central = parent == "Anchor";
                string loss = central ? AnchorLost : parent == "Slot" ? SlotLost : ProfileLost;
                string missing = parent == "Slot" ? "Choose another placement or inherit the profile placement."
                    : central ? "Default to one central piece unless a profile supplies a line." : "No placement of this kind is supplied.";
                var scatter = Element(parent, "Scatter", "Places a piece in a ring around its parent.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional, OnePlacement);
                scatter.Field(Fields.ScatterDistance, "Clearance between footprints.", "Required.",
                    constraints: Ring + " Above " + ContentRules.ScatterWarning + " m the loader warns but accepts the distance.", units: "m");
                scatter.Field(Fields.Yaws, "Turns the piece from its parent's heading or from facing the parent.",
                    "Random unless facing the parent, then 0.", constraints: Rotation + " " + OneOfThem, units: "degrees");
                FaceParent(scatter, false);

                var pinned = Element(parent, "Pinned", "Places a single piece in the parent's frame.",
                    missing, loss, central ? Presence.Forbidden : Presence.Optional,
                    OnePlacement + " Unless OnGround is true, every selectable target must be fully dynamic, even through nested pools. A foreign pool extension that adds a static target loses the offending entry.");
                pinned.Field(Fields.OnGround, "Places the piece on terrain at the given horizontal offset. Required for pieces with a static grid.",
                    BooleanText(Fields.OnGround.Fallback) + ". Use all three offset components and the parent's frame.");
                pinned.Field(Fields.Yaws, "Turns clockwise around the parent's local Up for a fixed pin, or from the parent's level heading on ground.",
                    "Follow the parent unless fixed axes are given.", Presence.Conditional,
                    "Use Yaw or the pair Forward and Up. Ground placement allows only Yaw. A right turn is 90. " + OneOfThem, units: "degrees");

                var line = Element(parent, "Line", "Places a row from the first piece in its own frame.",
                    missing, loss, constraints: OnePlacement + (central
                        ? " The first piece starts at the site with random heading. No Offset, Distance or Yaw."
                        : " A non-anchor line needs exactly one of Distance and Offset. An anchor uses neither."),
                    forbiddenChild: central ? "Offset" : null);
                line.Field(Fields.Distance, "Ring for the first piece.",
                    central ? "Start at the site." : "Supply Offset unless used as an anchor.",
                    central ? Presence.Forbidden : Presence.Conditional, Ring, units: "m");
                Heading(line, central);
                line.Field(Fields.Direction, "Row direction from the first piece's forward.", NumberText(Fields.Direction.Fallback) + ".",
                    constraints: Rotation, units: "degrees");
                line.Field(Fields.Gap, "Space between consecutive footprints.", NumberText((float)Fields.Gap.Fallback.Min) + ".",
                    constraints: Ring, units: "m");
            }
            Geometry();
        }

        private static void Targets(SchemaElement e)
        {
            e.Field(Fields.Ref, "Pool or structure to place.", "List inline entries instead.",
                Presence.Conditional, "Excludes inline entries." + (e.Name == "Anchor" ? " " + AnchorPool : ""));
            e.Field(Fields.Profile, "Supplies missing scalar values and placement.", "No profile.",
                constraints: (e.Name == "Slot" ? "If the profile cannot be read or found, an omitted Required counts as true." : ""));
            SlotValues(e);
        }

        private static void Heading(SchemaElement e, bool anchor)
        {
            e.Field(Fields.HeadingYaw, "Turns the first piece from its parent's heading or from facing the parent.",
                anchor ? "Random." : "Random unless facing the parent, then 0.",
                anchor ? Presence.Forbidden : Presence.Optional, Rotation, units: "degrees");
            FaceParent(e, anchor);
        }

        private static void FaceParent(SchemaElement e, bool anchor)
        {
            e.Field(Fields.FaceParent, "Faces the parent before applying yaw.", BooleanText(Fields.FaceParent.Fallback) + ".",
                constraints: anchor ? "Only false is valid on an anchor." : "An anchor has no parent and cannot use true.",
                onlyChoice: anchor ? BooleanText(false) : null);
        }

        private static void Geometry()
        {
            foreach (string parent in new[] { "Structure", "Entry", "Pinned" })
            {
                bool pinned = parent == "Pinned";
                string loss = pinned ? "The pinned placement is invalid." : PieceLost;
                string frame = pinned ? "the parent piece's frame" : "the prefab main grid's block axes";
                string pair = "Give both Up and Forward. Minimum length " + NumberText(ValueParser.MinDirectionLength)
                    + ", maximum absolute normalized dot product " + NumberText(ValueParser.MaxDirectionDot) + ". "
                    + (pinned ? "Forbidden with Yaw or OnGround true." : "Excludes Yaw. Requires a prefab.");
                foreach (string name in new[] { "Up", "Forward" })
                    Vector(parent, name, name + " direction in " + frame + ".",
                        pinned ? "Use Yaw or follow the parent's axes." : "Use Yaw or the prefab's orientation.", loss, ContentRules.Direction, pair, true);
                if (pinned) continue;
                Element(parent, "Footprint", "Overrides the measured box with two opposite corners.",
                    "Measure the prefab.", loss, parent == "Entry" ? Presence.Conditional : Presence.Optional,
                    "Corners are relative to the default pivot. Each Min component must be strictly below Max. The new box's bottom centre becomes the pivot.");
                Vector(parent, "Pivot", "Offsets the computed pivot.", "Use the computed pivot.", loss,
                    ContentRules.Pivot, "Requires a prefab.");
            }
            foreach (string corner in new[] { "Min", "Max" })
                Vector("Footprint", corner, corner + " corner of the footprint box.", "Required.", PieceLost,
                    ContentRules.Corner, "Measured in the piece frame.");
            Vector("Pinned", "Offset", "Position in the parent piece's frame.", "Required.",
                "The pinned placement is invalid.", ContentRules.PinnedOffset, "Use x, y and z for a fixed pin. On ground use level x and z. Height is ignored.");
            Vector("Line", "Offset", "Horizontal position of the first piece in the parent's frame.",
                "Supply Distance unless this is an anchor.", "The line is invalid.",
                ContentRules.LineOffset, "Excludes Distance. Forbidden on anchors. Height is ignored. When the first piece finds no room there, the later ones are still tried at their places.");
        }

        private static void Vector(string parent, string name, string purpose, string missing,
            string invalid, VectorRule shape, string constraints, bool direction = false)
        {
            var use = parent == "Entry" ? Presence.Conditional : shape.Use;
            var vector = Element(parent, name, purpose, missing, invalid, use, constraints);
            foreach (string axis in new[] { "x", "y", "z" })
            {
                Presence component = shape.Component(axis);
                vector.Field(axis, ContentRules.Number, axis + " component of the " + (direction ? "direction." : "position."),
                    component == Presence.Conditional ? "Required unless OnGround is true, then ignored."
                        : component == Presence.Optional ? "Ignored." : "Required.", component,
                    units: direction ? null : "m");
            }
        }
    }
}
