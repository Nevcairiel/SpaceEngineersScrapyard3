using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Signals;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Signals
{
    public class SignalScanTests
    {
        private readonly ThemeDef _theme = new ThemeDef { Mod = "A", Id = "Farm" };
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private readonly SignalSettings _settings = new SignalSettings { Enabled = true, DiscoveryRange = 2000, VisibleSeconds = 3 };
        private readonly ClusterTable _table = new ClusterTable();
        private readonly List<Vector3D> _players = new List<Vector3D>();
        private readonly List<SignalMarker> _markers = new List<SignalMarker>();
        private readonly SignalScan _scan;
        private int _queries;

        public SignalScanTests()
        {
            _content.Themes.Add(_theme.Key, _theme);
            _scan = new SignalScan(_table, _settings, Players);
        }

        private void Players(List<SignalPlayer> into)
        {
            _queries++;
            Assert.Empty(into);
            for (int i = 0; i < _players.Count; i++)
                into.Add(new SignalPlayer((ulong)i + 1, _players[i]));
        }

        private ClusterRecord Spawn(double x = 0, bool placing = false, bool ownable = true, bool standalone = false)
        {
            var plan = new ClusterPlan
            {
                Theme = standalone ? null : _theme,
                Centre = new Vector3D(x, 0, 0),
                Site = new Vector3D(x, 1000, 0),
                Radius = 100
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            ClusterRecord record = _table.Open(_table.TakeId(), plan);
            _table.Add(record.Id, new TrackedGrid { EntityId = record.Id, Structure = "A/Barn", Ownable = ownable });
            if (!placing)
                _table.Placed(record.Id);
            return record;
        }

        private void Expect(params long[] ids)
        {
            _scan.Select(_content, _markers);
            Assert.Equal(ids, _markers.Select(m => m.Id));
        }

        [Fact]
        public void TheFirstTickAndEvery120TicksQueryOnceForAllClusters()
        {
            Spawn();
            Spawn(10000);
            for (int tick = 1; tick <= 241; tick++)
                Assert.Equal(tick == 1 || tick == 121 || tick == 241, _scan.Update());
            Assert.Equal(3, _queries);
            Assert.True(new SignalScan(_table, _settings, Players).Update());
            Assert.Equal(4, _queries);
        }

        [Fact]
        public void AnEmptyTableSkipsTheQueryAndALaterArrivalStillDiscovers()
        {
            Assert.False(_scan.Update());
            Assert.Equal(0, _queries);
            ClusterRecord near = Spawn();
            ClusterRecord far = Spawn(50000);
            for (int tick = 2; tick <= 12001; tick++)
            {
                _table.Tick();
                _scan.Update();
            }
            Assert.Equal(100, _queries);
            Expect(near.Id, far.Id);
            _players.Add(near.Centre);
            for (int i = 0; i < 120; i++)
                _scan.Update();
            Assert.True(near.Discovered);
            _players.Clear();
            for (int i = 0; i < 12000; i++)
            {
                _table.Tick();
                _scan.Update();
            }
            Expect(far.Id);
        }

        [Fact]
        public void AFailedReadLeavesNoPartialVisitOrStalePositionAndWaitsForTheNextScan()
        {
            ClusterRecord record = Spawn();
            var scan = new SignalScan(_table, _settings, into =>
            {
                Players(into);
                if (_queries == 1)
                {
                    into.Add(new SignalPlayer(1, record.Centre));
                    throw new InvalidOperationException();
                }
            });
            Assert.Throws<InvalidOperationException>(() => scan.Update());
            Assert.False(record.Discovered);
            for (int i = 2; i <= 120; i++)
                Assert.False(scan.Update());
            Assert.Equal(1, _queries);
            Assert.True(scan.Update());
            Assert.Equal(2, _queries);
            Assert.False(record.Discovered);
        }

        [Theory]
        [InlineData(2000, 2100.01, false)]
        [InlineData(2000, 2100, true)]
        [InlineData(2000, 2099.99, true)]
        [InlineData(50, 150, true)]
        [InlineData(50, 151, false)]
        [InlineData(0, 100, true)]
        [InlineData(0, 101, false)]
        public void RangeIsMeasuredFromTheEdgeInThreeDimensions(double range, double height, bool expected)
        {
            ClusterRecord record = Spawn(6000);
            _settings.DiscoveryRange = range;
            _players.Add(record.Centre + new Vector3D(0, height, 0));
            _scan.Update();
            Assert.Equal(expected, record.Discovered);
        }

        [Theory]
        [InlineData(0, 0, 2100, true)]
        [InlineData(0, 0, 2101, false)]
        [InlineData(1500, 0, 1500, false)]
        [InlineData(1200, 1200, 1200, true)]
        [InlineData(1250, 1250, 1250, false)]
        public void DistanceUsesAllThreeAxes(double x, double y, double z, bool expected)
        {
            ClusterRecord record = Spawn();
            _players.Add(new Vector3D(x, y, z));
            _scan.Update();
            Assert.Equal(expected, record.Discovered);
        }

        [Theory]
        [InlineData(-1, 100)]
        [InlineData(-500, 100)]
        [InlineData(double.NaN, 100)]
        [InlineData(double.PositiveInfinity, 100)]
        [InlineData(double.NegativeInfinity, 100)]
        [InlineData(double.MaxValue, double.MaxValue)]
        [InlineData(1e160, 100)]
        public void AnInvalidOrOverflowingReachCannotDiscover(double range, double radius)
        {
            ClusterRecord record = Spawn();
            record.Radius = radius;
            _settings.DiscoveryRange = range;
            _players.Add(record.Centre);
            _scan.Update();
            Assert.False(record.Discovered);
        }

        [Fact]
        public void BadGeometryIsSkippedForBothDiscoveryAndSelection()
        {
            ClusterRecord[] bad = { Spawn(), Spawn(), Spawn(), Spawn(), Spawn() };
            bad[0].Centre = new Vector3D(double.NaN, 0, 0);
            bad[1].Centre = new Vector3D(0, 0, double.PositiveInfinity);
            bad[2].Radius = -1;
            bad[3].Radius = double.NaN;
            bad[4].Radius = double.PositiveInfinity;
            ClusterRecord valid = Spawn();
            Expect(valid.Id);
            _players.Add(valid.Centre);
            _scan.Update();
            Assert.True(valid.Discovered);
            Assert.All(bad, record => Assert.False(record.Discovered));
            Expect();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OneVisitorDiscoversForEveryoneRegardlessOfPlayerOrder(bool visitorFirst)
        {
            ClusterRecord a = Spawn(-2100);
            ClusterRecord b = Spawn(2100);
            ClusterRecord c = Spawn(25000);
            _players.Add(new Vector3D(double.NaN, 0, 0));
            _players.Add(Vector3D.Zero);
            _players.Add(new Vector3D(5000, 0, 0));
            if (!visitorFirst)
                _players.Reverse();
            _scan.Update();
            Assert.True(a.Discovered);
            Assert.True(b.Discovered);
            Expect(c.Id);
        }

        [Theory]
        [InlineData("world")]
        [InlineData("theme")]
        [InlineData("missing")]
        public void EnablingAfterReloadOnlyRevealsUnvisitedClusters(string disabled)
        {
            ClusterRecord visited = Spawn();
            ClusterRecord other = Spawn(5000);
            Expect(visited.Id, other.Id);
            _settings.Enabled = disabled != "world";
            _theme.Signal.Enabled = disabled != "theme";
            if (disabled == "missing")
                _content.Themes.Clear();
            Expect();
            _players.Add(visited.Centre);
            _scan.Update();
            _players.Clear();
            Assert.True(visited.Discovered);
            Assert.False(other.Discovered);

            ClusterTable loaded = TableText.Read(TableText.Write(_table), out string error);
            Assert.Null(error);
            loaded.Loaded(id => true, id => false);
            _settings.Enabled = true;
            _theme.Signal.Enabled = true;
            _content.Themes[_theme.Key] = _theme;
            var next = new SignalScan(loaded, _settings, Players);
            next.Update();
            next.Select(_content, _markers);
            Assert.Equal(other.Id, Assert.Single(_markers).Id);
        }

        [Fact]
        public void ASelectionCopiesValuesFromTheCurrentDefinitionAndClearsOnSwitchOff()
        {
            ClusterRecord record = Spawn(9000);
            Expect(record.Id);
            SignalMarker old = _markers[0];
            Assert.Equal(record.Centre, old.Centre);
            _theme.Signal.Label = "Edited";
            _theme.Signal.Colour = 1;
            Assert.Equal("Salvage", old.Label);
            Assert.Equal(0xFFC341, old.Colour);
            _content.Themes[_theme.Key] = new ThemeDef { Signal = new SignalDef { Label = "Ruins", Colour = 0 } };
            Expect(record.Id);
            Assert.Equal("Ruins", _markers[0].Label);
            Assert.Equal(0, _markers[0].Colour);
            _settings.Enabled = false;
            _scan.Select(null, _markers);
            Assert.Empty(_markers);
        }

        [Fact]
        public void StandaloneStructuresAreSilentButVisitsCount()
        {
            ClusterRecord alone = Spawn(standalone: true);
            Spawn(standalone: true).Theme = "";
            Expect();
            _players.Add(alone.Centre);
            _scan.Update();
            Assert.True(alone.Discovered);
        }

        [Fact]
        public void VisitsStartAtAnchorArrivalAndMarkersWaitForPlacement()
        {
            ClusterRecord near = Spawn(placing: true);
            ClusterRecord far = Spawn(6000, placing: true);
            ClusterRecord discarded = Spawn(placing: true);
            Expect();
            _players.Add(near.Centre);
            _scan.Update();
            Assert.True(near.Discovered);
            Assert.True(discarded.Discovered);
            _table.Discard(discarded.Id);
            _table.Placed(near.Id);
            _table.Placed(far.Id);
            ClusterRecord repeat = Spawn();
            Assert.False(repeat.Discovered);
            Expect(far.Id, repeat.Id);
        }

        [Fact]
        public void ClaimsAndGridLossUseTheTablesOwnLifetime()
        {
            ClusterRecord farm = Spawn();
            _table.Add(farm.Id, new TrackedGrid { EntityId = 99, Ownable = true });
            ClusterRecord fence = Spawn(ownable: false);
            _table.SetClaimed(farm.Id, true);
            Expect(farm.Id, fence.Id);
            _table.SetClaimed(99, true);
            Expect(fence.Id);
            _table.Remove(fence.Id);
            Expect();
        }

        [Fact]
        public void LoadDropsMissingGridsAndEndsPlacementOfSurvivors()
        {
            ClusterRecord gone = Spawn();
            ClusterRecord half = Spawn(placing: true);
            Expect(gone.Id);
            _table.Loaded(id => id == half.Id, id => false);
            Expect(half.Id);
        }
    }
}
