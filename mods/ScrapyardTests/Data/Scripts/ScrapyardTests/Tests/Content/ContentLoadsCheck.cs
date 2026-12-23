using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Game;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// The content of the mod under check became definitions without an error. Everything the
    /// load had to say goes to Messages.txt in the mod's storage, one line for each message;
    /// the script judges the warnings.
    /// </summary>
    public sealed class ContentLoadsCheck : IGameTest
    {
        private const string MessagesFile = "Messages.txt";

        private readonly ContentRequest _request;

        public ContentLoadsCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-loads"; }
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
        private string Check()
        {
            ContentRegistry registry = ScrapyardSession.Content;
            if (registry == null)
                return "the session has no content";

            string firstError = null;
            var text = new StringBuilder();
            foreach (ContentMessage message in registry.Log.Messages)
            {
                string line = message.ToString().Replace("\r\n", " ").Replace('\n', ' ');
                text.Append(line).Append('\n');
                if (firstError == null && message.Severity == ContentSeverity.Error)
                    firstError = line;
            }

            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(MessagesFile, typeof(ContentLoadsCheck)))
                writer.Write(text.ToString());

            if (firstError != null)
                return "the content has errors, " + registry.Log.ErrorCount + " in all, the first: " + firstError;
            if (!registry.Mods.Exists(mod => mod.Id == _request.Mod))
                return "no content of a mod '" + _request.Mod + "' was loaded. " + registry.Summary;

            string prefix = _request.Mod + ContentIds.Separator;
            if (!HasOf(registry.Structures.Keys, prefix) && !HasOf(registry.Pools.Keys, prefix) && !HasOf(registry.Themes.Keys, prefix))
                return "the mod '" + _request.Mod + "' has no structure, pool or theme. " + registry.Summary;

            foreach (string id in _request.Only)
            {
                if (!registry.Structures.ContainsKey(prefix + id))
                    return "the mod '" + _request.Mod + "' has no structure '" + id + "' to check";
            }

            return null;
        }

        private static bool HasOf(IEnumerable<string> keys, string prefix)
        {
            foreach (string key in keys)
            {
                if (key.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }
    }
}
