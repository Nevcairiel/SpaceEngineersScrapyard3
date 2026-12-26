using System.IO;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Content
{
    /// <summary>
    /// The two sets of valid content the tests hold against recorded texts: Complete, a mod
    /// and its add-on, and Workshop, where values replace those of profiles.
    /// </summary>
    internal static class CompleteContent
    {
        private static readonly string Content = Path.Combine(RepositoryPaths.Root, "projects", "ScrapyardUnitTests", "Content");
        internal static readonly string Folder = Path.Combine(Content, "Complete");
        internal static readonly string Workshop = Path.Combine(Content, "Workshop");
        private static readonly string Examples = Path.Combine(Content, "SchemaExamples");
        private static readonly string[] ModFolders = { "Complete", "CompleteAddOn" };

        internal static ContentRegistry Load()
        {
            var files = new FolderContentFiles();
            foreach (string mod in ModFolders)
                files.AddMod(Path.Combine(Folder, mod));
            return ContentLoader.Load(files, Prefabs());
        }

        internal static ContentRegistry LoadWorkshop()
        {
            var files = new FolderContentFiles();
            files.AddMod(Workshop);
            return ContentLoader.Load(files, Named(Workshop));
        }

        internal static ContentRegistry LoadSchemaExamples()
        {
            var files = new FolderContentFiles();
            foreach (string mod in new[] { "MyMod", "OtherMod" })
                files.AddMod(Path.Combine(Examples, mod));
            return ContentLoader.Load(files, Named(Examples));
        }

        // Every prefab, block and container that the files name.
        private static FakeGameData Named(string folder)
        {
            return FakeGameData.For(Directory.GetFiles(folder, "*.xml", SearchOption.AllDirectories).Select(File.ReadAllText).ToArray());
        }

        // Three prefabs built by hand, so that every part of a measure has a value somewhere;
        // every other name gives one dynamic large grid with the blocks the loot rules name.
        private static FakeGameData Prefabs()
        {
            string[] xml = Directory.GetFiles(Folder, "*.xml", SearchOption.AllDirectories).Select(File.ReadAllText).ToArray();
            return FakeGameData.For(xml)
                // One dynamic grid, which ForceStatic makes static; one block goes with StripA.
                // The reactor is what its own loot fills.
                .With(new PrefabBuilder("Hangar Prefab")
                    .Grid().Armor(0, 0, 0).Block("Reactor", "LargeReactor", 1, 0, 0).Armor(0, 0, 1)
                    .Block("CargoContainer", "Small", 0, 1, 0, b => b.Name = "DeleteMe")
                    .Build())
                // A static grid that loses its Remote Control and one named block, keeps a
                // block with a computer, and holds a small grid 10 m up. The oxygen generator
                // and the locker are what its loot fills.
                .With(new PrefabBuilder("Silo Prefab")
                    .Grid(isStatic: true).Block("OxygenGenerator", "", 0, 0, 0)
                    .Remote(1, 0, 0, b => b.Subtype = "SmallRemote")
                    .Block("CargoContainer", "Small", 2, 0, 0, b => b.Name = "DeleteMe")
                    .Block("Locker", "", 0, 1, 0, b => b.HasComputer = true)
                    .Grid(large: false, saved: MatrixD.CreateTranslation(0, 10, 0)).Armor(0, 0, 0)
                    .Link(0, 1, new Vector3I(0, 2, 0), new Vector3I(0, 1, 0))
                    .Build())
                // Its orientation is that of a Remote Control that StripB removes. The main grid
                // is the second in the file; the first is one small block inside the tank.
                .With(new PrefabBuilder("Tank Prefab")
                    .Grid(large: false).Armor(0, 0, 0)
                    .Grid().Armor(0, 0, 0).Armor(0, 0, 1)
                    .Remote(0, 1, 0, b => { b.Subtype = "SmallRemote"; b.Name = "Front"; b.Forward = Base6Directions.Direction.Right; })
                    .Build());
        }
    }
}
