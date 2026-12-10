using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.UnitTests.Content;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>The example content as the game has it, for planning outside the game.</summary>
    public static class ExampleContent
    {
        /// <summary>
        /// Loads the example mod, and its add-on if asked. Outside the game the example
        /// prefabs are stand-ins of a block or two. Their real boxes are in the file the
        /// in-game test records, so the pieces get those: the size and whether there is a
        /// static grid. The small grids stay the stand-ins'.
        /// </summary>
        /// <param name="unmeasured">The keys of the structures the file has no measure for, if any.</param>
        public static ContentRegistry Load(bool addOn, List<string> unmeasured = null)
        {
            var files = new FolderContentFiles();
            if (addOn)
                files.AddMod(Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExampleAddOn"));
            files.AddMod(Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExample"));
            ContentRegistry registry = ContentLoader.Load(files, ExamplePrefabs.Game());

            string file = Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardTests", "Expected", "PrefabMeasures.txt");
            StructureDef structure = null;
            var found = new HashSet<string>();
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.StartsWith("Structure "))
                {
                    registry.Structures.TryGetValue(line.Substring(10).Trim(), out structure);
                }
                else if (structure != null && line.StartsWith("  box: "))
                {
                    float[] n = line.Substring(7).Split(new[] { '(', ')', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                        .Where(part => part != "to").Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                    structure.Piece.Box = new BoundingBox(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]));
                    structure.Piece.MeasuredBox = structure.Piece.Box;
                    found.Add(structure.Key);
                }
                else if (structure != null && line.StartsWith("  blocks: "))
                {
                    structure.Piece.HasStatic = line.EndsWith("static: yes");
                }
            }

            if (unmeasured != null)
                unmeasured.AddRange(registry.Structures.Keys.Where(key => !found.Contains(key)).OrderBy(key => key, StringComparer.Ordinal));
            return registry;
        }
    }
}
