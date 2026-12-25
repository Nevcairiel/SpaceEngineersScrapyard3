using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class ClusterCoverTests : PlanJobTestBase
    {
        public ClusterCoverTests()
        {
            Content.Structure("Barn");
            Content.Structure("Silo");
            Content.Structure("Shed");
        }

        private ClusterCover Cover()
        {
            return Cover(PlanContent.EarthLike);
        }

        private ClusterCover Cover(PlanetInfo planet)
        {
            List<StructureDef> forms = Content.Registry.Structures.Values.SelectMany(structure => CheckJobs.Forms(structure, true)).ToList();
            return new ClusterCover(Content.Registry, Content.Registry.Themes.Values.ToList(), forms, planet);
        }

        // Every cluster of the cover as "theme seed", each told to it as its roll came out, less the structures that find no room.
        private List<string> All(ClusterCover cover, params string[] withoutRoom)
        {
            var all = new List<string>();
            ThemeDef theme;
            int seed;
            while (cover.Next(out theme, out seed))
            {
                all.Add(theme.Id + " " + seed);
                Assert.True(all.Count < 200);
                var plan = new ClusterPlan();
                RolledCluster rolled = Roll(theme, seed);
                foreach (RolledSlot slot in new[] { rolled.Anchor }.Concat(rolled.Slots))
                    Add(plan, slot, withoutRoom);
                cover.Stood(plan);
            }

            return all;
        }

        private static void Add(ClusterPlan plan, RolledSlot slot, string[] withoutRoom)
        {
            foreach (RolledPiece piece in slot.Pieces.Where(piece => piece.Structure != null && !withoutRoom.Contains(piece.Structure.Id + piece.Structure.PoseText)))
            {
                plan.Pieces.Add(new PlannedPiece { Structure = piece.Structure, Slot = slot.Slot });
                foreach (RolledSlot own in piece.Slots)
                    Add(plan, own, withoutRoom);
            }
        }

        private static string[] Ids(IEnumerable<StructureDef> structures)
        {
            return structures.Select(structure => structure.Id + structure.PoseText).ToArray();
        }

        // The first seeds from 3 on whose roll has the structure among the theme's slots.
        private int[] SeedsWith(ThemeDef theme, string id, int count)
        {
            return Enumerable.Range(3, 20000).Where(seed => Roll(theme, seed).Slots.Any(slot => slot.Pieces.Any(piece => piece.Structure != null && piece.Structure.Id == id))).Take(count).ToArray();
        }

        [Fact]
        public void ThreeOfEachThemeComeFirst()
        {
            Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", PlanContent.Scatter(20, 30)));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            ClusterCover cover = Cover();
            Assert.Equal(new[] { "Barn", "Silo", "Shed" }, Ids(cover.Never));
            Assert.Equal(new[] { "Farm 0", "Farm 1", "Farm 2", "Tower 0", "Tower 1", "Tower 2" }, All(cover));
            Assert.Empty(cover.Never);
        }

        [Fact]
        public void ARareStructureIsAskedForByASeedThatRollsIt()
        {
            Content.Structure("Rare");
            Content.Pool("Rares", 0, PlanContent.Entry("Shed"), PlanContent.Entry("Rare", 0.02f));
            ThemeDef theme = Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Rares", PlanContent.Scatter(20, 30)));
            Content.Theme("Tower", PlanContent.Slot("Silo"), PlanContent.Slot("Rares", PlanContent.Scatter(20, 30)));
            int seed = SeedsWith(theme, "Rare", 1)[0];
            Assert.InRange(seed, 4, 1000);
            for (int i = 0; i < 3; i++)
                Assert.DoesNotContain(Roll(theme, i).Slots[0].Pieces, piece => piece.Structure.Id == "Rare");

            ClusterCover cover = Cover();
            List<string> all = All(cover);
            Assert.Equal("Farm " + seed, all.Last());
            Assert.Equal(7, all.Count);
            Assert.Empty(cover.Never);
        }

        [Fact]
        public void OneThatFindsNoRoomIsGivenUpAfterTenTries()
        {
            ThemeDef theme = Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", PlanContent.Scatter(20, 30), chance: 0.5f));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            ClusterCover cover = Cover();
            List<string> all = All(cover, "Shed");
            Assert.Equal(SeedsWith(theme, "Shed", 10).Select(seed => "Farm " + seed), all.Skip(6));
            Assert.Equal(new[] { "Shed" }, Ids(cover.Never));
        }

        [Fact]
        public void NoClusterIsMadeTwice()
        {
            Content.Structure("Hut");
            Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", PlanContent.Scatter(20, 30)), PlanContent.Slot("Hut", PlanContent.Scatter(40, 50)));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            List<string> all = All(Cover(), "Shed", "Hut");
            Assert.Equal(26, all.Count);
            Assert.Equal(26, all.Distinct().Count());
        }

        [Fact]
        public void OneThatNoThemeGivesNeverStands()
        {
            Content.Theme("Farm", PlanContent.Slot("Barn"));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            ClusterCover cover = Cover();
            Assert.Equal(6, All(cover).Count);
            Assert.Equal(new[] { "Shed" }, Ids(cover.Never));
        }

        [Fact]
        public void OneInTheSlotOfAStructureIsGivenToo()
        {
            StructureDef yard = Content.Structure("Yard", null, PlanContent.Slot("Shed", PlanContent.Scatter(20, 30), chance: 0.01f));
            ThemeDef theme = Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Yard", PlanContent.Scatter(40, 50)));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            Assert.Equal(new[] { "Barn", "Yard", "Shed" }, Ids(ClusterCover.Given(Content.Registry, theme)));
            ClusterCover cover = Cover();
            List<string> all = All(cover);
            Assert.InRange(all.Count, 6, 7);
            Assert.Empty(cover.Never);
            Assert.Same(yard, Roll(theme, int.Parse(all.Last().Split(' ')[1])).Slots[0].Pieces[0].Structure);
        }

        [Fact]
        public void ASecondStructureOfAPrefabCountsByItself()
        {
            StructureDef second = Content.Structure("Barn 2");
            second.Prefab = Content.Registry.Structures[PlanContent.Key("Barn")].Prefab;
            Content.Theme("Farm", PlanContent.Slot("Barn"), PlanContent.Slot("Shed", PlanContent.Scatter(20, 30)));
            Content.Theme("Tower", PlanContent.Slot("Silo"));

            ClusterCover cover = Cover();
            All(cover);
            Assert.Equal(new[] { "Barn 2" }, Ids(cover.Never));
        }

        [Fact]
        public void EachPoseHasToStand()
        {
            Content.Posed("Truck", new PoseDef { Weight = 1000 }, new PoseDef { Roll = 90, Weight = 1 }, new PoseDef { Roll = 270, Weight = 1 });
            SlotDef slot = PlanContent.Slot("Truck", PlanContent.Scatter(20, 30));
            ThemeDef theme = Content.Theme("Farm", PlanContent.Slot("Barn"), slot, PlanContent.Slot("Shed", PlanContent.Scatter(40, 50)));
            Content.Theme("Tower", PlanContent.Slot("Silo"));
            Assert.Equal(new[] { "Barn", "Truck", "Truck, pose 2", "Truck, pose 3", "Shed" }, Ids(ClusterCover.Given(Content.Registry, theme)));

            ClusterCover cover = Cover();
            List<string> all = All(cover);
            Assert.Equal(8, all.Count);
            Assert.Empty(cover.Never);

            // One that finds no room is named by its pose, and so is one that no slot gives.
            cover = Cover();
            Assert.Equal(6 + 10 + 1, All(cover, "Truck, pose 2").Count);
            Assert.Equal(new[] { "Truck, pose 2" }, Ids(cover.Never));
            slot.Poses = false;
            cover = Cover();
            Assert.Equal(6, All(cover).Count);
            Assert.Equal(new[] { "Truck, pose 2", "Truck, pose 3" }, Ids(cover.Never));
        }

        [Fact]
        public void AThemeForOtherPlanetsIsLeftOut()
        {
            Content.Theme("Farm", PlanContent.Slot("Barn")).Conditions = PlanContent.Only("EarthLike");
            Content.Theme("Tower", PlanContent.Slot("Silo"), PlanContent.Slot("Shed", PlanContent.Scatter(20, 30)));
            Content.Theme("Barns", PlanContent.Slot("Barn"));

            ClusterCover cover = Cover(PlanContent.Moon);
            ThemeDef theme;
            int seed;
            var all = new List<string>();
            while (cover.Next(out theme, out seed))
                all.Add(theme.Id);
            Assert.DoesNotContain("Farm", all);
            // Nothing was told to have stood, so each structure had its tries, the barn in the theme that can come here.
            Assert.Equal(13, all.Count(id => id == "Barns"));
        }

        [Fact]
        public void AThemeThatNeverGivesItHereIsPassedOver()
        {
            // The first names the shed for another planet, the second by a chance of 0, and the third gives it.
            SlotDef moon = PlanContent.Slot("Shed", PlanContent.Scatter(20, 30));
            moon.Conditions = PlanContent.Only("Moon");
            Content.Theme("Farm", PlanContent.Slot("Barn"), moon);
            SlotDef never = PlanContent.Slot("Shed", PlanContent.Scatter(20, 30));
            never.Chance = 0;
            Content.Theme("Mill", PlanContent.Slot("Silo"), never);
            SlotDef rare = PlanContent.Slot("Shed", PlanContent.Scatter(20, 30));
            rare.Chance = 0.05f;
            ThemeDef tower = Content.Theme("Tower", PlanContent.Slot("Silo"), rare);

            ClusterCover cover = Cover();
            Assert.Equal("Tower " + SeedsWith(tower, "Shed", 1)[0], All(cover).Last());
            Assert.Empty(cover.Never);
        }

        [Fact]
        public void AThemeWithoutAWeightIsLeftOut()
        {
            Content.Theme("Farm", PlanContent.Slot("Barn")).Weight = 0;

            ClusterCover cover = Cover();
            Assert.Empty(All(cover));
            Assert.Equal(3, cover.Never.Count);
        }
    }
}
