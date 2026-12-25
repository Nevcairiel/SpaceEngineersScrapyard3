using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class CheckJobsTests
    {
        private readonly PlanContent _content = new PlanContent();

        private List<CheckJob> For(StructureDef structure)
        {
            return CheckJobs.For(_content.Registry, structure, PlanContent.EarthLike);
        }

        // "slot: piece" for each slot of the anchor, what hangs on the piece in brackets.
        private static string Print(CheckJob job)
        {
            return Print(job.Rolled.Anchor.Pieces.Single());
        }

        private static string Print(RolledPiece piece)
        {
            return piece.Structure.Id + piece.Structure.PoseText + (piece.Yaw == null ? "" : " at " + piece.Yaw) + (piece.Slots.Count == 0 ? "" : "[" + string.Join(" ", piece.Slots.Select(slot => Print(slot.Pieces.Single()))) + "]");
        }

        [Fact]
        public void AStructureWithoutSlotsIsOneJob()
        {
            CheckJob job = Assert.Single(For(_content.Structure("Silo")));

            Assert.Equal("Silo", Print(job));
            Assert.Null(job.Candidate);
            Assert.False(job.Steepest);
        }

        [Fact]
        public void EveryPairOfAPinnedSlotAndACandidateIsAJob()
        {
            foreach (string id in new[] { "Car", "Van", "Truck", "Sign", "Lamp" })
                _content.Structure(id);
            _content.Pool("Lorries", 0, PlanContent.Entry("Truck"), PlanContent.Entry("Car"));
            _content.Pool("Vehicles", 5, PlanContent.Entry("Car"), PlanContent.Entry("Van"), PlanContent.Entry("Lorries"));
            StructureDef hangar = _content.Structure("Hangar", null,
                PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0)),
                PlanContent.Slot("Sign", PlanContent.Pinned(5, 0, 0, true)),
                PlanContent.Slot("Lamp", PlanContent.Scatter(1, 2)));

            List<CheckJob> jobs = For(hangar);

            Assert.Equal(new[] { "Hangar[Car Sign Lamp]", "Hangar[Van Sign Lamp]", "Hangar[Truck Sign Lamp]", "Hangar[Car Sign Lamp]" }, jobs.Select(Print));
            Assert.Equal(new[] { "Car", "Van", "Truck", "Sign" }, jobs.Select(job => job.Candidate.Id));
            Assert.Equal(new[] { 0, 0, 0, 1 }, jobs.Select(job => job.Slot));
        }

        [Fact]
        public void WhatOnlyStandsOnAnotherPlanetIsCheckedToo()
        {
            _content.Structure("Rover");
            _content.Pool("OnTheMoon", 0, PlanContent.Entry("Rover", 1, PlanContent.Only("Moon")));
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("OnTheMoon", PlanContent.Pinned(0, 1, 0), conditions: PlanContent.Only("Moon")));

            Assert.Equal("Shed[Rover]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void ASlotThatIsRarelyUsedIsUsed()
        {
            _content.Structure("Car");
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Car", PlanContent.Pinned(0, 1, 0), min: 0, max: 0, chance: 0));

            Assert.Equal("Shed[Car]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void AnEntryThatIsNeverDrawnIsNoCandidate()
        {
            _content.Structure("Car");
            _content.Structure("Van");
            _content.Pool("Vehicles", 0, PlanContent.Entry("Car", 0), PlanContent.Entry("Van"));
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0)));

            Assert.Equal("Shed[Van]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void ACandidateBringsItsOwnSlots()
        {
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Pool("Loads", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            _content.Structure("Truck", null, PlanContent.Slot("Loads", PlanContent.Pinned(0, 1, 0)));
            StructureDef hangar = _content.Structure("Hangar", null, PlanContent.Slot("Truck", PlanContent.Pinned(0, 1, 0)));

            // The other loads are checked with the truck itself.
            Assert.Equal("Hangar[Truck[Crate]]", Print(Assert.Single(For(hangar))));
        }

        [Fact]
        public void APinnedSlotWithNothingToGiveLeavesOneJob()
        {
            _content.Pool("Empty", 1);
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Empty", PlanContent.Pinned(0, 1, 0)));

            CheckJob job = Assert.Single(For(shed));
            Assert.Equal("Shed", Print(job));
            Assert.Equal(-1, job.Slot);
        }

        [Fact]
        public void ALooseStructureIsAlsoWantedOnSteepGround()
        {
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Pool("Empty", 1);
            _content.Pool("Loads", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            StructureDef truck = _content.Structure("Truck", PlanBuilder.Box(2, 2, 5),
                PlanContent.Slot("Empty", PlanContent.Pinned(0, 1, 0)), PlanContent.Slot("Loads", PlanContent.Pinned(0, 1, 0)));

            List<CheckJob> jobs = For(truck);

            Assert.Equal(new[] { "Truck[Crate]", "Truck[Barrel]", "Truck[Crate]" }, jobs.Select(Print));
            Assert.Equal(new[] { false, false, true }, jobs.Select(job => job.Steepest));
            Assert.Null(jobs[2].Candidate);
        }

        [Fact]
        public void AJobIsTheSameWhateverElseIsChecked()
        {
            StructureDef car = _content.Structure("Car");
            CheckJob alone = For(car).Single();
            _content.Structure("Boat");
            CheckJob again = For(car).Single();

            Assert.Equal(alone.FirstPlace, again.FirstPlace);
            Assert.Equal(alone.Rolled.PlanSeed, again.Rolled.PlanSeed);

            // By the hash of "T/Car|-1|": accepted lines rest on the place staying the same.
            Assert.Equal(FirstPlaceOfCar, alone.FirstPlace);
        }

        private const int FirstPlaceOfCar = 32;

        private static readonly PoseDef OnItsSide = new PoseDef { Roll = 90, Weight = 1 }, OnItsRoof = new PoseDef { Roll = 180, Weight = 1 };

        [Fact]
        public void EachPoseHasItsOwnJobs()
        {
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Pool("Loads", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 2 }, OnItsSide, OnItsRoof);
            truck.Slots.Add(PlanContent.Slot("Loads", PlanContent.Pinned(0, 1, 0)));

            List<StructureDef> forms = CheckJobs.Forms(truck, true);
            Assert.Equal(new[] { "", ", pose 2", ", pose 3" }, forms.Select(form => form.PoseText));
            Assert.Same(truck, forms[0]);
            Assert.Same(truck, Assert.Single(CheckJobs.Forms(truck, false)));

            Assert.Equal(new[] { "Truck[Crate]", "Truck[Barrel]" }, For(truck).Select(Print));
            Assert.Equal(new[] { "Truck, pose 2[Crate]", "Truck, pose 2[Barrel]" }, For(forms[1]).Select(Print));
            Assert.Equal(new[] { "Truck, pose 3[Crate]", "Truck, pose 3[Barrel]" }, For(forms[2]).Select(Print));
            Assert.All(For(forms[2]), job => Assert.Same(forms[2], job.Structure));

            // Each pose has its own ground.
            List<CheckJob> jobs = forms.SelectMany(For).ToList();
            Assert.Equal(6, jobs.Select(job => job.Rolled.PlanSeed).Distinct().Count());
        }

        [Fact]
        public void ALoosePoseIsAlsoWantedOnSteepGround()
        {
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 2 }, OnItsSide), tipped = truck.Poses[1].Structure;
            tipped.Piece = PlanBuilder.Box(2, 2, 5).Build().Piece;

            List<CheckJob> jobs = For(tipped);

            Assert.Equal(new[] { "Truck, pose 2", "Truck, pose 2" }, jobs.Select(Print));
            Assert.Equal(new[] { false, true }, jobs.Select(job => job.Steepest));
            Assert.All(jobs, job => Assert.Same(tipped, job.Structure));
        }

        [Fact]
        public void APoseThatIsWrittenTwiceIsCheckedOnce()
        {
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 2 }, new PoseDef { Yaw = 360, Weight = 1 });

            Assert.Same(truck, Assert.Single(CheckJobs.Forms(truck, true)));
        }

        [Fact]
        public void ACandidateComesInEachOfItsPoses()
        {
            _content.Structure("Car");
            _content.Posed("Truck", new PoseDef { Weight = 2 }, OnItsSide, OnItsRoof);
            _content.Pool("Vehicles", 0, PlanContent.Entry("Truck"), PlanContent.Entry("Car"));
            SlotDef slot = PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0));
            StructureDef hangar = _content.Structure("Hangar", null, slot);

            Assert.Equal(new[] { "Hangar[Truck]", "Hangar[Truck, pose 2]", "Hangar[Truck, pose 3]", "Hangar[Car]" }, For(hangar).Select(Print));

            slot.Poses = false;
            Assert.Equal(new[] { "Hangar[Truck]", "Hangar[Car]" }, For(hangar).Select(Print));
        }

        [Fact]
        public void ACandidateComesAtEachYawOfItsPin()
        {
            _content.Structure("Car");
            _content.Structure("Van");
            _content.Pool("Vehicles", 0, PlanContent.Entry("Car"), PlanContent.Entry("Van"));
            PinnedPlacement deck = PlanContent.Pinned(0, 1, 0), ground = PlanContent.Pinned(9, 0, 0, true);
            deck.Yaws = new List<float> { 0, 180 };
            ground.Yaw = 45;
            ground.Yaws = new List<float> { 45, 225 };
            StructureDef hangar = _content.Structure("Hangar", null, PlanContent.Slot("Vehicles", deck), PlanContent.Slot("Car", ground));

            List<CheckJob> jobs = For(hangar);

            Assert.Equal(new[]
            {
                "Hangar[Car at 0 Car at 45]", "Hangar[Car at 180 Car at 45]", "Hangar[Van at 0 Car at 45]", "Hangar[Van at 180 Car at 45]",
                "Hangar[Car at 0 Car at 45]", "Hangar[Car at 0 Car at 225]",
            }, jobs.Select(Print));
            Assert.Equal(new[] { 0, 0, 0, 0, 1, 1 }, jobs.Select(job => job.Slot));
            Assert.Equal(6, jobs.Select(job => job.Rolled.PlanSeed).Distinct().Count());

            // What is asked for is what stands there.
            var planning = new PlanJob(jobs[1].Rolled, new FlatTerrain(), new Vector3D(10, 20, 30));
            Assert.Equal(PlanState.Planned, planning.Step(int.MaxValue));
            Assert.Equal(-1, Vector3D.Dot(planning.Plan.Pieces[0].World.Forward, planning.Plan.Pieces[1].World.Forward), 6);
        }

        [Fact]
        public void WhatIsAsBuiltKeepsItsPlace()
        {
            _content.Structure("Car");
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 2 }, OnItsSide);
            _content.Pool("Vehicles", 0, PlanContent.Entry("Car"), PlanContent.Entry("Truck"));
            PinnedPlacement deck = PlanContent.Pinned(0, 1, 0);
            deck.Yaws = new List<float> { 0, 180 };
            StructureDef hangar = _content.Structure("Hangar", null, PlanContent.Slot("Vehicles", deck));

            // Accepted lines rest on the place, so the text a job's is worked out from doesn't change.
            Action<CheckJob, string> isBy = (job, text) =>
            {
                uint hash = CheckJobs.Hash(text);
                Assert.Equal((int)(hash % CheckPlaces.Count), job.FirstPlace);
                Assert.Equal(ClusterRoll.RollStructure(_content.Registry, hangar, PlanContent.EarthLike, (int)(hash & int.MaxValue)).PlanSeed, job.Rolled.PlanSeed);
            };
            List<CheckJob> jobs = For(hangar);
            isBy(jobs[0], "T/Hangar|0|T/Car");
            isBy(jobs[1], "T/Hangar|0|T/Car|180");
            isBy(jobs[2], "T/Hangar|0|T/Truck");
            isBy(jobs[3], "T/Hangar|0|T/Truck|180");
            isBy(jobs[4], "T/Hangar|0|T/Truck, pose 2");
            isBy(jobs[5], "T/Hangar|0|T/Truck, pose 2|180");
            isBy(For(truck)[0], "T/Truck|-1|");
            isBy(For(truck.Poses[1].Structure)[0], "T/Truck, pose 2|-1|");
        }

        [Fact]
        public void FirstPlacesDiffer()
        {
            var places = new HashSet<int>();
            for (int i = 0; i < 40; i++)
                places.Add(For(_content.Structure("Piece " + i)).Single().FirstPlace);

            Assert.All(places, place => Assert.InRange(place, 0, CheckPlaces.Count - 1));
            Assert.Contains(places, place => place >= CheckPlaces.Count * 3 / 4);
            Assert.True(places.Count > 30, places.Count + " different places for 40 structures");
        }

        [Fact]
        public void ThePlanKeepsToTheRadiusOfWhatIsInTheSlot()
        {
            _content.Structure("Car");
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Car", PlanContent.Pinned(500, 0, 0, true), chance: 0));

            CheckJob job = For(shed).Single();
            var planning = new PlanJob(job.Rolled, new FlatTerrain(), new Vector3D(10, 20, 30));

            Assert.Equal(PlanState.Planned, planning.Step(int.MaxValue));
            Assert.Equal(new[] { "Shed", "Car" }, planning.Plan.Pieces.Select(piece => piece.Structure.Id));
            Assert.Empty(planning.Plan.Dropped);
            Assert.InRange(planning.Plan.Radius, 500, job.Rolled.RadiusBound);
        }
    }
}
