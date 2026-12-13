using System.Collections.Generic;

namespace Scrapyard.Engine.Content.Xml
{
    /// <summary>The attribute and child element names one element may have.</summary>
    public sealed class KnownElement
    {
        public static readonly string[] None = new string[0];

        public string[] Attributes = None;
        public string[] Children = None;

        /// <summary>The children that may appear more than once.</summary>
        public string[] Repeatable = None;

        /// <summary>Whether the element holds text, such as a file path.</summary>
        public bool HasText;

        /// <summary>
        /// The design has the element, but this version doesn't read it yet. It is accepted
        /// with a warning, whatever it holds, so that content written to the design loads.
        /// </summary>
        public bool NotYet;
    }

    /// <summary>
    /// Every element name of the content schema with what it may contain. The game's
    /// serializer ignores names it doesn't know, so <see cref="UnknownNameScan"/> uses this
    /// table to report them. A unit test keeps it equal to the XML classes; mods can't use
    /// reflection to build it.
    /// </summary>
    public static class KnownNames
    {
        private static readonly Dictionary<string, KnownElement> Elements = Build();

        /// <summary>Null when no element has this name.</summary>
        public static KnownElement Find(string element)
        {
            KnownElement result;
            return element != null && Elements.TryGetValue(element, out result) ? result : null;
        }

        private static Dictionary<string, KnownElement> Build()
        {
            var content = new[] { "Structure", "Pool", "Theme", "LootRules", "DatapadSet", "ProcessingRules", "StructureProfile", "SlotProfile" };
            var structureValues = new[] { "GroundOffset", "MaxSlope", "MaxHeightVariation", "Processing", "Loot" };
            var structure = Join(structureValues, "Prefab", "Id", "Profile", "ForceStatic", "Yaw");
            var structureChildren = new[] { "Footprint", "Up", "Forward", "Pivot", "Slot" };
            var slotValues = new[] { "Count", "Chance", "Spacing", "Required" };
            var placements = new[] { "Scatter", "Pinned", "Line" };
            var slot = new KnownElement
            {
                Attributes = Join(slotValues, "Ref", "Profile"),
                Children = Join(placements, "Entry", "Conditions"),
                Repeatable = new[] { "Entry" },
            };
            var vector = new KnownElement { Attributes = new[] { "x", "y", "z" } };

            return new Dictionary<string, KnownElement>
            {
                { "ScrapyardManifest", new KnownElement { Attributes = new[] { "SchemaVersion", "Id" }, Children = Join(content, "File", "Defaults", "Settings"), Repeatable = Join(content, "File") } },
                { "ScrapyardContent", new KnownElement { Children = content, Repeatable = content } },
                { "File", new KnownElement { HasText = true } },
                { "Defaults", new KnownElement { Attributes = new[] { "Owner", "Loot", "Processing", "GroundOffset", "MaxSlope", "MaxHeightVariation", "Spacing" }, Children = new[] { "Conditions", "Signal" } } },
                { "Signal", new KnownElement { Attributes = new[] { "Enabled", "Label", "Colour" } } },
                { "Settings", new KnownElement { NotYet = true } },
                { "StructureProfile", new KnownElement { Attributes = Join(structureValues, "Id") } },
                { "SlotProfile", new KnownElement { Attributes = Join(slotValues, "Id"), Children = placements } },
                { "Structure", new KnownElement { Attributes = structure, Children = structureChildren, Repeatable = new[] { "Slot" } } },
                { "Pool", new KnownElement { Attributes = new[] { "Id", "Profile", "NothingWeight", "Mode" }, Children = new[] { "Entry" }, Repeatable = new[] { "Entry" } } },
                { "Entry", new KnownElement { Attributes = Join(structure, "Ref", "Weight"), Children = Join(structureChildren, "Conditions"), Repeatable = new[] { "Slot" } } },
                { "Slot", slot },
                { "Anchor", slot },
                { "Scatter", new KnownElement { Attributes = new[] { "Distance", "Yaw", "FaceParent" } } },
                { "Pinned", new KnownElement { Attributes = new[] { "OnGround", "Yaw" }, Children = new[] { "Offset", "Forward", "Up" } } },
                { "Line", new KnownElement { Attributes = new[] { "Distance", "Yaw", "FaceParent", "Direction", "Gap" }, Children = new[] { "Offset" } } },
                { "Theme", new KnownElement { Attributes = new[] { "Id", "Weight", "Mode", "Owner", "Loot" }, Children = new[] { "Anchor", "Slot", "Conditions", "Signal" }, Repeatable = new[] { "Slot" } } },
                { "Conditions", new KnownElement { Children = new[] { "Atmosphere", "Planets" } } },
                { "Atmosphere", new KnownElement { HasText = true } },
                { "Planets", new KnownElement { Attributes = new[] { "Allowed", "Blocked" } } },
                { "Footprint", new KnownElement { Children = new[] { "Min", "Max" } } },
                { "Offset", vector },
                { "Forward", vector },
                { "Up", vector },
                { "Pivot", vector },
                { "Min", vector },
                { "Max", vector },
                { "LootRules", new KnownElement { Attributes = new[] { "Id" }, Children = new[] { "Rule" }, Repeatable = new[] { "Rule" } } },
                { "Rule", new KnownElement { Attributes = new[] { "Container", "Count", "Fraction" }, Children = new[] { "Block", "Datapads" }, Repeatable = new[] { "Block" } } },
                { "Block", new KnownElement { Attributes = new[] { "Type", "Subtype" } } },
                { "Datapads", new KnownElement { Attributes = new[] { "From", "Chance", "Count" } } },
                { "DatapadSet", new KnownElement { Attributes = new[] { "Id" }, Children = new[] { "Datapad" }, Repeatable = new[] { "Datapad" } } },
                { "Datapad", new KnownElement { Attributes = new[] { "Title", "Weight" }, HasText = true } },
                { "ProcessingRules", new KnownElement { Attributes = new[] { "Id" }, Children = new[] { "RemoveBlocks", "ClearInventories" }, Repeatable = new[] { "RemoveBlocks", "ClearInventories" } } },
                { "RemoveBlocks", new KnownElement { Attributes = new[] { "Name", "Type", "Subtype" } } },
                { "ClearInventories", new KnownElement { Attributes = new[] { "Name", "Type", "Subtype" } } },
            };
        }

        private static string[] Join(string[] first, params string[] more)
        {
            var all = new List<string>(first);
            all.AddRange(more);
            return all.ToArray();
        }
    }
}
