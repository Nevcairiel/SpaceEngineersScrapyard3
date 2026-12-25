using System.Linq;
using System.Text;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.UnitTests.Spawning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class SpawnReplyTests
    {
        private readonly FakePieceFactory _factory = new FakePieceFactory();
        private readonly ClusterPlan _plan = new ClusterPlan();

        // Pieces of the given structures, each hanging on the anchor.
        private void Pieces(params string[] ids)
        {
            foreach (string id in ids)
            {
                _plan.Pieces.Add(new PlannedPiece
                {
                    Structure = new StructureDef { Mod = "A", Id = id, Piece = new PieceMeasure { Blocks = 10 } },
                    Parent = _plan.Pieces.Count == 0 ? -1 : 0,
                });
            }
        }

        // The job for cluster 12, run until it has ended.
        private SpawnJob Run(long cluster = 12)
        {
            var job = new SpawnJob(_plan, 77, _factory, cluster);
            for (int i = 0; i < 100 && job.State == SpawnState.Running; i++)
            {
                _factory.Step++;
                job.Step(1000);
            }

            return job;
        }

        [Fact]
        public void SeverityReflectsWhatAppeared()
        {
            SpawnReply.Lines(null, null, "failed", out var severity);
            Assert.Equal(ReplySeverity.Error, severity);
            Pieces("Hangar", "Truck");
            var job = Run();
            SpawnReply.Lines(_plan, job, null, out severity);
            Assert.Equal(ReplySeverity.Normal, severity);
            _plan.Dropped.Add(new DroppedPiece());
            SpawnReply.Lines(_plan, job, null, out severity);
            Assert.Equal(ReplySeverity.Warning, severity);
            _plan.Dropped.Clear();
            _factory.Fails("Truck", "lost");
            SpawnReply.Lines(_plan, Run(), null, out severity);
            Assert.Equal(ReplySeverity.Warning, severity);
            _factory.Fails("Hangar", "lost");
            SpawnReply.Lines(_plan, Run(), null, out severity);
            Assert.Equal(ReplySeverity.Error, severity);
        }

        [Fact]
        public void TheFirstRowNamesThePose()
        {
            var car = new StructureDef { Mod = "Mod", Id = "Car" };
            var tipped = new StructureDef { Mod = "Mod", Id = "Car", Pose = new PoseDef { Number = 2, Roll = 90 } };
            var site = new Vector3D(1, 2, 3);

            Assert.Equal("Car, pose 2 (Mod), seed 7, at 1 2 3", SpawnReply.Start(car, tipped.PoseText, 7, site));
            Assert.Equal("Car (Mod), seed 7, at 1 2 3", SpawnReply.Start(car, car.PoseText, 7, site));
            // Every digit, so that the same place can be given again.
            Assert.Equal("Farm (Mod), seed -7, at 0.10000000000000001 -2.5 100000.00000000001",
                SpawnReply.Start(new ThemeDef { Mod = "Mod", Id = "Farm" }, "", -7, new Vector3D(0.1, -2.5, 100000.00000000001)));
        }

        [Fact]
        public void APlanThatIsNoneSaysWhyAlone()
        {
            Assert.Equal(new[] { "not placed: the ground is too steep" }, SpawnReply.Lines(null, null, "the ground is too steep"));
        }

        [Fact]
        public void FileLocationsStayOutOfBothFailureReplies()
        {
            Pieces("Hangar");
            _factory.Fails("Hangar", "failed at C:\\private\\file");
            Assert.DoesNotContain("private", SpawnReply.Lines(_plan, Run(), null)[1]);
            Assert.DoesNotContain("private", SpawnReply.Lines(null, null, "failed at /private/file")[0]);
        }

        [Fact]
        public void AllPiecesNameTheCluster()
        {
            Pieces("Hangar", "Shed", "Fence");
            _plan.Dropped.Add(new DroppedPiece());

            Assert.Equal(new[] { "Cluster #12 spawned (3 pieces)", "1 left out" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void SomePiecesNameTheClusterBeforeTheFirstFailure()
        {
            Pieces("Hangar", "Shed", "Fence", "Silo");
            _factory.Fails("Shed", "it hit the ground");
            _factory.Fails("Silo", "no room");

            Assert.Equal(new[] { "Cluster #12 spawned (2 of 4 pieces)", "A/Shed: it hit the ground" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void OnePieceIsOnePiece()
        {
            Pieces("Hangar");

            Assert.Equal(new[] { "Cluster #12 spawned (1 piece)" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void OneOfTwoPiecesIsOneOfTwo()
        {
            Pieces("Hangar", "Shed");
            _factory.Fails("Shed", "it hit the ground");

            Assert.Equal(new[] { "Cluster #12 spawned (1 of 2 pieces)", "A/Shed: it hit the ground" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void NonePiecesNameNoCluster()
        {
            Pieces("Hangar", "Shed");
            _factory.Fails("Hangar", "it fell over");

            Assert.Equal(new[] { "Spawned 0 of 2 pieces", "A/Hangar: it fell over" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void APlanWithoutPiecesNamesNoCluster()
        {
            Assert.Equal(new[] { "Spawned 0 pieces" }, SpawnReply.Lines(_plan, Run(), null));
        }

        [Fact]
        public void ACancelledJobWithoutAFailureEndsWithTheCluster()
        {
            Pieces("Hangar", "Shed", "Fence");
            var job = new SpawnJob(_plan, 77, _factory, 12);
            _factory.Step++;
            job.Step(1000);

            // The anchor is seen in the world; with no budget, nothing else is started.
            _factory.Step++;
            job.Step(0);
            job.Cancel();

            Assert.Empty(job.Failures);
            Assert.Equal(new[] { "Cluster #12 spawned (1 of 3 pieces)" }, SpawnReply.Lines(_plan, job, null));
        }

        [Fact]
        public void ALongIdIsWrittenWhole()
        {
            Pieces("Hangar");

            Assert.Equal("Cluster #9223372036854775807 spawned (1 piece)", SpawnReply.Lines(_plan, Run(long.MaxValue), null)[0]);
        }

        [Fact]
        public void AFailureWithMultiByteTextIsFittedToTheWireAfterTheCluster()
        {
            Pieces("Hangar", "Shed");
            _factory.Fails("Shed", string.Concat(Enumerable.Repeat("\u754C", 1000)));

            string line = SpawnReply.Lines(_plan, Run(), null)[1];
            string fitted = CommandWire.Fit(line, CommandWire.MostLineBytes);

            Assert.StartsWith("A/Shed: \u754C", fitted);
            Assert.EndsWith("\u2026", fitted);
            Assert.True(Encoding.UTF8.GetByteCount(fitted) <= CommandWire.MostLineBytes);
            Assert.True(Encoding.UTF8.GetByteCount(fitted) > CommandWire.MostLineBytes - 3);
        }
    }
}
