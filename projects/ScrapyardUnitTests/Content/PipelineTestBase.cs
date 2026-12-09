using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>Runs mods written in a test through every step of the content load.</summary>
    public abstract class PipelineTestBase
    {
        protected const string Scatter = "<Scatter Distance=\"5\" />";

        protected readonly ContentLog Log = new ContentLog();

        /// <summary>Mods "A", "B", "C" in load order, each with the given manifest content: built, resolved, merged, validated.</summary>
        protected ContentRegistry Load(params string[] modXmls)
        {
            var built = new List<ModContent>();
            var byId = new Dictionary<string, ModContent>();
            for (int i = 0; i < modXmls.Length; i++)
            {
                ModContent content = DefinitionBuilder.Build(TestContent.Read(Log, ((char)('A' + i)).ToString(), modXmls[i]), Log);
                if (content == null)
                    continue;
                built.Add(content);
                byId[content.Id] = content;
            }

            foreach (ModContent content in built)
                ValueResolver.Resolve(content, byId, Log);

            ContentRegistry registry = RegistryMerger.Merge(built, Log);
            ContentValidator.Run(registry);
            return registry;
        }

        protected List<ContentMessage> Errors
        {
            get { return Log.Messages.Where(m => m.Severity == ContentSeverity.Error).ToList(); }
        }

        protected List<ContentMessage> Warnings
        {
            get { return Log.Messages.Where(m => m.Severity == ContentSeverity.Warning).ToList(); }
        }
    }
}
