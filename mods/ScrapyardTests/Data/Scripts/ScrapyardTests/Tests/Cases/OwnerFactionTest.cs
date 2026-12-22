using Scrapyard.Engine.Content;
using Scrapyard.Engine.Spawning;
using Scrapyard.Game;
using Scrapyard.Game.Content;
using Scrapyard.Game.Prefabs;
using Scrapyard.Game.Spawning;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the owner faction in the game: the example mod's faction definition made the
    /// faction SCRAP with a founder before the session checked its themes, and a theme whose
    /// faction the world doesn't have is disabled.
    /// </summary>
    public sealed class OwnerFactionTest : IGameTest
    {
        private static readonly string[] Themes = { "ScrapyardExample/Farm", "ScrapyardExample/Works", "ScrapyardExampleAddOn/Paddock" };

        public string Name
        {
            get { return "owner-faction-found"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = Check();
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // Returns what is wrong, or null.
        private static string Check()
        {
            var factions = new GameFactions();
            long? founder = factions.FounderOf("SCRAP");
            if (founder == null)
                return "the world has no faction SCRAP";
            if (founder == 0)
                return "the faction SCRAP has no founder";
            if (factions.FounderOf("NOPE") != null)
                return "the world has a faction NOPE";

            // The session ran the check before the first tick.
            ContentRegistry session = ScrapyardSession.Content;
            if (!session.OwnersChecked)
                return "the session did not check the owners of its themes";
            foreach (string theme in Themes)
            {
                if (!session.Themes.ContainsKey(theme))
                    return "the session's content has no theme '" + theme + "'. " + session.Summary;
            }

            ContentRegistry fresh = ContentLoader.Load(new GameContentFiles(), new GameData(ScrapyardSession.Prefabs));
            if (fresh.OwnersChecked)
                return "content counts as checked before the check";
            fresh.Themes[Themes[1]].Owner = "NOPE";
            OwnerCheck.Apply(fresh, factions);
            if (fresh.Themes.ContainsKey(Themes[1]))
                return "the theme owned by NOPE is still there";
            if (fresh.Themes.Count != Themes.Length - 1)
                return "after the check " + fresh.Themes.Count + " themes are left, expected " + (Themes.Length - 1);
            if (fresh.Log.ErrorCount != 1 || !fresh.Log.Messages[0].Text.Contains("'NOPE' does not exist"))
                return "expected one error naming NOPE, got " + fresh.Log.ErrorCount + (fresh.Log.Messages.Count > 0 ? ": " + fresh.Log.Messages[0] : "");

            return null;
        }
    }
}
