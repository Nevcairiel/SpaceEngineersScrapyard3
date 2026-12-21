using System.Globalization;

namespace Scrapyard.Engine.Content.Schema
{
    public static partial class ContentSchema
    {
        private const string RuleLost = "An invalid rule is skipped. Other rules remain available.";
        private const string ProcessingLost = "A malformed selector rejects the processing set and affected structures.";
        private const string UnknownBlock = "An unknown block type or subtype warns and matches nothing. The rule stays in use.";
        private const string SelectorIssue = ProcessingLost + " " + UnknownBlock;
        private const string ConditionLost = "Invalid conditions cost the enclosing definition, entry or slot. Invalid defaults exclude the mod.";

        private static void Filters()
        {
            foreach (string parent in new[] { "Defaults", "Theme", "Entry", "Anchor", "Slot" })
            {
                bool theme = parent == "Theme";
                string loss = parent == "Defaults" ? ModLost : parent == "Anchor" ? AnchorLost
                    : parent == "Entry" ? "The entry is skipped." : theme ? "The theme is rejected." : SlotLost;
                Element(parent, "Conditions", "Limits where " + (parent == "Defaults" ? "themes in this mod" : "the enclosing " + parent)
                    + " can appear.", theme ? "Use Defaults.Conditions, then allow any site." : "No additional restriction.",
                    loss, theme ? Presence.Conditional : Presence.Optional,
                    (theme ? ThemeOnly + " " : "") + "An empty element explicitly allows any site.");
            }
            var air = Element("Conditions", "Atmosphere", "Filters planets by the presence of atmosphere.",
                "Any.", ConditionLost);
            air.Field(Fields.Atmosphere, "Planet atmosphere requirement.", "Required when the element is present.",
                constraints: "Trim outer whitespace. Compare the remaining text exactly.");
            var planets = Element("Conditions", "Planets", "Filters planet generator IDs.",
                "Any planet.", ConditionLost, constraints: "Blocked wins over Allowed. Overlap can produce a warning.");
            planets.Field("Allowed", ContentRules.List, "Restricts selection to the listed planets.", "Any planet.",
                constraints: "Comma-separated. Empty means unrestricted.");
            planets.Field("Blocked", ContentRules.List, "Excludes the listed planets.", "None.",
                constraints: "Comma-separated. Empty means none.");
        }

        private static void Sets(string root)
        {
            Id(Element(root, "LootRules", "Defines inventory filling rules.", "No such loot set.",
                "An invalid set is unavailable. A missing loot set does not remove a structure.", repeatable: true));
            Id(Element(root, "DatapadSet", "Defines weighted messages for inventory drops.", "No such datapad set.",
                "Rules that name a missing set keep their other loot.", repeatable: true));
            Id(Element(root, "ProcessingRules", "Defines prefab block removals and inventory clearing.",
                "No such processing set.", ProcessingLost, repeatable: true));
        }

        private static void Rules()
        {
            var rule = Element("LootRules", "Rule", "Fills matching blocks using a game container definition. Rules run in order and fill each block at most once.",
                "No blocks are filled by this rule.", RuleLost, constraints: "Choose exactly one of Count and Fraction.", repeatable: true);
            rule.Field(Fields.Container, "Game container type ID.", "Required.",
                invalid: "A missing container type or one without items removes the rule.");
            rule.Field(Fields.OptionalCount, "Number of matching blocks to fill.", "Supply Fraction.",
                Presence.Conditional, "Ranges include both ends. Excludes Fraction.", units: "blocks");
            rule.Field(Fields.Fraction, "Share of matching blocks to fill.", "Supply Count.",
                Presence.Conditional, "Excludes Count.");
            var block = Element("Rule", "Block", "Selects eligible blocks. Any matching selector suffices.",
                "At least one Block is required.", RuleLost, ContentRules.MinimumBlocks > 0 ? Presence.Required : Presence.Optional, repeatable: true);
            block.Field(Fields.BlockType, "Block type, such as CargoContainer.", "Required.",
                invalid: "A missing or empty Type removes the rule. " + UnknownBlock);
            block.Field("Subtype", ContentRules.Text, "Narrows selection to a subtype.", "All subtypes.", constraints: "Empty also matches all subtypes.", invalid: UnknownBlock);

            var drop = Element("Rule", "Datapads", "Adds datapads to this rule's loot.", "No datapads.",
                "Invalid drops are removed. The rest of the rule remains.");
            drop.Field(Fields.From, "Datapad set to draw from.", "Required.");
            drop.Field(Fields.Chance, "Probability of adding datapads per structure.", NumberText(Fields.Chance.Fallback) + ".");
            drop.Field(Fields.Count, "Number of datapads to add.", NumberText(Fields.Count.Fallback.Min) + ".",
                constraints: "Ranges include both ends.", units: "datapads");

            var pad = Element("DatapadSet", "Datapad", "One weighted message.",
                "A set without messages drops nothing.", "A bad message is skipped.",
                constraints: "Title and cleaned body together allow " + DatapadText.MaxBytes.ToString(CultureInfo.InvariantCulture)
                    + " UTF-8 bytes. Use Basic Multilingual Plane characters.", repeatable: true);
            pad.Field(Fields.Title, "Name shown in the inventory.", "Required.",
                constraints: "Double literal braces. Placeholders are reserved.",
                units: "UTF-16 units after cleaning");
            pad.Field(Fields.Weight, "Relative chance of picking this message.", NumberText(Fields.Weight.Fallback) + ".", constraints: WeightRule);
            pad.Field(null, ContentRules.Body, "Message body.", "Required.",
                constraints: "Nonblank after removing indentation and outer blank lines. Double literal braces. Placeholders are reserved.",
                units: "UTF-16 units after cleaning");

            foreach (string action in new[] { "RemoveBlocks", "ClearInventories" })
            {
                bool remove = action == "RemoveBlocks";
                var selector = Element("ProcessingRules", action, remove ? "Removes matching blocks." : "Empties inventories on matching blocks.",
                    remove ? "No removals from this rule." : "No clearing from this rule.", ProcessingLost,
                    constraints: "Match every nonempty field. " + (remove ? "Supply at least one selector."
                        : "Omit all selectors to clear every block. An explicitly all-empty selector is invalid."), repeatable: true);
                selector.Field("Name", ContentRules.Text, "Block custom name.", "Any name.");
                selector.Field("Type", ContentRules.Text, "Block type.", "Any type.", invalid: SelectorIssue);
                selector.Field("Subtype", ContentRules.Text, "Block subtype.", "Any subtype.", invalid: SelectorIssue);
            }
        }
    }
}
