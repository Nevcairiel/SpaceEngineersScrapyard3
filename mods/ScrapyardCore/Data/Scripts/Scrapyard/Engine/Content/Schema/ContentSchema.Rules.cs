using System.Globalization;

namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string RuleLost = "This rule isn't used. The other rules still work.";
        private const string ProcessingLost = "The whole set isn't used, and neither is any structure that uses it, also through its Profile or Defaults.";
        private const string UnknownBlock = "A type or subtype that the game doesn't have gives a warning and matches nothing.";
        private const string UnknownPlanet = "A mistyped name matches no planet, and you get no warning.";
        private const string Braces = "To show { or }, write it twice: {{ or }}.";
        private const string ConditionLost = "Whatever has these conditions isn't used. For the conditions in Defaults, that is your whole mod.";

        private static void Filters()
        {
            foreach (string parent in new[] { "Defaults", "Theme", "Entry", "Anchor", "Slot" })
            {
                bool theme = parent == "Theme";
                string loss = parent == "Defaults" ? ModLost : parent == "Anchor" ? AnchorLost
                    : parent == "Entry" ? "The entry isn't used." : theme ? "The theme isn't used." : SlotLost;
                Element(parent, "Conditions", parent == "Defaults" ? "The planets on which the themes of your mod can spawn." : "The planets on which it can spawn.",
                    theme ? "From Defaults, otherwise every planet." : "Every planet.",
                    loss, theme ? Presence.Conditional : Presence.Optional,
                    (theme ? "They replace all Conditions from Defaults. " : "") + "Conditions with nothing in them allow every planet." + (theme ? " " + ThemeOnly : ""));
            }
            var air = Element("Conditions", "Atmosphere", "Whether the planet needs an atmosphere. Required: it must have one. Forbidden: it must not have one. Any: both are fine.",
                "Both are fine.", ConditionLost);
            air.Field(Fields.Atmosphere, ContentRules.Atmosphere.Description + ", with these capital letters.", "Required.",
                constraints: "Spaces around the word don't matter.");
            var planets = Element("Conditions", "Planets", "The kinds of planet on which it can spawn, such as EarthLike or Mars.",
                "Every planet.", ConditionLost, constraints: "Write the kind of planet, not the name a player gave it. A planet that is both in Allowed and in Blocked is blocked.");
            planets.Field("Allowed", ContentRules.List, "Only these planets.", "All planets.",
                constraints: "Empty means all planets too.", invalid: UnknownPlanet);
            planets.Field("Blocked", ContentRules.List, "Not these planets.", "None.",
                constraints: "Empty means none too.", invalid: UnknownPlanet);
        }

        private static void Sets(string root)
        {
            Id(Element(root, "LootRules", "A named set of rules that fill containers with loot.", "Your mod has no loot rules of its own.",
                "The set isn't used. Themes and structures that name it still spawn, but get no loot from it.", repeatable: true));
            Id(Element(root, "DatapadSet", "A named set of texts for datapads, which players can find as loot.", "Your mod has no datapads of its own.",
                "The set isn't used. Loot rules that name it still give their other loot.", repeatable: true));
            Id(Element(root, "ProcessingRules", "A named set of rules that change a prefab when it spawns.",
                "Your mod has no such rules of its own.", ProcessingLost, repeatable: true));
        }

        private static void Rules()
        {
            var rule = Element("LootRules", "Rule", "Fills certain blocks with items from a container type.",
                "The set fills nothing.", RuleLost, constraints: "Rules are used in the order you write them, and each block is filled only once. Needs either Count or Fraction.", repeatable: true);
            rule.Field(Fields.Container, "The container type, which says what items there can be. Write its SubtypeId, from your own Data/ContainerTypes.sbc or from the game.", "Required.",
                invalid: "This rule isn't used. That is also so if the container type has no items.");
            rule.Field(Fields.OptionalCount, "How many of the matching blocks are filled in each grid, together with its subgrids.", "Use Fraction instead.",
                Presence.Conditional, BothEnds + " Not allowed together with Fraction.");
            rule.Field(Fields.Fraction, "Which share of the matching blocks is filled in each grid, together with its subgrids. 0.5 is half of them.", "Use Count instead.",
                Presence.Conditional, "Any number above 0 fills at least one block. Not allowed together with Count.");
            var block = Element("Rule", "Block", "A type of block that this rule fills.",
                "The rule isn't used, as it needs at least one Block.", RuleLost, ContentRules.MinimumBlocks > 0 ? Presence.Required : Presence.Optional,
                "If you write several, the rule fills blocks that match any of them.", repeatable: true);
            block.Field(Fields.BlockType, "The type of the block, such as CargoContainer.", "Required.",
                invalid: "If it is empty, this rule isn't used. " + UnknownBlock);
            block.Field("Subtype", ContentRules.Text, "Only blocks with this subtype.", "All subtypes.", constraints: "Empty means all subtypes too.", invalid: UnknownBlock);

            var drop = Element("Rule", "Datapads", "Adds datapads to the loot of this rule.", "No datapads.",
                "There are no datapads. The rule still gives its other loot.");
            drop.Field(Fields.From, "The DatapadSet that has the texts.", "Required.");
            drop.Field(Fields.Chance, "The chance that a grid gets any datapads.", NumberText(Fields.Chance.Fallback) + ".", constraints: "0.5 means 50 %.");
            drop.Field(Fields.Count, "How many datapads the grid then gets. Each goes into a different container.", NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: BothEnds);

            var pad = Element("DatapadSet", "Datapad", "One datapad of the set, with its title and text.",
                "The set gives nothing.", "This datapad isn't used.",
                constraints: "Title and text together can have at most " + DatapadText.MaxBytes.ToString(CultureInfo.InvariantCulture)
                    + " bytes. A plain letter counts as one byte, a letter such as ä as two. Emoji aren't allowed.", repeatable: true);
            pad.Field(Fields.Title, "The name of the datapad in the inventory.", "Required.",
                constraints: Braces);
            pad.Field(Fields.Weight, "How often this datapad is picked, compared with the others of the set.", NumberText(Fields.Weight.Fallback) + ".", constraints: WeightRule);
            pad.Field(null, ContentRules.Body, "What the player reads on the datapad.", "Required.",
                constraints: "You can indent the lines, as the indentation isn't shown. " + Braces + " Don't write a comment inside the text.");

            foreach (string action in new[] { "RemoveBlocks", "ClearInventories" })
            {
                bool remove = action == "RemoveBlocks";
                var selector = Element("ProcessingRules", action, remove ? "Removes blocks from the prefab." : "Empties the inventories of blocks.",
                    remove ? "No blocks are removed." : "The items that were saved in the prefab stay in it.", ProcessingLost,
                    constraints: (remove ? "Needs at least one of Name, Type and Subtype." : "Without Name, Type and Subtype it empties every block. If you write any of them, at least one can't be empty.")
                        + " If you write more than one, a block must match all of them. Capital letters matter.", repeatable: true);
                selector.Field("Name", ContentRules.Text, "The name that the block was given in the terminal, as saved in the prefab.", "Any name.", constraints: "A block that was never renamed has no name here.",
                    invalid: "If no block has this name, nothing happens, and you get no warning.");
                selector.Field("Type", ContentRules.Text, "The type of the block, such as Warhead.", "Any type.", invalid: UnknownBlock);
                selector.Field("Subtype", ContentRules.Text, "The subtype of the block.", "Any subtype.", invalid: UnknownBlock);
            }
        }
    }
}
