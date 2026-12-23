using System.IO;
using Sandbox.ModAPI;
using Scrapyard.Game;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Writes how the engine measured every structure of the mod under check to Measures.txt
    /// in the mod's storage, in the form of the recorded measures of the example mods.
    /// </summary>
    public sealed class ContentMeasuresCheck : IGameTest
    {
        private const string MeasuresFile = "Measures.txt";

        private readonly ContentRequest _request;

        public ContentMeasuresCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-measured"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            string text = ScrapyardSession.Content == null ? "" : PrefabMeasuresText.Describe(ScrapyardSession.Content, _request.Mod);
            if (text.Length == 0)
            {
                context.Message = "the mod '" + _request.Mod + "' has no measured structure";
                return GameTestStatus.Failed;
            }

            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(MeasuresFile, typeof(ContentMeasuresCheck)))
                writer.Write(text);
            return GameTestStatus.Passed;
        }
    }
}
