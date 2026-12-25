using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Tests
{
    /// <summary>
    /// The measures of real prefabs as text: what the pieces are oriented by, their boxes,
    /// and where each grid lies. It reads no file, so what gives it says what it is held to.
    /// </summary>
    public static class PrefabMeasuresText
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>
        /// A line for each thing measured of every structure of the mods, sorted by key. Each
        /// pose that turns a structure follows it, as "Structure &lt;key&gt;, pose 2".
        /// <paramref name="mods"/> are the ids of their manifests.
        /// </summary>
        public static string Describe(ContentRegistry registry, params string[] mods)
        {
            var keys = new List<string>();
            foreach (string key in registry.Structures.Keys)
            {
                foreach (string mod in mods)
                {
                    if (key.StartsWith(mod + "/", System.StringComparison.Ordinal))
                        keys.Add(key);
                }
            }

            keys.Sort(string.CompareOrdinal);

            var text = new StringBuilder();
            foreach (string key in keys)
            {
                StructureDef structure = registry.Structures[key];
                Describe(text, structure);
                foreach (PoseDef pose in structure.Poses)
                {
                    if (pose.Turned)
                        Describe(text, pose.Structure);
                }
            }

            return text.ToString();
        }

        private static void Describe(StringBuilder text, StructureDef structure)
        {
            PieceMeasure piece = structure.Piece;
            text.Append("Structure ").Append(structure.PieceName).Append('\n');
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
