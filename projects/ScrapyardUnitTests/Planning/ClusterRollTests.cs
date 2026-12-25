using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.UnitTests.Content;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class ClusterRollTests
    {
        private readonly PlanContent _content = new PlanContent();

        public ClusterRollTests()
        {
            // A house brings a yard of its own half of the time.
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Structure("Panel");
            _content.Structure("Barn");
            _content.Structure("House", null, PlanContent.Slot("Crate", PlanContent.Scatter(2, 5), 1, 2, 0.5f));
            _content.Pool("Anchors", 0, PlanContent.Entry("House", 3), PlanContent.Entry("Barn", 1));
            _content.Pool("Junk", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            _content.Pool("Clutter", 1, PlanContent.Entry("Crate", 2), PlanContent.Entry("Barrel", 1), PlanContent.Entry("Junk", 1));
            _content.Pool("Fence", 1, PlanContent.Entry("Panel", 2));
        }

        private ThemeDef Farm()
        {
            return _content.Theme("Farm", PlanContent.Slot("Anchors"),
                PlanContent.Slot("Clutter", PlanContent.Scatter(15, 30), 0, 3),
                PlanContent.Slot("Fence", PlanContent.Line(25, 60, 0, 1), 4, 6, 0.8f),
                PlanContent.Slot("Barn", PlanContent.Pinned(30, 0, 0, true), 1, 1, 0.5f));
        }

        private RolledCluster Roll(ThemeDef theme, int seed, PlanetInfo planet = null)
        {
            return ClusterRoll.Roll(_content.Registry, theme, planet ?? PlanContent.EarthLike, seed);
        }

        private static RolledSlot SlotOf(RolledCluster rolled, string id)
        {
            return rolled.Slots.FirstOrDefault(s => s.Slot.Ref == PlanContent.Key(id));
        }

        // --- seeds --------------------------------------------------------------------------

        [Fact]
        public void TheSameSeedRollsTheSameCluster()
        {
            ThemeDef farm = Farm();

            Assert.Equal(PlanContent.Print(Roll(farm, 1)), PlanContent.Print(Roll(farm, 1)));
            Assert.NotEqual(PlanContent.Print(Roll(farm, 1)), PlanContent.Print(Roll(farm, 2)));
        }

        [Fact]
        public void TheOrderOfDrawsIsAsRecorded()
        {
            // Written once from a run and read through by hand. A seed someone wrote down
            // means the cluster it gave then: a change here changes every recorded seed.
            const string Recorded = @"
seed 1 plan 874675148 loot 731086709
anchor T/Anchors
  House
    slot T/Crate
      Crate
slot T/Clutter
  Barrel
  Barrel
slot T/Fence
  Panel
  Panel
  -
  -
  -
seed 2 plan 18725046 loot 12284443
anchor T/Anchors
  House
slot T/Clutter
  Crate
  Barrel
slot T/Fence
  Panel
  Panel
  -
  Panel
  Panel
  Panel
slot T/Barn
  Barn
seed 3 plan 261436792 loot 1081254705
anchor T/Anchors
  House
slot T/Barn
  Barn
seed 4 plan 273070141 loot 1162504723
anchor T/Anchors
  House
slot T/Clutter
  Barrel
slot T/Fence
  Panel
  Panel
  Panel
  Panel
slot T/Barn
  Barn
seed 5 plan 358381020 loot 371262439
anchor T/Anchors
  House
slot T/Clutter
  Crate
slot T/Fence
  Panel
  Panel
  Panel
  Panel
  -
  Panel
slot T/Barn
  Barn
";

            ThemeDef farm = Farm();
            string actual = string.Concat(Enumerable.Range(1, 5).Select(seed => PlanContent.Print(Roll(farm, seed))));

            Assert.Equal(Recorded.Replace("\r", "").TrimStart('\n'), actual);
        }

        [Fact]
        public void ThePlanSeedAndTheLootSeedComeOfTheSeedAlone()
        {
            ThemeDef farm = Farm();
            ThemeDef other = _content.Theme("Other", PlanContent.Slot("Barn"));

            RolledCluster rolled = Roll(farm, 12);

            Assert.Equal(12, rolled.Seed);
            Assert.Same(farm, rolled.Theme);
            Assert.NotEqual(rolled.PlanSeed, rolled.LootSeed);
            Assert.Equal(rolled.PlanSeed, Roll(farm, 12).PlanSeed);
            Assert.Equal(rolled.PlanSeed, Roll(other, 12).PlanSeed);
            Assert.Equal(rolled.LootSeed, Roll(other, 12).LootSeed);
            Assert.NotEqual(rolled.PlanSeed, Roll(farm, 13).PlanSeed);
        }

        [Fact]
        public void ASlotAppendedToAThemeLeavesWhatIsBeforeItAsItWas()
        {
            ThemeDef farm = Farm();
            var before = Enumerable.Range(1, 20).Select(seed => PlanContent.Print(Roll(farm, seed))).ToList();

            farm.Slots.Add(PlanContent.Slot("Crate", PlanContent.Scatter(5, 10), 2, 2));

            for (int seed = 1; seed <= 20; seed++)
            {
                string after = PlanContent.Print(Roll(farm, seed));
                Assert.StartsWith(before[seed - 1], after);
                Assert.EndsWith("slot T/Crate\n  Crate\n  Crate\n", after);
            }
        }

        [Fact]
        public void TheRollCarriesItsRadiusBound()
        {
            // A 10 × 10 m barn and a crate of the same size 1 to 2 m from it.
            ThemeDef theme = _content.Theme("Pair", PlanContent.Slot("Barn"), PlanContent.Slot("Crate", PlanContent.Scatter(1, 2)));

            Assert.Equal(3 * System.Math.Sqrt(50) + 2 + RadiusBound.ScatterSlack, Roll(theme, 1).RadiusBound, 9);
        }

        // --- which draws a slot takes -------------------------------------------------------

        [Fact]
        public void ASlotWithAChanceOfZeroDrawsOnce()
        {
            // A used slot that names a structure draws twice, for its chance and its count:
            // two slots that are never used leave the slots after them the same draws.
            SlotDef clutter = PlanContent.Slot("Clutter", PlanContent.Scatter(15, 30), 0, 3);
            ThemeDef twice = _content.Theme("Twice", PlanContent.Slot("Barn"),
                PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 1, 1, 0), PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 1, 1, 0), clutter);
            ThemeDef used = _content.Theme("Used", PlanContent.Slot("Barn"), PlanContent.Slot("Barrel", PlanContent.Scatter(1, 2)), clutter);

            var seen = new HashSet<string>();
            for (int seed = 1; seed <= 30; seed++)
            {
                string expected = PlanContent.PrintSlots(Roll(used, seed));
                Assert.StartsWith("slot T/Barrel\n  Barrel\n", expected);
                expected = expected.Substring("slot T/Barrel\n  Barrel\n".Length);

                Assert.Equal(expected, PlanContent.PrintSlots(Roll(twice, seed)));
                seen.Add(expected);
            }

            Assert.True(seen.Count > 5);
        }

        [Fact]
        public void ASlotWhoseConditionsFailIsLeftOutAndDrawsNothing()
        {
            SlotDef clutter = PlanContent.Slot("Clutter", PlanContent.Scatter(15, 30), 0, 3);
            ThemeDef plain = _content.Theme("Plain", PlanContent.Slot("Barn"), clutter);
            ThemeDef with = _content.Theme("With", PlanContent.Slot("Barn"),
                PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 1, 1, 1, PlanContent.Only("Moon")), clutter);

            for (int seed = 1; seed <= 30; seed++)
                Assert.Equal(PlanContent.PrintSlots(Roll(plain, seed)), PlanContent.PrintSlots(Roll(with, seed)));

            Assert.Contains("slot T/Crate\n", PlanContent.PrintSlots(Roll(with, 1, PlanContent.Moon)));
        }

        [Fact]
        public void TheChanceDecidesWhetherASlotIsUsed()
        {
            ThemeDef theme = _content.Theme("Chances", PlanContent.Slot("Barn"),
                PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 1, 1, 0),
                PlanContent.Slot("Barrel", PlanContent.Scatter(1, 2), 1, 1, 1),
                PlanContent.Slot("Panel", PlanContent.Scatter(1, 2), 1, 1, 0.5f));

            int half = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                RolledCluster rolled = Roll(theme, seed);
                Assert.Null(SlotOf(rolled, "Crate"));
                Assert.NotNull(SlotOf(rolled, "Barrel"));
                if (SlotOf(rolled, "Panel") != null)
                    half++;
            }

            Assert.InRange(half, 80, 120);
        }

        [Fact]
        public void TheCountIsRolledFromItsRange()
        {
            ThemeDef theme = _content.Theme("Counts", PlanContent.Slot("Barn"), PlanContent.Slot("Crate", PlanContent.Scatter(1, 2), 2, 4));

            var counts = new HashSet<int>();
            for (int seed = 1; seed <= 200; seed++)
                counts.Add(SlotOf(Roll(theme, seed), "Crate").Pieces.Count);

            Assert.Equal(new[] { 2, 3, 4 }, counts.OrderBy(c => c));
        }

        [Fact]
        public void NothingOutsideALineIsAPieceLess()
        {
            ThemeDef theme = _content.Theme("Less", PlanContent.Slot("Barn"), PlanContent.Slot("Fence", PlanContent.Scatter(1, 2), 3, 3));

            var counts = new HashSet<int>();
            for (int seed = 1; seed <= 200; seed++)
            {
                RolledSlot slot = SlotOf(Roll(theme, seed), "Fence");
                counts.Add(slot == null ? 0 : slot.Pieces.Count);
                if (slot != null)
                    Assert.All(slot.Pieces, piece => Assert.NotNull(piece.Structure));
            }

            // With every piece drawn as nothing the slot is left out.
            Assert.Equal(new[] { 0, 1, 2, 3 }, counts.OrderBy(c => c));
        }

        // --- a structure's own slots --------------------------------------------------------

        [Fact]
        public void AStructuresOwnSlotsAreRolledForEachPieceOfIt()
        {
            _content.Structure("Tower", null, PlanContent.Slot("Crate", PlanContent.Pinned(0, 4, 0)), PlanContent.Slot("Barrel", PlanContent.Scatter(1, 2), 2, 2));
            ThemeDef theme = _content.Theme("Towers", PlanContent.Slot("Barn"), PlanContent.Slot("Tower", PlanContent.Scatter(10, 20), 3, 3));

            RolledSlot towers = SlotOf(Roll(theme, 1), "Tower");

            Assert.Equal(3, towers.Pieces.Count);
            foreach (RolledPiece tower in towers.Pieces)
            {
                Assert.Equal(new[] { "T/Crate", "T/Barrel" }, tower.Slots.Select(s => s.Slot.Ref));
                Assert.Equal(2, tower.Slots[1].Pieces.Count);
            }
        }

        [Fact]
        public void TheAnchorsOwnSlotsHangOnTheAnchor()
        {
            ThemeDef farm = Farm();

            int withYard = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                RolledPiece anchor = Roll(farm, seed).Anchor.Pieces[0];
                if (anchor.Structure.Id == "House" && anchor.Slots.Count == 1)
                    withYard++;
                if (anchor.Structure.Id == "Barn")
                    Assert.Empty(anchor.Slots);
            }

            // Three in four are houses, and half of those have their yard.
            Assert.InRange(withYard, 25, 50);
        }

        // --- what can't be rolled -----------------------------------------------------------

        [Fact]
        public void AThemeWhoseConditionsFailIsNotRolled()
        {
            ThemeDef farm = Farm();
            farm.Conditions = PlanContent.Only("Moon");

            Assert.Null(Roll(farm, 1));
            Assert.NotNull(Roll(farm, 1, PlanContent.Moon));
        }

        [Fact]
        public void AnAnchorSlotWhoseConditionsFailIsNotRolled()
        {
            ThemeDef farm = Farm();
            farm.Anchor.Conditions = PlanContent.Only("Moon");

            Assert.Null(Roll(farm, 1));
            Assert.NotNull(Roll(farm, 1, PlanContent.Moon));
        }

        [Fact]
        public void AnAnchorWithNothingToGiveIsNotRolled()
        {
            _content.Pool("MoonOnly", 0, PlanContent.Entry("Barn", 1, PlanContent.Only("Moon")));
            ThemeDef theme = _content.Theme("Lunar", PlanContent.Slot("MoonOnly"));

            Assert.Null(Roll(theme, 1));
            Assert.Equal("Barn", Roll(theme, 1, PlanContent.Moon).Anchor.Pieces[0].Structure.Id);
        }

        [Fact]
        public void TheAnchorIsNeverNothing()
        {
            _content.Pool("Maybe", 9, PlanContent.Entry("Barn"));
            ThemeDef theme = _content.Theme("Sure", PlanContent.Slot("Maybe"));

            for (int seed = 1; seed <= 100; seed++)
                Assert.Equal("Barn", Roll(theme, seed).Anchor.Pieces.Single().Structure.Id);
        }

        // --- poses ---------------------------------------------------------------------------

        private static PoseDef Pose(float roll, float weight = 1)
        {
            return new PoseDef { Roll = roll, Weight = weight };
        }

        private static int Number(RolledPiece piece)
        {
            return piece.Structure.Pose == null ? 0 : piece.Structure.Pose.Number;
        }

        [Fact]
        public void APoseIsDrawnAfterThePoolAndBeforeItsSlots()
        {
            _content.Posed("Truck", Pose(0, 3), Pose(90), Pose(-90)).Slots.Add(PlanContent.Slot("Junk", PlanContent.Scatter(1, 2), 1, 1, 0.5f));
            _content.Pool("Cars", 0, PlanContent.Entry("Barn"), PlanContent.Entry("Truck", 3));
            ThemeDef theme = _content.Theme("Road", PlanContent.Slot("Barn"), PlanContent.Slot("Cars", PlanContent.Scatter(1, 2), 2, 2));

            int posed = 0, slots = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                // By hand: the two seeds, the anchor's chance and count, and the slot's.
                var random = new System.Random(Seeds.Mix(seed));
                random.Next();
                random.Next();
                random.NextDouble();
                PlanContent.Slot("Barn").Count.Roll(random);
                random.NextDouble();
                new IntRange(2, 2).Roll(random);
                var expected = new List<string>();
                for (int i = 0; i < 2; i++)
                {
                    if (random.NextDouble() * 4 < 1)
                    {
                        expected.Add("Barn 0");
                        continue;
                    }

                    double pose = random.NextDouble() * 5;
                    int number = pose < 3 ? 0 : pose < 4 ? 2 : 3;
                    string own = "";
                    if (random.NextDouble() < 0.5f)
                    {
                        new IntRange(1, 1).Roll(random);
                        own = random.NextDouble() * 2 < 1 ? " Crate" : " Barrel";
                        slots++;
                    }

                    if (number > 0)
                        posed++;
                    expected.Add("Truck " + number + own);
                }

                RolledCluster rolled = Roll(theme, seed);

                Assert.Equal(expected, SlotOf(rolled, "Cars").Pieces.Select(p => p.Structure.Id + " " + Number(p)
                    + string.Concat(p.Slots.Select(s => " " + s.Pieces.Single().Structure.Id))));
            }

            Assert.True(posed > 20 && slots > 20);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(0f)]
        [InlineData(90f)]
        public void OnePoseDrawsNothing(float? roll)
        {
            StructureDef truck = roll == null ? _content.Posed("Truck") : _content.Posed("Truck", Pose(roll.Value));
            truck.Slots.Add(PlanContent.Slot("Clutter", PlanContent.Scatter(1, 2), 0, 3));
            _content.Structure("Plain", null, truck.Slots[0]);
            SlotDef clutter = PlanContent.Slot("Clutter", PlanContent.Scatter(15, 30), 0, 3);
            ThemeDef with = _content.Theme("With", PlanContent.Slot("Truck"), clutter);
            ThemeDef without = _content.Theme("Without", PlanContent.Slot("Plain"), clutter);

            for (int seed = 1; seed <= 30; seed++)
            {
                RolledCluster rolled = Roll(with, seed);
                Assert.Equal(PlanContent.Print(Roll(without, seed)).Replace("Plain", "Truck"), PlanContent.Print(rolled));
                Assert.Same(roll == 90 ? truck.Poses[0].Structure : truck, rolled.Anchor.Pieces[0].Structure);
            }
        }

        [Fact]
        public void PosesComeByTheirWeights()
        {
            _content.Posed("Truck", Pose(0, 3), Pose(90), Pose(-90));
            ThemeDef theme = _content.Theme("Road", PlanContent.Slot("Truck"));

            var counts = new int[4];
            for (int seed = 1; seed <= 20000; seed++)
                counts[Number(Roll(theme, seed).Anchor.Pieces[0])]++;

            Assert.InRange(counts[0], 11600, 12400);
            Assert.Equal(0, counts[1]);
            Assert.InRange(counts[2], 3600, 4400);
            Assert.InRange(counts[3], 3600, 4400);
        }

        [Fact]
        public void ASlotWithoutPosesTakesThePieceAsBuilt()
        {
            StructureDef truck = _content.Posed("Truck", Pose(-90), Pose(90));
            _content.Structure("Plain");
            StructureDef cargo = _content.Posed("Cargo", Pose(-90), Pose(90));
            SlotDef own = PlanContent.Slot("Cargo", PlanContent.Scatter(1, 2));
            truck.Slots.Add(own);
            _content.Registry.Structures[PlanContent.Key("Plain")].Slots.Add(own);
            SlotDef upright = PlanContent.Slot("Truck", PlanContent.Scatter(1, 2), 2, 2);
            upright.Poses = false;
            SlotDef plain = PlanContent.Slot("Plain", PlanContent.Scatter(1, 2), 2, 2);
            ThemeDef with = _content.Theme("With", PlanContent.Slot("Barn"), upright);
            ThemeDef without = _content.Theme("Without", PlanContent.Slot("Barn"), plain);

            for (int seed = 1; seed <= 30; seed++)
            {
                List<RolledPiece> pieces = Roll(with, seed).Slots.Single().Pieces;
                Assert.All(pieces, piece => Assert.Same(truck, piece.Structure));
                // What it brings itself lies in a pose, the same one as with no draw before it.
                Assert.All(pieces, piece => Assert.Contains(piece.Slots.Single().Pieces.Single().Structure, cargo.Poses.Select(p => p.Structure)));
                Assert.Equal(Roll(without, seed).Slots.Single().Pieces.Select(p => Number(p.Slots[0].Pieces[0])), pieces.Select(p => Number(p.Slots[0].Pieces[0])));
            }
        }

        [Fact]
        public void AnAnchorWithoutPosesStandsAsBuilt()
        {
            StructureDef truck = _content.Posed("Truck", Pose(-90), Pose(90));
            SlotDef anchor = PlanContent.Slot("Truck");
            anchor.Poses = false;
            ThemeDef theme = _content.Theme("Road", anchor);

            for (int seed = 1; seed <= 10; seed++)
                Assert.Same(truck, Roll(theme, seed).Anchor.Pieces[0].Structure);
        }

        [Fact]
        public void AStructureAskedForByItselfDrawsItsPose()
        {
            StructureDef truck = _content.Posed("Truck", Pose(0), Pose(90), Pose(-90));
            truck.Slots.Add(PlanContent.Slot("Junk", PlanContent.Scatter(1, 2)));
            ThemeDef farm = Farm();

            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 30; seed++)
            {
                RolledCluster rolled = ClusterRoll.RollStructure(_content.Registry, truck, PlanContent.EarthLike, seed);
                RolledCluster again = ClusterRoll.RollStructure(_content.Registry, truck, PlanContent.EarthLike, seed);

                Assert.Same(rolled.Anchor.Pieces[0].Structure, again.Anchor.Pieces[0].Structure);
                Assert.Equal(PlanContent.Print(rolled), PlanContent.Print(again));
                Assert.Equal(truck.Key, rolled.Anchor.Slot.Ref);
                Assert.Equal(Roll(farm, seed).PlanSeed, rolled.PlanSeed);
                Assert.Equal(Roll(farm, seed).LootSeed, rolled.LootSeed);

                // The pose is the third draw, straight after the two seeds.
                var random = new System.Random(Seeds.Mix(seed));
                random.Next();
                random.Next();
                double pose = random.NextDouble() * 3;
                Assert.Equal(pose < 1 ? 0 : pose < 2 ? 2 : 3, Number(rolled.Anchor.Pieces[0]));
                seen.Add(Number(rolled.Anchor.Pieces[0]));
            }

            Assert.Equal(new[] { 0, 2, 3 }, seen.OrderBy(n => n));
        }

        // --- several yaws --------------------------------------------------------------------

        private static ScatterPlacement Facing(params float[] yaws)
        {
            return new ScatterPlacement { Distance = new FloatRange(1, 2), Yaw = yaws[0], Yaws = yaws.Length > 1 ? yaws.ToList() : null };
        }

        [Fact]
        public void AYawIsDrawnAfterThePose()
        {
            _content.Posed("Truck", Pose(0), Pose(90)).Slots.Add(PlanContent.Slot("Junk", PlanContent.Scatter(1, 2)));
            ThemeDef theme = _content.Theme("Road", PlanContent.Slot("Barn"), PlanContent.Slot("Truck", Facing(10, 20, 30), 2, 2));

            var seen = new HashSet<string>();
            for (int seed = 1; seed <= 100; seed++)
            {
                // By hand: the two seeds, the anchor's chance and count, and the slot's.
                var random = new System.Random(Seeds.Mix(seed));
                random.Next();
                random.Next();
                random.NextDouble();
                new IntRange(1, 1).Roll(random);
                random.NextDouble();
                new IntRange(2, 2).Roll(random);
                var expected = new List<string>();
                for (int i = 0; i < 2; i++)
                {
                    int pose = random.NextDouble() * 2 < 1 ? 0 : 2;
                    int yaw = new[] { 10, 20, 30 }[random.Next(3)];
                    random.NextDouble();
                    new IntRange(1, 1).Roll(random);
                    expected.Add(pose + " " + yaw + " " + (random.NextDouble() * 2 < 1 ? "Crate" : "Barrel"));
                }

                var actual = SlotOf(Roll(theme, seed), "Truck").Pieces
                    .Select(p => Number(p) + " " + p.Yaw + " " + p.Slots.Single().Pieces.Single().Structure.Id).ToList();

                Assert.Equal(expected, actual);
                seen.UnionWith(actual);
            }

            Assert.Equal(12, seen.Count);
        }

        [Fact]
        public void OneYawDrawsNothing()
        {
            SlotDef clutter = PlanContent.Slot("Clutter", PlanContent.Scatter(15, 30), 0, 3);
            ThemeDef with = _content.Theme("With", PlanContent.Slot("Barn"), PlanContent.Slot("House", Facing(90), 2, 2), clutter);
            ThemeDef without = _content.Theme("Without", PlanContent.Slot("Barn"), PlanContent.Slot("House", PlanContent.Scatter(1, 2), 2, 2), clutter);

            for (int seed = 1; seed <= 30; seed++)
            {
                RolledCluster rolled = Roll(with, seed);
                Assert.Equal(PlanContent.Print(Roll(without, seed)), PlanContent.Print(rolled));
                Assert.All(rolled.Slots.SelectMany(s => s.Pieces).Concat(rolled.Anchor.Pieces), piece => Assert.Null(piece.Yaw));
            }
        }

        [Fact]
        public void YawsAreEquallyLikely()
        {
            var pinned = PlanContent.Pinned(0, 4, 0);
            pinned.Yaws = new List<float> { 0, 0, 180 };
            ThemeDef theme = _content.Theme("Bay", PlanContent.Slot("Barn"),
                PlanContent.Slot("Crate", Facing(0, 90, 180, -90)), PlanContent.Slot("Barrel", pinned));

            var scattered = new Dictionary<float, int> { { 0, 0 }, { 90, 0 }, { 180, 0 }, { -90, 0 } };
            int back = 0;
            for (int seed = 1; seed <= 20000; seed++)
            {
                RolledCluster rolled = Roll(theme, seed);
                scattered[SlotOf(rolled, "Crate").Pieces[0].Yaw.Value]++;
                if (SlotOf(rolled, "Barrel").Pieces[0].Yaw == 180)
                    back++;
            }

            Assert.Equal(4, scattered.Count);
            Assert.All(scattered.Values, count => Assert.InRange(count, 4700, 5300));
            // Written twice, 0 counts twice.
            Assert.InRange(back, 6300, 7030);
        }

        [Fact]
        public void EachScatteredPieceDrawsItsOwn()
        {
            ThemeDef theme = _content.Theme("Park", PlanContent.Slot("Barn"), PlanContent.Slot("Crate", Facing(0, 180), 6, 6));

            int mixed = 0;
            for (int seed = 1; seed <= 20; seed++)
            {
                if (SlotOf(Roll(theme, seed), "Crate").Pieces.Select(p => p.Yaw).Distinct().Count() == 2)
                    mixed++;
            }

            Assert.True(mixed > 15);
        }

        [Fact]
        public void ANothingDrawsNoYaw()
        {
            ThemeDef theme = _content.Theme("Less", PlanContent.Slot("Barn"), PlanContent.Slot("Fence", Facing(0, 180), 3, 3));

            for (int seed = 1; seed <= 100; seed++)
            {
                var random = new System.Random(Seeds.Mix(seed));
                random.Next();
                random.Next();
                random.NextDouble();
                new IntRange(1, 1).Roll(random);
                random.NextDouble();
                new IntRange(3, 3).Roll(random);
                var expected = new List<float?>();
                for (int i = 0; i < 3; i++)
                {
                    if (random.NextDouble() * 3 < 2)
                        expected.Add(random.Next(2) * 180);
                }

                RolledSlot fence = SlotOf(Roll(theme, seed), "Fence");
                Assert.Equal(expected, fence == null ? new List<float?>() : fence.Pieces.Select(p => p.Yaw).ToList());
            }
        }

        [Fact]
        public void EachPieceOfALineDrawsItsPose()
        {
            _content.Posed("Truck", Pose(0), Pose(90));
            ThemeDef theme = _content.Theme("Queue", PlanContent.Slot("Barn"), PlanContent.Slot("Truck", PlanContent.Line(5, 10), 6, 6));

            int mixed = 0;
            for (int seed = 1; seed <= 20; seed++)
                mixed += SlotOf(Roll(theme, seed), "Truck").Pieces.Select(Number).Distinct().Count() - 1;

            // Six alike come once in 32.
            Assert.InRange(mixed, 15, 20);
        }

        [Fact]
        public void RadiusBoundCountsThePoseDrawn()
        {
            // As built 10 × 10 m, and 10 × 30 m in the other pose.
            _content.Posed("Truck", Pose(0), Pose(90));
            ThemeDef theme = _content.Theme("Road", PlanContent.Slot("Truck"));

            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 20; seed++)
            {
                RolledCluster rolled = Roll(theme, seed);
                int pose = Number(rolled.Anchor.Pieces[0]);
                Assert.Equal(System.Math.Sqrt(25 + (pose == 0 ? 25 : 225)), rolled.RadiusBound, 9);
                seen.Add(pose);
            }

            Assert.Equal(2, seen.Count);
        }

        // --- lines ---------------------------------------------------------------------------

        [Fact]
        public void AnAnchorLineStartsWithAPieceAndMayHaveGaps()
        {
            ThemeDef theme = _content.Theme("Wall", PlanContent.Slot("Fence", PlanContent.AnchorLine(), 5, 5));

            int gaps = 0, trailing = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                List<RolledPiece> pieces = Roll(theme, seed).Anchor.Pieces;
                Assert.Equal(5, pieces.Count);
                Assert.NotNull(pieces[0].Structure);
                gaps += pieces.Count(piece => piece.Structure == null);
                if (pieces[4].Structure == null)
                    trailing++;
            }

            // One draw in three is a gap, among the four pieces after the first.
            Assert.InRange(gaps, 40, 95);
            Assert.True(trailing > 0);
        }

        [Fact]
        public void ALineWhosePoolHasNothingToGiveIsLeftOut()
        {
            _content.Pool("MoonFence", 1, PlanContent.Entry("Panel", 1, PlanContent.Only("Moon")));
            ThemeDef theme = _content.Theme("Fenced", PlanContent.Slot("Barn"),
                PlanContent.Slot("MoonFence", PlanContent.Line(5, 10), 3, 3), PlanContent.Slot("Crate", PlanContent.Scatter(1, 2)));

            RolledCluster rolled = Roll(theme, 1);

            Assert.Null(SlotOf(rolled, "MoonFence"));
            Assert.NotNull(SlotOf(rolled, "Crate"));
            Assert.Equal(3, SlotOf(Roll(theme, 1, PlanContent.Moon), "MoonFence").Pieces.Count);
        }

        // --- a structure alone --------------------------------------------------------------------

        [Fact]
        public void AStructureAloneIsTheAnchorWithItsOwnSlots()
        {
            Farm();
            StructureDef house = _content.Registry.Structures[PlanContent.Key("House")];
            int yards = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                RolledCluster rolled = ClusterRoll.RollStructure(_content.Registry, house, PlanContent.EarthLike, seed);

                Assert.Null(rolled.Theme);
                Assert.Equal(seed, rolled.Seed);
                Assert.Empty(rolled.Slots);
                Assert.Same(house, rolled.Anchor.Pieces.Single().Structure);
                Assert.Equal(house.Key, rolled.Anchor.Slot.Ref);
                Assert.Null(rolled.Anchor.Slot.Placement);
                Assert.True(rolled.RadiusBound > 5);

                // Its yard of crates comes half of the time, as in a theme.
                List<RolledSlot> own = rolled.Anchor.Pieces[0].Slots;
                if (own.Count > 0)
                {
                    Assert.Same(house.Slots[0], own.Single().Slot);
                    Assert.InRange(own[0].Pieces.Count, 1, 2);
                    yards++;
                }
            }

            Assert.InRange(yards, 10, 30);
        }

        [Fact]
        public void AStructureAloneRollsTheSameFromTheSameSeed()
        {
            StructureDef house = _content.Registry.Structures[PlanContent.Key("House")];
            string first = null;
            bool differs = false;
            for (int seed = 1; seed <= 20; seed++)
            {
                RolledCluster a = ClusterRoll.RollStructure(_content.Registry, house, PlanContent.EarthLike, seed);
                RolledCluster b = ClusterRoll.RollStructure(_content.Registry, house, PlanContent.EarthLike, seed);

                Assert.Equal(PlanContent.Print(a), PlanContent.Print(b));
                Assert.Equal(a.PlanSeed, b.PlanSeed);
                Assert.Equal(a.LootSeed, b.LootSeed);
                first = first ?? PlanContent.Print(a);
                differs |= first != PlanContent.Print(a);
            }

            Assert.True(differs);
        }

        [Fact]
        public void AStructureAloneHasTheSeedsItsThemeWouldGiveIt()
        {
            // The plan and loot seeds are the first two draws, whatever is rolled after them.
            ThemeDef farm = Farm();
            StructureDef barn = _content.Registry.Structures[PlanContent.Key("Barn")];

            RolledCluster alone = ClusterRoll.RollStructure(_content.Registry, barn, PlanContent.EarthLike, 7);
            RolledCluster themed = Roll(farm, 7);

            Assert.Equal(themed.PlanSeed, alone.PlanSeed);
            Assert.Equal(themed.LootSeed, alone.LootSeed);
        }

        // --- the example content --------------------------------------------------------------

        [Fact]
        public void TheExampleFarmRolls()
        {
            var files = new FolderContentFiles();
            files.AddMod(Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardExample"));
            ContentRegistry registry = ContentLoader.Load(files, Scrapyard.UnitTests.Prefabs.ExamplePrefabs.Game());
            ThemeDef farm = registry.Themes["ScrapyardExample/Farm"];

            int fences = 0;
            for (int seed = 1; seed <= 50; seed++)
            {
                RolledCluster rolled = ClusterRoll.Roll(registry, farm, PlanContent.EarthLike, seed);

                Assert.NotNull(rolled.Anchor.Pieces.Single().Structure);
                Assert.Equal("ScrapyardExample/Clutter", rolled.Slots[0].Slot.Ref);
                Assert.True(rolled.RadiusBound > 5);

                RolledSlot fence = rolled.Slots.FirstOrDefault(s => s.Slot.Placement is LinePlacement);
                if (fence != null)
                {
                    Assert.InRange(fence.Pieces.Count, 4, 6);
                    fences++;
                }
            }

            Assert.InRange(fences, 30, 48);
        }
    }
}
