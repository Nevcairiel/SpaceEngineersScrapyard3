using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Spawning
{
    /// <summary>The world's factions, as far as the engine asks about them.</summary>
    public interface IFactions
    {
        /// <summary>The identity that founded the faction with this tag. Null: no faction has the tag. 0: it has no founder.</summary>
        long? FounderOf(string tag);

        /// <summary>
        /// Whether the identity is a player's. The game makes a mod's faction only when no faction
        /// has its tag, so a faction a player founded can hold the tag a theme names.
        /// </summary>
        bool IsPlayer(long identity);
    }

    /// <summary>
    /// Disables every theme whose grids could not be owned. The engine creates no faction:
    /// a content mod ships its own as a faction definition.
    /// </summary>
    public static class OwnerCheck
    {
        /// <summary>Takes every theme whose Owner faction is missing, has no founder or was founded by a player out of the registry, with one error each.</summary>
        public static void Apply(ContentRegistry registry, IFactions factions)
        {
            var disabled = new List<ThemeDef>();
            foreach (ThemeDef theme in registry.Themes.Values)
            {
                long? founder = factions.FounderOf(theme.Owner);
                if (founder == null)
                    registry.Log.Error(theme.At, "its Owner faction '" + theme.Owner + "' does not exist in this world. A content mod ships its faction as a faction definition with IsDefault (Data/Factions.sbc). The theme is disabled");
                else if (founder == 0)
                    registry.Log.Error(theme.At, "its Owner faction '" + theme.Owner + "' has no founder, so its grids would belong to nobody. The theme is disabled");
                else if (factions.IsPlayer(founder.Value))
                    registry.Log.Error(theme.At, "its Owner faction '" + theme.Owner + "' was founded by a player: a players' faction has the tag, so the game did not create the mod's own, and its grids would belong to that player. The theme is disabled");
                else
                    continue;

                var issue = registry.Log.Messages[registry.Log.Messages.Count - 1];
                issue.OwnerCheck = true;
                issue.Field = "Owner";
                issue.Input = theme.Owner;
                disabled.Add(theme);
            }

            foreach (ThemeDef theme in disabled)
                registry.RemoveTheme(theme);
        }
    }
}
