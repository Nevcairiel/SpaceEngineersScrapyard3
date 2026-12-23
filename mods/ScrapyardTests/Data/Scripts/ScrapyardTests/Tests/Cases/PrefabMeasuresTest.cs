using System.Globalization;
using System.IO;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Game;
using VRage.Game;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Holds the measures of the example mods' real prefabs to a recorded text that was
    /// checked by hand against the prefab files: what the pieces are oriented by, their
    /// boxes, and where each grid lies.
    /// </summary>
    public sealed class PrefabMeasuresTest : IGameTest
    {
        private const string ExpectedFile = "Expected/PrefabMeasures.txt";
        private const string ActualFile = "PrefabMeasures.Actual.txt";
        private const string TestMod = "ScrapyardTests";

        // A line past the end of either text: what it compares as, and what the message shows.
        private const string End = "(the end)";

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public string Name
        {
            get { return "example-prefabs-measured"; }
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
            ContentRegistry registry = ScrapyardSession.Content;
            if (registry == null)
                return "the session has no content";

            string expected = ReadExpected();
            if (expected == null)
                return "the testing mod has no file " + ExpectedFile;

            // Whether the file ends in a line break says nothing about the measures.
            string actual = PrefabMeasuresText.Describe(registry, "ScrapyardExample", "ScrapyardExampleAddOn");
            string[] want = expected.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string[] have = actual.TrimEnd('\n').Split('\n');
            int line = RecordedText.FirstDifference(want, have, End);
            if (line < 0)
                return null;

            // The structure the differing line belongs to: the last one named up to it.
            string structure = "";
            for (int i = 0; i <= line && i < have.Length; i++)
            {
                if (have[i].StartsWith("Structure ", System.StringComparison.Ordinal))
                    structure = " (" + have[i] + ")";
            }

            string wanted = line < want.Length ? want[line] : End;
            string had = line < have.Length ? have[line] : End;
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ActualFile, typeof(PrefabMeasuresTest)))
                writer.Write(actual);
            return "line " + (line + 1).ToString(Invariant) + structure + " is \"" + had + "\", expected \"" + wanted
                + "\". The whole text is in " + ActualFile + " in the mod's storage";
        }

        private static string ReadExpected()
        {
            foreach (MyObjectBuilder_Checkpoint.ModItem mod in MyAPIGateway.Session.Mods)
            {
                if (mod.Name != TestMod || !MyAPIGateway.Utilities.FileExistsInModLocation(ExpectedFile, mod))
                    continue;

                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(ExpectedFile, mod))
                    return reader.ReadToEnd();
            }

            return null;
        }
    }
}
