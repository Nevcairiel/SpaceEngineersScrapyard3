using System;
using System.Collections.Generic;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Commands
{
    public class ClusterListTests
    {
        // An admin on the equator, on the side of the planet that faces +X: north is -Y, as
        // HUD Compass has it, and east is +Z (the right of one who faces north, Forward x Up).
        private static readonly Vector3D Admin = new Vector3D(60000, 0, 0);
        private static readonly Vector3D Up = new Vector3D(1, 0, 0);

        private readonly ClusterTable _table = new ClusterTable();

        private ClusterRecord Open(Vector3D centre, bool theme = true, int seed = 42, long? id = null)
        {
            var plan = new ClusterPlan
            {
                Theme = theme ? new ThemeDef { Mod = "ScrapyardExample", Id = "Farm" } : null,
                Seed = seed,
                Site = centre,
                Centre = centre,
                Radius = 60,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "ScrapyardExample", Id = "(NPC-SY) KCLang Truck #03" } });
            return _table.Open(id ?? _table.TakeId(), plan);
        }

        private void Add(ClusterRecord record, long entityId, bool ownable)
        {
            _table.Add(record.Id, new TrackedGrid { EntityId = entityId, Structure = record.Structure, Ownable = ownable });
        }

        [Fact]
        public void ALineNamesTheClusterAndWhereItIs()
        {
            ClusterRecord record = Open(Admin + new Vector3D(0, -100, 0), seed: -7);
            Add(record, 10, true);
            Add(record, 11, false);
            _table.Placed(record.Id);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.Equal(new[] { "cluster 1: Farm (ScrapyardExample), seed -7, 2 grids, 1 counting, 100 m N", "1 live, 0 ended within 10000 m" }, lines);
        }

        [Fact]
        public void AStructureSpawnedAloneIsNamedByItsStructure()
        {
            ClusterRecord record = Open(Admin + new Vector3D(0, 0, 250.4), theme: false, seed: 5);
            Add(record, 10, true);

            Assert.Equal("cluster 1: (NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, 1 grids, 1 counting, 250 m E, being placed",
                ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void TheGridsThatCountAreCountedByTheTablesRule()
        {
            ClusterRecord mixed = Open(Admin + new Vector3D(0, 100, 0));
            Add(mixed, 10, true);
            Add(mixed, 11, true);
            Add(mixed, 12, false);
            _table.Placed(mixed.Id);
            _table.SetClaimed(10, true);

            // Of unownable grids only: every grid counts.
            ClusterRecord fences = Open(Admin + new Vector3D(0, 200, 0));
            Add(fences, 20, false);
            Add(fences, 21, false);
            _table.Placed(fences.Id);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.Contains("3 grids, 1 counting", lines[0]);
            Assert.Contains("2 grids, 2 counting", lines[1]);
        }

        // A cluster that has ended, with its entry at the centre: ids 1 and up.
        private void End(Vector3D centre)
        {
            _table.Placed(Open(centre).Id);
        }

        [Fact]
        public void NearestFirstAndTenAtMost()
        {
            End(Admin + new Vector3D(0, -500, 0));
            End(Admin + new Vector3D(0, -20000, 0));

            // Opened from the farthest to the nearest, the last two out of reach: ids 3 to 15.
            for (int i = 13; i >= 1; i--)
                Add(Open(Admin + new Vector3D(0, -i * 1000.0, 0)), i, true);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 11000);

            Assert.Equal(11, lines.Count);
            for (int i = 0; i < 10; i++)
                Assert.EndsWith(", " + (i + 1) * 1000 + " m N, being placed", lines[i]);
            Assert.StartsWith("cluster 15: ", lines[0]);
            Assert.StartsWith("cluster 6: ", lines[9]);
            Assert.Equal("11 live, 1 ended within 11000 m; the nearest 10 are listed, 1 more is not", lines[10]);
        }

        [Fact]
        public void AllNearAreListedWhenTheyAreTenAtMost()
        {
            for (int i = 1; i <= 10; i++)
                Open(Admin + new Vector3D(0, -i * 100.0, 0));

            Assert.Equal("10 live, 0 ended within 10000 m", ClusterList.Lines(_table, Admin, Up, 10000)[10]);
        }

        [Fact]
        public void MoreNearThanListedAreCountedInTheTotals()
        {
            for (int i = 1; i <= 12; i++)
                Open(Admin + new Vector3D(0, -i * 100.0, 0));

            Assert.Equal("12 live, 0 ended within 10000 m; the nearest 10 are listed, 2 more are not", ClusterList.Lines(_table, Admin, Up, 10000)[10]);
        }

        [Fact]
        public void TheSameDistanceInTheOrderOfTheIds()
        {
            // Opened out of the order of their ids, all 100 m away: the list puts them in it.
            Open(Admin + new Vector3D(0, 100, 0), id: 9);
            Open(Admin + new Vector3D(0, -100, 0), id: 5);
            Open(Admin + new Vector3D(0, 0, 100), id: 7);

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.StartsWith("cluster 5: ", lines[0]);
            Assert.StartsWith("cluster 7: ", lines[1]);
            Assert.StartsWith("cluster 9: ", lines[2]);
        }

        [Fact]
        public void TheDistanceIsTheStraightLine()
        {
            // 300 m up and 400 m north: 500 m away, and north.
            Open(Admin + new Vector3D(300, -400, 0));

            Assert.Contains(", 500 m N,", ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void TheDistanceIsWithinAsGiven()
        {
            Open(Admin + new Vector3D(0, 2.4, 0));

            Assert.Equal(new[] { "0 live, 0 ended within 2.25 m" }, ClusterList.Lines(_table, Admin, Up, 2.25));
        }

        [Fact]
        public void TheDistanceIsWrittenAsGivenAndShortAtTheExtremes()
        {
            Assert.Equal(new[] { "0 live, 0 ended within 2.25 m" }, ClusterList.Lines(_table, Admin, Up, 2.25));
            Assert.Equal(new[] { "0 live, 0 ended within 123456.789 m" }, ClusterList.Lines(_table, Admin, Up, 123456.789));
            Assert.Equal(new[] { "0 live, 0 ended within 0.0001 m" }, ClusterList.Lines(_table, Admin, Up, 0.0001));
            Assert.Equal(new[] { "0 live, 0 ended within 1E-30 m" }, ClusterList.Lines(_table, Admin, Up, 1e-30));
            Assert.Equal(new[] { "0 live, 0 ended within 1E+308 m" }, ClusterList.Lines(_table, Admin, Up, 1e308));
        }

        [Fact]
        public void ARecordWhoseCentreIsNoNumberIsCountedAndNamedApart()
        {
            // Only a damaged save gives such a centre: its distance is no number, so it is not
            // within any distance, and the list says so rather than leave it out unsaid.
            Open(Admin + new Vector3D(0, -100, 0));
            Open(new Vector3D(double.NaN, 0, 0));
            Open(new Vector3D(0, double.PositiveInfinity, 0));

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000);

            Assert.Equal(3, lines.Count);
            Assert.StartsWith("cluster 1: ", lines[0]);
            Assert.Equal("1 live, 0 ended within 10000 m", lines[1]);
            Assert.Equal("2 live clusters have a centre that is not a finite number and are not listed: 2, 3", lines[2]);
        }

        [Fact]
        public void OneRecordWhoseCentreIsNoNumber()
        {
            Open(new Vector3D(double.NaN, 0, 0));

            Assert.Equal(new[] { "0 live, 0 ended within 10000 m", "1 live cluster has a centre that is not a finite number and is not listed: 1" },
                ClusterList.Lines(_table, Admin, Up, 10000));
        }

        [Fact]
        public void NothingNearby()
        {
            Assert.Equal(new[] { "0 live, 0 ended within 10000 m" }, ClusterList.Lines(_table, Admin, Up, 10000));
        }

        [Fact]
        public void WithoutAPlaceEveryRecordInTheOrderItWasOpened()
        {
            End(new Vector3D(1e9, 0, 0));
            for (int i = 0; i < 12; i++)
                Open(Admin + new Vector3D(0, -(12 - i) * 100000.0, 0), seed: i);

            List<string> lines = ClusterList.Lines(_table, null, Vector3D.Zero, 10000);

            Assert.Equal(13, lines.Count);
            Assert.Equal("cluster 2: Farm (ScrapyardExample), seed 0, 0 grids, 0 counting, being placed", lines[0]);
            Assert.StartsWith("cluster 13: ", lines[11]);
            Assert.Equal("12 live, 1 ended", lines[12]);
        }

        [Theory]
        [InlineData(0, 100, 0, "N")]
        [InlineData(0, 100, 100, "NE")]
        [InlineData(0, 0, 100, "E")]
        [InlineData(0, -100, 100, "SE")]
        [InlineData(0, -100, 0, "S")]
        [InlineData(0, -100, -100, "SW")]
        [InlineData(0, 0, -100, "W")]
        [InlineData(0, 100, -100, "NW")]
        // What is above or below is left out: the bearing is along the ground.
        [InlineData(5000, 100, -1, "N")]
        // Up to half way to the next point, the nearer one.
        [InlineData(0, 100, 41, "N")]
        [InlineData(0, 100, 42, "NE")]
        public void TheEightPoints(double up, double north, double east, string name)
        {
            // Here north is -Y and east +Z.
            Assert.Equal(name, ClusterList.Bearing(new Vector3D(up, -north, east), Up));
        }

        [Fact]
        public void ElsewhereOnThePlanetNorthIsTowardsThePoleAtMinusY()
        {
            // At 45 degrees on the side that faces -Z, between the equator and the pole at +Y:
            // north is down the slope away from +Y, east is +X.
            Vector3D up = Vector3D.Normalize(new Vector3D(0, 1, -1));
            Vector3D north = Vector3D.Normalize(new Vector3D(0, -1, -1));

            Assert.Equal("N", ClusterList.Bearing(north * 100, up));
            Assert.Equal("E", ClusterList.Bearing(new Vector3D(100, 0, 0), up));
            Assert.Equal("S", ClusterList.Bearing(-north * 100, up));
        }

        [Fact]
        public void WhatTheListCalledSouthEastHudCompassPutToTheNorthWest()
        {
            // Hendrik's hand test of 2026-12-11: a cluster that /sy clusters put to the SE stood
            // to the NW by the mod HUD Compass. With north at +Y, as the list had it, this
            // offset was SE; the compass puts it to the NW, and so does the list now.
            var offset = new Vector3D(0, -100, -100);

            Assert.Equal("NW", HudCompass(Admin, Vector3D.Zero, 60000, offset));
            Assert.Equal("NW", ClusterList.Bearing(offset, Up));
        }

        [Fact]
        public void TheBearingIsThePointHudCompassShowsAheadOfOneWhoLooksThatWay()
        {
            // Three places on a planet at the world's origin and one away from it, and
            // directions along the ground from each: the world's axes and some between them.
            var places = new[]
            {
                new { Centre = Vector3D.Zero, Player = new Vector3D(60000, 0, 0) },
                new { Centre = Vector3D.Zero, Player = Vector3D.Normalize(new Vector3D(0.3, 0.5, -0.8)) * 60000 },
                new { Centre = Vector3D.Zero, Player = Vector3D.Normalize(new Vector3D(-0.6, -0.7, 0.2)) * 60000 },
                new { Centre = new Vector3D(1e6, -2e5, 3e5), Player = new Vector3D(1e6, -2e5, 3e5) + Vector3D.Normalize(new Vector3D(-0.2, 0.4, 0.9)) * 30000 },
            };
            var directions = new List<Vector3D>();
            for (int x = -1; x <= 1; x++)
                for (int y = -2; y <= 2; y++)
                    for (int z = -1; z <= 1; z++)
                        directions.Add(new Vector3D(x, y * 0.5, z));

            int compared = 0;
            foreach (var place in places)
            {
                Vector3D up = Vector3D.Normalize(place.Player - place.Centre);
                foreach (Vector3D direction in directions)
                {
                    Vector3D level = direction - up * Vector3D.Dot(direction, up);
                    if (level.Length() < 0.1)
                        continue;
                    Vector3D offset = Vector3D.Normalize(level) * 500;
                    float fromMiddle;
                    string shown = HudCompass(place.Player, place.Centre, 60000, offset, out fromMiddle);

                    // Near the edge between two points the compass's floats may tip either way.
                    if (fromMiddle > 0.1f)
                        continue;
                    Assert.Equal(shown, ClusterList.Bearing(offset, up));
                    compared++;
                }
            }

            Assert.True(compared > 100, compared + " directions compared");
        }

        private static string HudCompass(Vector3D player, Vector3D centre, double radius, Vector3D look)
        {
            float fromMiddle;
            return HudCompass(player, centre, radius, look, out fromMiddle);
        }

        // The point that the mod HUD Compass (Steam workshop 1469072169, Client.Draw) shows in
        // the middle of its strip for one at the player's place who looks along the offset:
        // its own arithmetic, step for step, in its floats, for the eight points of the strip.
        // fromMiddle: how far that point stands from the middle, in the strip's units, in which
        // two neighbouring points are 0.25 apart.
        private static string HudCompass(Vector3D player, Vector3D centre, double radius, Vector3D look, out float fromMiddle)
        {
            Vector3D relativePlayerPos = player - centre;
            Vector3 relativePlayerPosNormal = relativePlayerPos / relativePlayerPos.Length();
            Vector3D relativeNorth = centre + new Vector3D(0f, radius, 0f);
            Vector3D side1 = relativeNorth - player;
            Vector3D side2 = centre - player;
            Vector3D cross = Vector3D.Cross(side1, side2);
            Vector3D playerRelativeNorth = Vector3D.Cross(cross, side2);
            Vector3 playerRelativeNorthNormal = playerRelativeNorth / playerRelativeNorth.Length();

            var baseSouth = new Vector3(0f, 1f, 0f);
            Matrix offset;
            Matrix.CreateRotationFromTwoVectors(ref relativePlayerPosNormal, ref baseSouth, out offset);
            Vector3 forward = Vector3.Transform((Vector3)look, offset);
            Vector3 north = Vector3.Transform(playerRelativeNorthNormal, offset);

            float playerAzimuth, playerElevation, northAzimuth, northElevation;
            Vector3.GetAzimuthAndElevation(forward, out playerAzimuth, out playerElevation);
            Vector3.GetAzimuthAndElevation(north, out northAzimuth, out northElevation);
            float pi = (float)Math.PI;
            float compass = (playerAzimuth + pi) - (northAzimuth + pi);
            if (compass < 0)
                compass = pi * 2 + compass;
            else if (compass > pi * 2)
                compass = compass - pi * 2;
            compass = (compass - pi) / pi;

            // The mod's characters and their offsets; a character is drawn at the compass plus
            // its offset, wrapped into -1 to 1, and 0 is the middle.
            string[] characters = { "S", "SE", "E", "NE", "N", "NW", "W", "SW" };
            float[] offsets = { 0f, -0.25f, -0.5f, -0.75f, -1f, 0.75f, 0.5f, 0.25f };
            string shown = null;
            fromMiddle = float.MaxValue;
            for (int i = 0; i < characters.Length; i++)
            {
                float at = compass + offsets[i];
                if (at < -1)
                    at = 2 + at;
                else if (at > 1)
                    at = at - 2;
                if (Math.Abs(at) < fromMiddle)
                {
                    fromMiddle = Math.Abs(at);
                    shown = characters[i];
                }
            }

            return shown;
        }

        [Fact]
        public void NoBearingAtAPoleNorRightBelowNorWithoutAPlanet()
        {
            Assert.Null(ClusterList.Bearing(new Vector3D(100, 0, 0), new Vector3D(0, 1, 0)));
            Assert.Null(ClusterList.Bearing(new Vector3D(-300, 0.5, 0.5), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), Vector3D.Zero));
        }

        [Fact]
        public void NoBearingForWhatIsNoNumber()
        {
            Assert.Null(ClusterList.Bearing(new Vector3D(double.NaN, 100, 0), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, double.PositiveInfinity), Up));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), new Vector3D(double.NaN, 0, 0)));
            Assert.Null(ClusterList.Bearing(new Vector3D(0, 100, 0), new Vector3D(1, double.NegativeInfinity, 0)));
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAPlayerGetsTheFirstTenOpened()
        {
            End(new Vector3D(1e9, 0, 0));
            for (int i = 0; i < 12; i++)
                Open(Admin + new Vector3D(0, -(12 - i) * 100000.0, 0), seed: i);

            List<string> lines = ClusterList.Unplaced(_table, false);

            Assert.Equal(12, lines.Count);
            Assert.Equal("cluster 2: Farm (ScrapyardExample), seed 0, 0 grids, 0 counting, being placed", lines[0]);
            Assert.StartsWith("cluster 11: ", lines[9]);
            Assert.Equal("12 live, 1 ended", lines[10]);
            Assert.Equal("you have no place in the world, so the clusters are listed as they were opened, without distances, the first 10; 2 more are not listed", lines[11]);
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAPlayerIsToldWithinWasNotApplied()
        {
            Open(Admin);

            List<string> lines = ClusterList.Unplaced(_table, true);

            Assert.Equal(3, lines.Count);
            Assert.Equal("1 live, 0 ended", lines[1]);
            Assert.Equal("you have no place in the world, so the clusters are listed as they were opened, without distances. within needs a place and was not applied", lines[2]);
        }

        [Fact]
        public void WithoutAPlaceOfTheirOwnAndNoClusters()
        {
            Assert.Equal(new[] { "0 live, 0 ended", "you have no place in the world, so the clusters are listed as they were opened, without distances" },
                ClusterList.Unplaced(_table, false));
        }

        [Fact]
        public void ALineWithoutABearingHasTheDistanceAlone()
        {
            Open(Admin + new Vector3D(-40, 0, 0));

            Assert.EndsWith(", 40 m, being placed", ClusterList.Lines(_table, Admin, Up, 10000)[0]);
        }

        [Fact]
        public void AKeyWithoutAModIsShownAsItIs()
        {
            ClusterRecord record = Open(Admin);
            record.Theme = "Farm";

            Assert.StartsWith("cluster 1: Farm, seed 42,", ClusterList.Lines(_table, null, Vector3D.Zero, 10000)[0]);
        }

        // --- loot that is still due: the word after the id, before the name ---

        // A placed Farm at the offset from the admin, of one counting grid.
        private ClusterRecord Placed(Vector3D offset, bool theme = true, int seed = 42)
        {
            ClusterRecord record = Open(Admin + offset, theme, seed);
            Add(record, 100 + record.Id, true);
            _table.Placed(record.Id);
            return record;
        }

        [Fact]
        public void APendingAndANotPendingClusterFromAPlace()
        {
            Placed(new Vector3D(0, -100, 0), seed: 1);
            Placed(new Vector3D(0, 0, 200), seed: 2);
            var due = new HashSet<long> { 2 };

            List<string> lines = ClusterList.Lines(_table, Admin, Up, 10000, due.Contains);

            Assert.Equal(new[]
            {
                "cluster 1: Farm (ScrapyardExample), seed 1, 1 grids, 1 counting, 100 m N",
                "cluster 2: [loot due] Farm (ScrapyardExample), seed 2, 1 grids, 1 counting, 200 m E",
                "2 live, 0 ended within 10000 m",
            }, lines);
        }

        [Fact]
        public void APendingAndANotPendingClusterInTheServersList()
        {
            Placed(new Vector3D(0, -100, 0), seed: 1);
            Placed(new Vector3D(0, 0, 200), seed: 2);
            var due = new HashSet<long> { 1 };

            List<string> lines = ClusterList.Lines(_table, null, Vector3D.Zero, 10000, due.Contains);

            Assert.Equal(new[]
            {
                "cluster 1: [loot due] Farm (ScrapyardExample), seed 1, 1 grids, 1 counting",
                "cluster 2: Farm (ScrapyardExample), seed 2, 1 grids, 1 counting",
                "2 live, 0 ended",
            }, lines);
        }

        [Fact]
        public void APendingAndANotPendingClusterWithoutAPlace()
        {
            Placed(new Vector3D(0, -100, 0), seed: 1);
            Placed(new Vector3D(0, 0, 200), seed: 2);
            var due = new HashSet<long> { 2 };

            List<string> lines = ClusterList.Unplaced(_table, false, due.Contains);

            Assert.Equal(new[]
            {
                "cluster 1: Farm (ScrapyardExample), seed 1, 1 grids, 1 counting",
                "cluster 2: [loot due] Farm (ScrapyardExample), seed 2, 1 grids, 1 counting",
                "2 live, 0 ended",
                "you have no place in the world, so the clusters are listed as they were opened, without distances",
            }, lines);
        }

        [Fact]
        public void APendingStructureSpawnedAlone()
        {
            Placed(new Vector3D(0, 0, 250.4), theme: false, seed: 5);

            Assert.Equal(new[]
            {
                "cluster 1: [loot due] (NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, 1 grids, 1 counting, 250 m E",
                "1 live, 0 ended within 10000 m",
            }, ClusterList.Lines(_table, Admin, Up, 10000, id => true));
        }

        [Fact]
        public void NoPredicateOrOneThatSaysNoGivesThePlainLines()
        {
            Placed(new Vector3D(0, -100, 0), seed: 1);
            Open(Admin + new Vector3D(0, 0, 200), seed: 2);
            var plain = new[]
            {
                "cluster 1: Farm (ScrapyardExample), seed 1, 1 grids, 1 counting, 100 m N",
                "cluster 2: Farm (ScrapyardExample), seed 2, 0 grids, 0 counting, 200 m E, being placed",
                "2 live, 0 ended within 10000 m",
            };

            Assert.Equal(plain, ClusterList.Lines(_table, Admin, Up, 10000));
            Assert.Equal(plain, ClusterList.Lines(_table, Admin, Up, 10000, null));
            Assert.Equal(plain, ClusterList.Lines(_table, Admin, Up, 10000, id => false));
            Assert.Equal(new[]
            {
                "cluster 1: Farm (ScrapyardExample), seed 1, 1 grids, 1 counting",
                "cluster 2: Farm (ScrapyardExample), seed 2, 0 grids, 0 counting, being placed",
                "2 live, 0 ended",
            }, ClusterList.Lines(_table, null, Vector3D.Zero, 10000, id => false));
            Assert.Equal(new[]
            {
                "cluster 1: Farm (ScrapyardExample), seed 1, 1 grids, 1 counting",
                "cluster 2: Farm (ScrapyardExample), seed 2, 0 grids, 0 counting, being placed",
                "2 live, 0 ended",
                "you have no place in the world, so the clusters are listed as they were opened, without distances",
            }, ClusterList.Unplaced(_table, false, id => false));
            Assert.Equal(ClusterList.Unplaced(_table, true), ClusterList.Unplaced(_table, true, null));
        }

        [Fact]
        public void ARecordBeingPlacedWithItsWord()
        {
            // The session's queue has no cluster whose job runs; the list shows what it is told.
            Open(Admin + new Vector3D(0, -100, 0), seed: 3);

            Assert.Equal("cluster 1: [loot due] Farm (ScrapyardExample), seed 3, 0 grids, 0 counting, 100 m N, being placed",
                ClusterList.Lines(_table, Admin, Up, 10000, id => true)[0]);
        }

        [Fact]
        public void TheWordChangesNothingElseOfTheList()
        {
            End(Admin + new Vector3D(0, -500, 0));
            End(Admin + new Vector3D(0, -20000, 0));
            for (int i = 13; i >= 1; i--)
                Add(Open(Admin + new Vector3D(0, -i * 1000.0, 0)), i, true);
            Open(new Vector3D(double.NaN, 0, 0));

            // Every other one pending: ids 3 to 15 the near ones, 16 nowhere.
            Func<long, bool> due = id => id % 2 == 0;
            List<string> plain = ClusterList.Lines(_table, Admin, Up, 11000);
            List<string> lines = ClusterList.Lines(_table, Admin, Up, 11000, due);

            Assert.Equal(12, lines.Count);
            for (int i = 0; i < 10; i++)
            {
                long id = 15 - i;
                string expected = due(id) ? plain[i].Replace("cluster " + id + ": ", "cluster " + id + ": [loot due] ") : plain[i];
                Assert.Equal(expected, lines[i]);
                Assert.EndsWith(", " + (i + 1) * 1000 + " m N, being placed", lines[i]);
            }

            Assert.StartsWith("cluster 14: [loot due] Farm (ScrapyardExample), seed 42, ", lines[1]);
            Assert.StartsWith("cluster 15: Farm (ScrapyardExample), seed 42, ", lines[0]);
            Assert.Equal("11 live, 1 ended within 11000 m; the nearest 10 are listed, 1 more is not", lines[10]);
            Assert.Equal("1 live cluster has a centre that is not a finite number and is not listed: 16", lines[11]);

            List<string> unplaced = ClusterList.Unplaced(_table, true, due);
            List<string> unplacedPlain = ClusterList.Unplaced(_table, true);
            Assert.Equal(12, unplaced.Count);
            Assert.Equal("cluster 3: Farm (ScrapyardExample), seed 42, 1 grids, 1 counting, being placed", unplaced[0]);
            Assert.Equal("cluster 4: [loot due] Farm (ScrapyardExample), seed 42, 1 grids, 1 counting, being placed", unplaced[1]);
            Assert.Equal(unplacedPlain.GetRange(10, 2), unplaced.GetRange(10, 2));
            Assert.Equal("you have no place in the world, so the clusters are listed as they were opened, without distances, the first 10; 4 more are not listed. within needs a place and was not applied", unplaced[11]);
        }

        [Fact]
        public void APendingLineWithAVeryLongNameKeepsItsWordWhenFitted()
        {
            // 1000 characters of three bytes each: the line is cut to the wire at its end.
            ClusterRecord record = Placed(new Vector3D(0, -100, 0), seed: 9);
            record.Theme = "ScrapyardExample/" + new string('\u754c', 1000);

            string line = ClusterList.Lines(_table, null, Vector3D.Zero, 10000, id => true)[0];
            string fitted = CommandWire.Fit(line, CommandWire.MostLineBytes);

            Assert.NotEqual(line, fitted);
            Assert.True(System.Text.Encoding.UTF8.GetByteCount(fitted) <= CommandWire.MostLineBytes);
            Assert.StartsWith("cluster 1: [loot due] " + new string('\u754c', 10), fitted);
            Assert.EndsWith("\u2026", fitted);
        }

        [Fact]
        public void TheDefaultDistance()
        {
            Assert.Equal(10000, ClusterList.DefaultWithin);
            Assert.Equal(10, ClusterList.MostListed);
        }

        [Fact]
        public void TheHelpNamesTheDefaultDistance()
        {
            // The help is a constant, which can't be made from another constant's number.
            Assert.Contains("within " + ClusterList.DefaultWithin.ToString(System.Globalization.CultureInfo.InvariantCulture) + " m of you", AdminCommands.Help);
        }
    }
}
