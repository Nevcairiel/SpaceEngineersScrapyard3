using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class LootSnapshotTests : SelectionTestBase
    {
        private static LootBlock Block(long grid, long id) =>
            new LootBlock("CargoContainer", "Small", grid, Vector3I.One, id);

        private sealed class Read : ILootRead
        {
            public LootBlock Hit = Block(7, 107);
            public bool Inventory = true;
            private bool _current;
            public int Verifications;
            public bool Current { get { Verifications++; return _current; } set { _current = value; } }
            public int Picks, Stops, Claims, Releases, Discoveries;
            public void ReleaseListing() { Releases++; }
            public bool Lost => !_current;
            public void BeginClaims() { ClaimsChanged = false; }
            public bool ClaimsChanged { get; set; }
            public int IdentityChecks;
            public bool MatchesCandidate(LootBlock block)
            {
                IdentityChecks++;
                return !Replaced.ContainsKey(block.Grid);
            }
            public List<LootBlock> Many { get; set; }
            public Action<long> During;
            public readonly HashSet<long> Owned = new();
            public readonly List<long> Listed = new();
            public readonly Dictionary<long, long[]> Groups = new();
            public readonly Dictionary<long, LootBlock> Replaced = new();

            public Read() { Current = true; }
            public string Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LootBlock hit, out bool inventory)
            {
                Picks++;
                hit = Hit;
                inventory = Inventory;
                return Hit == null ? "Ambiguous block." : null;
            }

            public string Group(long grid, out long[] members)
            {
                Discoveries++;
                members = Groups.TryGetValue(grid, out var group) ? group : new[] { grid };
                return null;
            }

            public bool Claimed(long grid) { Claims++; return Owned.Contains(grid); }

            public List<LootBlock> Blocks(long grid)
            {
                Listed.Add(grid);
                During?.Invoke(grid);
                if (Many != null) return Many;
                return new List<LootBlock> { Replaced.TryGetValue(grid, out var b) ? b : Block(grid, 100 + grid) };
            }

            public void Stop() { Stops++; Current = false; }
        }

        private readonly Read _read = new();
        private readonly ClusterRecord _cluster = new() { Id = 99, Structure = "Root/A", Theme = "Root/T" };
        private readonly StructureDef _piece = new() { Id = "Child", Mod = "AddOn" };
        private readonly ThemeDef _theme = new() { Id = "T", Mod = "Root", Loot = "Root/Theme" };
        private readonly LootRuleSet _basic = new() { Id = "Basic", Mod = "Root" };

        public LootSnapshotTests()
        {
            _content.LootRuleSets.Add(_basic.Key, _basic);
            _content.LootRuleSets.Add("Root/Theme", new LootRuleSet { Id = "Theme", Mod = "Root" });
            _content.Structures.Add("Root/A", new StructureDef { Id = "A", Mod = "Root", DefaultLoot = _basic.Key });
            _content.Structures.Add(_piece.Key, _piece);
            _content.Themes.Add(_theme.Key, _theme);
            _cluster.Grids.Add(Grid(7, -1));
            _cluster.Grids.Add(Grid(8, 1));
            _cluster.Grids.Add(Grid(6, -1));
            _cluster.Grids.Add(Grid(9, 0));
            _cluster.Grids.Add(Grid(10, 0, 2));
        }

        private TrackedGrid Grid(long id, int index, int piece = 1) =>
            new() { EntityId = id, Grid = index, Piece = piece, Structure = _piece.Key };

        private SelectionService Tracked() => new(_world, _content,
            new ClusterTable(0, 100, new[] { _cluster }, Array.Empty<EndedCluster>()));

        private LootSnapshot Capture(SelectionService service, string rules = null, bool inspect = false)
        {
            Assert.Null(LootSnapshot.Capture(service, _local, _read, _ray, inspect, rules, out var result));
            return result;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnavailableDeniedAndBadRayNeverCast(bool inspect)
        {
            void Refuse(SelectionService service, SelectionRay ray)
            {
                var read = new Read();
                Assert.NotNull(LootSnapshot.Capture(service, _local, read, ray, inspect, null, out var result));
                Assert.Null(result);
                Assert.Equal(0, read.Picks);
            }
            Refuse(null, _ray);
            Refuse(new SelectionService(_world, _content, null), _ray);
            Refuse(_service, default);
            _world.Denied = true;
            Refuse(_service, _ray);
        }

        [Fact]
        public void GuestInspectNeedsOnlyAnExactLiveInventoryAndKeepsTheParent()
        {
            Select();
            _world.Online = true;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            var guest = _world.Access.Guest(8, _world.Peer.Key);
            _read.Owned.Add(7);
            Assert.Null(LootSnapshot.Capture(_service, guest, _read, _ray, true, null, out var scan));
            Assert.Equal(107, scan.Hit.Block);
            Assert.Null(scan.Rules);
            Assert.Empty(_read.Listed);
            Assert.Equal(0, _read.Claims);
            _world.Peer = new ReportPeer(Guid.NewGuid());
            Assert.NotNull(scan.Publish(null));
            Assert.Equal(1, _read.Stops);
            Assert.Equal(1, _service.Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AmbiguousHitRefusedInBothPaths(bool inspect)
        {
            _read.Hit = null;
            Assert.NotNull(LootSnapshot.Capture(_service, _local, _read, _ray, inspect, inspect ? null : "Basic", out var scan));
            Assert.Null(scan);
            Assert.Equal(1, _read.Picks);
        }

        [Fact]
        public void ArmourSelectsForPreviewOnlyAndReplacementInvalidatesIt()
        {
            _read.Hit = new LootBlock("CubeBlock", "Armour", 7, Vector3I.Zero, 0);
            _read.Inventory = false;
            var inspect = new Read { Hit = _read.Hit, Inventory = false };
            Assert.NotNull(LootSnapshot.Capture(_service, _local, inspect, _ray, true, null, out _));
            var scan = Capture(_service, "Basic");
            Assert.False(scan.Inventory);
            Assert.Single(scan.Candidates);
            _read.Current = false;
            Assert.NotNull(scan.Publish(null));
        }

        [Fact]
        public void OwnedPasteUsesOnlyItsGroupAndAnUnambiguousNamedSet()
        {
            _read.Owned.Add(7);
            _read.Groups[7] = new long[] { 7, 3 };
            foreach (var name in new[] { null, "basic", "Unknown" })
                Assert.NotNull(LootSnapshot.Capture(_service, _local, new Read(), _ray, false, name, out _));
            _content.LootRuleSets.Add("Other/Basic", new LootRuleSet { Mod = "Other", Id = "Basic" });
            Assert.NotNull(LootSnapshot.Capture(_service, _local, new Read(), _ray, false, "Basic", out _));
            var scan = Capture(_service, _basic.Key);
            Assert.Same(_basic, scan.Rules);
            Assert.True(scan.Paste);
            Assert.Equal(new long[] { 3, 7 }, scan.Candidates.Select(b => b.Grid));
            Assert.Null(scan.Publish(id => throw new Exception()));
            Assert.Equal(0, _read.Claims);
            scan.Stop();
            scan.Stop();
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void TrackedPieceIncludesOtherGroupsAndOwnSplitsInQueueOrder()
        {
            _read.Groups[8] = new long[] { 8, 9 };
            _read.Groups[9] = _read.Groups[8];
            var scan = Capture(Tracked());
            Assert.False(scan.Paste);
            Assert.Equal("Root/Theme", scan.Rules.Key);
            Assert.Equal(new long[] { 9, 8, 6, 7 }, scan.Candidates.Select(b => b.Grid));
            Assert.Equal(scan.Candidates.Select(b => b.Grid), _read.Listed);
            Assert.Null(scan.Publish(id => id == 99));
            Assert.True(scan.Pending);
            scan.Stop();
        }

        [Fact]
        public void LootReadsItAsBefore()
        {
            // A piece of a structure with poses: its loot does not depend on how it lies.
            _piece.Poses.Add(new PoseDef { Number = 1, Weight = 1, Roll = 90 });
            Assert.True(_piece.HasTurnedPose);
            TrackedPieceIncludesOtherGroupsAndOwnSplitsInQueueOrder();
        }

        [Fact]
        public void PieceOverrideWinsAndConflictingRequestFails()
        {
            _piece.Loot = _basic.Key;
            var service = Tracked();
            Assert.NotNull(LootSnapshot.Capture(service, _local, new Read(), _ray, false, "Theme", out _));
            Assert.Same(_basic, Capture(service, "Basic").Rules);
        }

        [Fact]
        public void StandaloneUsesTheAnchorDefaultForAnImportedChild()
        {
            _cluster.Theme = null;
            Assert.Same(_basic, Capture(Tracked()).Rules);
        }

        [Theory]
        [InlineData("placing")]
        [InlineData("empty")]
        [InlineData("theme")]
        [InlineData("anchor")]
        [InlineData("child")]
        [InlineData("missing set")]
        [InlineData("other piece")]
        [InlineData("untracked")]
        [InlineData("duplicate")]
        [InlineData("partial paste")]
        public void RefuseInconsistentScopeOrMissingContent(string reason)
        {
            var service = Tracked();
            switch (reason)
            {
                case "placing": _cluster.Placing = true; break;
                case "empty": _piece.Loot = ""; break;
                case "theme": _content.Themes.Clear(); break;
                case "anchor": _content.Structures.Remove(_cluster.Structure); break;
                case "child": _content.Structures.Remove(_piece.Key); break;
                case "missing set": _content.LootRuleSets.Clear(); break;
                case "other piece": _read.Groups[8] = new long[] { 8, 10 }; break;
                case "untracked": _read.Groups[7] = new long[] { 7, 55 }; break;
                case "duplicate": _cluster.Grids[1].Grid = 0; break;
                case "partial paste": _read.Hit = Block(55, 155); _read.Groups[55] = new long[] { 55, 7 }; break;
            }
            string error = LootSnapshot.Capture(service, _local, _read, _ray, false, reason == "partial paste" ? "Basic" : null, out var scan);
            // A later check refuses it too, but only this text says that waiting helps.
            if (reason == "placing") Assert.Equal("Wait for the tracked cluster to finish spawning.", error);
            else Assert.NotNull(error);
            Assert.Null(scan);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void TrackedAndLiveClaimsAreExcludedEvenAcrossSeparateComponents()
        {
            _cluster.Grids[1].Claimed = true;
            _read.Owned.Add(9);
            var scan = Capture(Tracked());
            Assert.Equal(2, scan.Excluded);
            Assert.Equal(new long[] { 6, 7 }, _read.Listed);
            _read.Owned.Remove(9);
            Assert.NotNull(scan.Publish(id => false));
            Assert.Equal(1, _read.Stops);
        }

        [Theory]
        [InlineData("replace")]
        [InlineData("split")]
        [InlineData("claim")]
        [InlineData("moved row")]
        [InlineData("access")]
        [InlineData("read")]
        public void AChangeDuringWorkCannotPublish(string reason)
        {
            var scan = Capture(Tracked());
            switch (reason)
            {
                case "replace": _read.Replaced[8] = Block(8, 555); break;
                case "split": _read.Current = false; break;
                case "claim": _cluster.Grids[0].Claimed = true; break;
                case "moved row": _cluster.Grids[1].Piece++; break;
                case "access": _world.Denied = true; break;
                case "read": _read.During = id => throw new InvalidOperationException(); break;
            }
            Assert.NotNull(scan.Publish(id => true));
            Assert.False(scan.Pending);
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void PendingIsSampledAtPublicationAndRetainedForThatSnapshot()
        {
            var service = Tracked();
            var first = Capture(service);
            bool pending = true;
            Assert.Null(first.Publish(id => pending));
            pending = false;
            Assert.True(first.Pending);
            first.Stop();
            Assert.Null(LootSnapshot.Capture(service, _local, new Read(), _ray, false, null, out var next));
            Assert.Null(next.Publish(id => pending));
            Assert.False(next.Pending);
            next.Stop();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MissingSubtypeOrIdentityCannotAuthorizeInspect(bool missing)
        {
            _read.Hit = new LootBlock("Cargo", missing ? null : "", 7, Vector3I.One, missing ? 107 : 0);
            Assert.NotNull(LootSnapshot.Capture(_service, _local, _read, _ray, true, null, out _));
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void ExcludedHitAndOtherComponentsStayOutsideTheCandidateTotals()
        {
            _read.Owned.UnionWith(new long[] { 6, 7, 8, 9 });
            var scan = Capture(Tracked());
            Assert.Equal(4, scan.Excluded);
            Assert.Empty(scan.Candidates);
            Assert.Null(scan.Publish(id => false));
            scan.Stop();
        }

        [Fact]
        public void AccessLostDuringFinalListingStopsPublication()
        {
            var scan = Capture(Tracked());
            _read.During = id => _world.Denied = true;
            Assert.NotNull(scan.Publish(id => false));
            Assert.Equal(1, _read.Stops);
        }

        [Fact]
        public void ANewSplitOutsideTheWatchedGroupsInvalidatesThePiece()
        {
            // Keep the cluster alive when adding the split, so only membership changes.
            _cluster.Grids[0].Ownable = true;
            var table = new ClusterTable(0, 100, new[] { _cluster }, Array.Empty<EndedCluster>());
            var scan = Capture(new SelectionService(_world, _content, table));
            table.Add(_cluster.Id, Grid(11, -1));
            Assert.Same(_cluster, table.Find(11, out _));
            Assert.NotNull(scan.Publish(id => false));
            Assert.Equal(1, _read.Stops);
        }

        [Theory]
        [InlineData(64)]
        [InlineData(65)]
        public void PasteGridCapIsInclusive(int count)
        {
            _read.Groups[7] = Enumerable.Range(1, count).Select(i => (long)i).ToArray();
            string error = LootSnapshot.Capture(_service, _local, _read, _ray, false, "Basic", out var scan);
            if (count > LivePiece.MaxGrids)
            {
                Assert.Contains("64", error);
                Assert.Empty(_read.Listed);
                Assert.Null(scan);
                return;
            }
            Assert.Null(error);
            Assert.Equal(count, scan.Candidates.Count);
            scan.Stop();
        }

        [Fact]
        public void PartialListingFailsAndReleasesEvenWhenTheReaderThrows()
        {
            _read.During = id => { if (id == 8) throw new InvalidOperationException(); };
            Assert.NotNull(LootSnapshot.Capture(Tracked(), _local, _read, _ray, false, null, out var result));
            Assert.Null(result);
            Assert.Equal(1, _read.Stops);
        }
    }
}
