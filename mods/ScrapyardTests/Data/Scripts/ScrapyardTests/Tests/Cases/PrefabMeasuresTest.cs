using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game;
using VRage.Game;
using VRageMath;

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

        private static readonly string[] Mods = { "ScrapyardExample/", "ScrapyardExampleAddOn/" };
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
            string actual = Describe(registry);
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

        private static string Describe(ContentRegistry registry)
        {
            var keys = new List<string>();
            foreach (string key in registry.Structures.Keys)
            {
                foreach (string mod in Mods)
                {
                    if (key.StartsWith(mod, System.StringComparison.Ordinal))
                        keys.Add(key);
                }
            }

            keys.Sort(string.CompareOrdinal);

            var text = new StringBuilder();
            foreach (string key in keys)
            {
                PieceMeasure piece = registry.Structures[key].Piece;
                text.Append("Structure ").Append(key).Append('\n');
                text.Append("  oriented by: ").Append(piece.Source).Append(" on grid ").Append(Whole(piece.SourceGrid))
                    .Append(piece.SourceBlock == null ? "" : ", " + piece.SourceBlock).Append('\n');
                text.Append("  box: ").Append(Box(piece.Box)).Append('\n');
                text.Append("  measured: ").Append(Box(piece.MeasuredBox)).Append('\n');
                text.Append("  blocks: ").Append(Whole(piece.Blocks)).Append(", static: ").Append(piece.HasStatic ? "yes" : "no").Append('\n');
                for (int g = 0; g < piece.Grids.Count; g++)
                {
                    GridMeasure grid = piece.Grids[g];
                    text.Append("  grid ").Append(Whole(g)).Append(": ").Append(grid.Large ? "large" : "small").Append(grid.Static ? ", static" : ", dynamic")
                        .Append(", parent ").Append(grid.Parent < 0 ? "none" : Whole(grid.Parent))
                        .Append(", blocks ").Append(Whole(grid.Blocks)).Append(" of ").Append(Whole(grid.BlocksInFile))
                        .Append(grid.Ownable ? ", ownable" : ", not ownable").Append(", lowest ").Append(Number(grid.Lowest)).Append('\n');
                    text.Append("    forward ").Append(Vector(grid.ToPiece.Forward)).Append(", up ").Append(Vector(grid.ToPiece.Up))
                        .Append(", at ").Append(Vector(grid.ToPiece.Translation)).Append('\n');
                }
            }

            return text.ToString();
        }

        private static string Box(BoundingBox box)
        {
            return Vector(box.Min) + " to " + Vector(box.Max);
        }

        private static string Vector(Vector3D v)
        {
            return "(" + Number(v.X) + ", " + Number(v.Y) + ", " + Number(v.Z) + ")";
        }

        private static string Whole(int value)
        {
            return value.ToString(Invariant);
        }

        private static string Number(double value)
        {
            string text = value.ToString("0.000", Invariant);
            return text == "-0.000" ? "0.000" : text;
        }
    }
}
