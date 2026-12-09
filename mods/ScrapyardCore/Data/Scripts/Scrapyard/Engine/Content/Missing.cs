using System.Collections.Generic;

namespace Scrapyard.Engine.Content
{
    /// <summary>
    /// Says why a reference leads nowhere. mods: every mod with a manifest id, by it, with
    /// null for one whose content is left out.
    /// </summary>
    public static class Missing
    {
        /// <summary>
        /// The mod a key belongs to when that mod's content isn't there: the mod is not
        /// loaded, or it is left out. Null when the mod is there.
        /// </summary>
        public static string Mod(string key, IDictionary<string, ModContent> mods)
        {
            string owner = ContentIds.ModOf(key);
            ModContent content;
            return mods.TryGetValue(owner, out content) && content != null ? null : owner;
        }

        /// <summary>"which is not loaded", or what else is the matter with a mod that isn't there.</summary>
        public static string ModState(string mod, IDictionary<string, ModContent> mods)
        {
            return mods.ContainsKey(mod) ? "whose content is not used (see its error)" : "which is not loaded";
        }

        /// <summary>
        /// Why nothing of these kinds has the key that a reference written in the given mod
        /// stands for. attribute: where the reference is written, for the hint.
        /// </summary>
        public static string Why(string key, string word, string mod, string attribute, IDictionary<string, ModContent> mods, params string[] kinds)
        {
            string owner = ContentIds.ModOf(key);
            string id = ContentIds.IdOf(key);
            ModContent content;
            if (!mods.TryGetValue(owner, out content))
                return "no loaded mod has the id '" + owner + "'";
            if (content == null)
                return "the content of mod '" + owner + "' is not used (see its error)";

            foreach (string kind in kinds)
            {
                if (content.IsRejected(kind, id))
                    return (kinds.Length == 1 ? "the " + word + " " : "") + "'" + ContentIds.Shown(key, mod) + "' has an error of its own and is not used";
            }

            // Leaving out the mod id is the likely mistake.
            string hint = "";
            if (owner == mod)
            {
                foreach (ModContent other in mods.Values)
                {
                    if (other != null && other.Id != mod && other.HasUsable(id, kinds))
                    {
                        hint = " (mod '" + other.Id + "' has one of that id; to mean that one, write " + attribute + "=\"" + ContentIds.Key(other.Id, id) + "\")";
                        break;
                    }
                }
            }

            return (owner == mod ? "no " + word + " has the id '" + id + "'" : "mod '" + owner + "' has no " + word + " with the id '" + id + "'") + hint;
        }
    }
}
