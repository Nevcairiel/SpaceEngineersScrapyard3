using System.Globalization;

namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string RuleLost = "the rule is left out. The others stay.";
        private const string ProcessingLost = "the whole set is lost, with every structure that uses it.";
        private const string UnknownBlock = " type or subtype that the game doesn't have gives a warning and matches nothing.";
        private const string Braces = "Write {{ for { and }} for }.";
        private const string SelectorIssue = ProcessingLost + " A" + UnknownBlock;
        private const string ConditionLost = "what the conditions stand in is left out. In Defaults that is all content of the mod.";

        private static void Filters()
        {
            foreach (string parent in new[] { "Defaults", "Theme", "Entry", "Anchor", "Slot" })
            {
                bool theme = parent == "Theme";
                string loss = parent == "Defaults" ? ModLost : parent == "Anchor" ? AnchorLost
                    : parent == "Entry" ? "the entry is left out." : theme ? "the theme is left out." : SlotLost;
                Element(parent, "Conditions", parent == "Defaults" ? "On which planets the themes of this mod come." : "On which planets it comes.",
                    theme ? "from Defaults, else on every planet." : "on every planet.",
                    loss, theme ? Presence.Conditional : Presence.Optional,
                    (theme ? "Takes the place of all of the Conditions in Defaults. <Conditions /> allows every planet. " + ThemeOnly
                        : "<Conditions /> allows every planet."));
            }
            var air = Element("Conditions", "Atmosphere", "Whether the planet has to have an atmosphere (Required), must not have one (Forbidden), or both are fine (Any).",
                "both are fine.", ConditionLost);
            air.Field(Fields.Atmosphere, "One of the three words, with these capitals.", "Required.",
                constraints: "Spaces around it don't matter.");
            var planets = Element("Conditions", "Planets", "The kinds of planet, such as EarthLike or Mars, and not the name a player gave.",
                "on every planet.", ConditionLost, constraints: "Blocked wins over Allowed. Nothing warns you about a mistyped name.");
            planets.Field("Allowed", ContentRules.List, "Only on these planets, with commas between them.", "on all planets.",
                constraints: "Empty means on all.");
            planets.Field("Blocked", ContentRules.List, "Not on these planets, with commas between them.", "none.",
                constraints: "Empty means none.");
        }

        private static void Sets(string root)
        {
            Id(Element(root, "LootRules", "A named set of rules that fill containers.", "there is no such set.",
                "the set can't be used. What names it stays, but gets no loot from it.", repeatable: true));
            Id(Element(root, "DatapadSet", "A named set of texts for the datapads that loot can bring.", "there is no such set.",
                "the set can't be used. Rules that name it keep their other loot.", repeatable: true));
            Id(Element(root, "ProcessingRules", "A named set of rules that change a prefab as it is placed.",
                "there is no such set.", ProcessingLost, repeatable: true));
        }

        private static void Rules()
        {
            var rule = Element("LootRules", "Rule", "Fills matching blocks with what a container type gives.",
                "the set fills nothing.", RuleLost, constraints: "The rules apply in their order, and each block is filled once. Needs either Count or Fraction.", repeatable: true);
            rule.Field(Fields.Container, "The SubtypeId of a container type, from your own Data/ContainerTypes.sbc or the game's.", "Required.",
                invalid: "the rule is left out, also if the type has no items.");
            rule.Field(Fields.OptionalCount, "How many of the matching blocks are filled in each grid, subgrids included.", "Fraction says it.",
                Presence.Conditional, BothEnds + " Not together with Fraction.");
            rule.Field(Fields.Fraction, "Which share of the matching blocks is filled in each grid, such as 0.5 for half.", "Count says it.",
                Presence.Conditional, "Above 0 it fills at least one. Not together with Count.");
            var block = Element("Rule", "Block", "A type of block that is filled.",
                "Required.", RuleLost, ContentRules.MinimumBlocks > 0 ? Presence.Required : Presence.Optional,
                "With several it is enough if one matches.", repeatable: true);
            block.Field(Fields.BlockType, "The type of the block, such as CargoContainer.", "Required.",
                invalid: "the rule is left out. A" + UnknownBlock);
            block.Field("Subtype", ContentRules.Text, "Only this subtype.", "all subtypes.", constraints: "Empty means all subtypes too.", invalid: "a" + UnknownBlock);

            var drop = Element("Rule", "Datapads", "Adds datapads to the loot of this rule.", "no datapads.",
                "only the datapads are left out.");
            drop.Field(Fields.From, "The DatapadSet the texts come from.", "Required.");
            drop.Field(Fields.Chance, "The chance that a grid gets any.", NumberText(Fields.Chance.Fallback) + ".");
            drop.Field(Fields.Count, "How many it then gets, each in another container.", NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: BothEnds);

            var pad = Element("DatapadSet", "Datapad", "One text of the set.",
                "the set gives nothing.", "the datapad is left out.",
                constraints: "Title and text together take at most " + DatapadText.MaxBytes.ToString(CultureInfo.InvariantCulture)
                    + " bytes. A plain letter is one byte, ä two. No emoji.", repeatable: true);
            pad.Field(Fields.Title, "The name of the datapad in the inventory.", "Required.",
                constraints: Braces);
            pad.Field(Fields.Weight, "How often this text comes, compared with the others.", NumberText(Fields.Weight.Fallback) + ".", constraints: WeightRule);
            pad.Field(null, ContentRules.Body, "What the datapad says.", "Required.",
                constraints: "The indentation doesn't count. " + Braces + " Put no comment inside.");

            foreach (string action in new[] { "RemoveBlocks", "ClearInventories" })
            {
                bool remove = action == "RemoveBlocks";
                var selector = Element("ProcessingRules", action, remove ? "Removes blocks from the prefab." : "Empties the inventories of blocks.",
                    remove ? "no blocks are removed." : "what is saved in the prefab stays.", ProcessingLost,
                    constraints: "A block has to match all that you write, with the same capitals. " + (remove ? "Needs a Name, Type or Subtype."
                        : "Without any of them it empties every block. Those you write can't all be empty."), repeatable: true);
                selector.Field("Name", ContentRules.Text, "The name the block was given in the terminal, as saved in the prefab.", "any name.", constraints: "A block that was never renamed has none.");
                selector.Field("Type", ContentRules.Text, "The type of the block, such as Warhead.", "any type.", invalid: SelectorIssue);
                selector.Field("Subtype", ContentRules.Text, "The subtype of the block.", "any subtype.", invalid: SelectorIssue);
            }
        }
    }
}
