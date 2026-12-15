using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Game;
using Scrapyard.Game.Content;
using Scrapyard.Game.Prefabs;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the whole content load in the game: the files of the example mod and of its
    /// add-on become a registry without errors, and the core's session loaded the same
    /// content at session start.
    /// </summary>
    public sealed class ExampleContentTest : IGameTest
    {
        // Four of the example's own and one the add-on adds.
        private const int AnchorEntries = 5;

        public string Name
        {
            get { return "example-content-loads"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            var label = ContentSchema.Find("Theme", "Signal")?.Attribute("Label");
            if (label == null || label.Kind != ValueKind.Label || label.Maximum != DefinitionBuilder.MaxLabelBytes ||
                ContentSchema.Find("Anchor", "Scatter")?.Use != Presence.Forbidden)
            {
                context.Message = "Missing signal label or anchor restriction in the content schema";
                return GameTestStatus.Failed;
            }
            context.Message = Check(ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs)), "a fresh load")
                ?? Check(ScrapyardSession.Content, "the session's content");
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check(ContentRegistry registry, string which)
        {
            if (registry == null)
                return which + " is missing";

            // The example mods are meant to load without a word, warnings included: some
            // can only come from the real prefab files.
            foreach (ContentMessage message in registry.Log.Messages)
                return which + " has a message: " + message;

            ThemeDef farm;
            if (!registry.Themes.TryGetValue("ScrapyardExample/Farm", out farm))
                return which + " has no theme 'ScrapyardExample/Farm'. " + registry.Summary;

            PoolDef anchors;
            if (!registry.Pools.TryGetValue(farm.Anchor.Ref, out anchors))
                return which + ": the anchor pool '" + farm.Anchor.Ref + "' is missing";
            if (anchors.Entries.Count != AnchorEntries)
                return which + ": the anchor pool has " + anchors.Entries.Count + " entries, expected " + AnchorEntries;

            if (!registry.Themes.ContainsKey("ScrapyardExampleAddOn/Paddock"))
                return which + " has no theme 'ScrapyardExampleAddOn/Paddock'. " + registry.Summary;

            return null;
        }
    }
}
