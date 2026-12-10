using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.UnitTests.Prefabs
{
    /// <summary>
    /// Stand-ins for the prefabs the example mods name, with what the content checks look at
    /// and no more: grid sizes and static flags as in the files, a Remote Control, and the
    /// blocks the loot rules fill. The files themselves are read in the game (tools/Run-Tests.ps1).
    /// </summary>
    public static class ExamplePrefabs
    {
        public static FakeGameData Game()
        {
            var game = new FakeGameData();

            // What the content names, as the game and the mods' ContainerTypes.sbc have it.
            foreach (string container in new[] { "(NPC-SY)CargoContainer-LootContainer", "(NPC-SY)Locker-LootContainer", "(NPC-SY)O2H2-LootContainer" })
                game.WithContainer(container);
            foreach (string cargo in new[] { "LargeBlockSmallContainer", "LargeBlockLargeContainer", "SmallBlockSmallContainer", "SmallBlockMediumContainer" })
                game.WithBlock("CargoContainer", cargo);
            game.WithBlock("OxygenGenerator", "OxygenGeneratorSmall").WithBlock("RemoteControl", "LargeBlockRemoteControl");

            foreach (string name in new[]
            {
                "(NPC-SY) Silo #01", "(NPC-SY) Silo #02", "(NPC-SY) Water Tower #01", "(NPC-SY) Water Tower #02",
                "(NPC-SY) Fence #01", "(NPC-SY) Fence #02", "(NPC-SY) Feed Trough", "(NPC-SY) Farm Crush", "P24_Alien1",
            })
                game.With(Building(name).Build());

            // Wider than a block or two, or the check of pinned offsets would call the truck in it far outside it.
            game.With(Building("(NPC-SY) Hangar #01").Armor(3, 0, 0).Build());

            game.With(Building("(NPC-SY) Tower Crane #04").Block("CargoContainer", "LargeBlockSmallContainer", 0, 1, 0).Build());

            // The train cars stand on the bridge and are not joined to it.
            game.With(Building("(NPC-SY) Rail Bridge 1A")
                .Grid(large: false, saved: MatrixD.CreateTranslation(0, 3, 0)).Armor(0, 0, 0).Block("OxygenGenerator", "OxygenGeneratorSmall", 1, 0, 0)
                .Build());

            game.With(Loose("(NPC-SY) Wheelbarrow").Build());
            game.With(Loose("(NPC-SY) Excavator #01").Build());

            // As long as the real one, or the check of pinned offsets would call its roof far outside it.
            game.With(Loose("(NPC-SY) KCLang Truck #03").Armor(0, 0, 19).Build());
            game.With(Loose("(NPC-SY) Dumpster #01").Block("CargoContainer", "SmallBlockSmallContainer", 0, 1, 0).Build());
            game.With(Loose("(NPC-SY) Dumpster #02").Block("CargoContainer", "SmallBlockSmallContainer", 0, 1, 0).Build());
            game.With(Loose("(NPC-SY) Combine Harvester 01").Block("CargoContainer", "SmallBlockMediumContainer", 0, 1, 0).Build());
            return game;
        }

        private static PrefabBuilder Building(string name)
        {
            return new PrefabBuilder(name).Grid(isStatic: true).Armor(0, 0, 0).Remote(1, 0, 0);
        }

        private static PrefabBuilder Loose(string name)
        {
            return new PrefabBuilder(name).Grid(large: false).Armor(0, 0, 0).Remote(1, 0, 0);
        }
    }
}
