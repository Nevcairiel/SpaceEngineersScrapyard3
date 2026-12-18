using System;
using System.Diagnostics;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // Compare independent invocations on the same planet and local map.
    public sealed class GroundPreviewTest : IGameTest
    {
        public string Name => "ground-preview";
        public int TimeoutTicks => 600;

        private readonly Stopwatch _clock = new Stopwatch();
        private StandingPreview _preview;
        private Standing _expected;
        private StructureDef _definition;
        private PlanetTerrain _terrain;
        private MapFrame _frame;
        private int _fillSamples;
        private int _index, _peakCalls, _peakReductions, _total;

        // A controlled shelf above the real planet. The two example
        // structures alone do not reach the static small-grid traversal.
        private static StructureDef Shelf()
        {
            var piece = new PieceMeasure
            {
                HasStatic = true,
                Box = new BoundingBox(new Vector3(-2, 0, -2), new Vector3(2, 8, 2))
            };
            foreach (float y in new[] { 4f, 1f, 3f })
                piece.Grids.Add(new GridMeasure { Blocks = 1,
                    Box = new BoundingBox(new Vector3(-2, y, -2), new Vector3(2, y + 1, 2)) });
            return new StructureDef { Piece = piece, MaxSlope = 90, MaxHeightVariation = 1000, GroundOffset = -5 };
        }

        public GameTestStatus Update(GameTestContext context)
        {
            if (_preview == null)
            {
                var planet = ClusterPlansTest.FindPlanet();
                var terrain = new PlanetTerrain(planet);
                var site = planet.WorldMatrix.Translation + Vector3D.Right * planet.AverageRadius;
                var frame = new MapFrame(terrain, site);
                var prefab = _index == 0 ? "(NPC-SY) KCLang Truck #03" : "(NPC-SY) Rail Bridge 1A";
                StructureDef definition = _index == 2 ? Shelf() : null;
                if (definition == null)
                    foreach (var piece in ScrapyardSession.Content.Structures.Values)
                        if (piece.Prefab == prefab) { definition = piece; break; }
                if (definition == null) throw new InvalidOperationException("Missing " + prefab);
                _expected = PieceStand.At(terrain, frame, definition, Vector2D.Zero, 0.21, false);
                _definition = definition;
                _terrain = terrain;
                _frame = frame;
                _fillSamples = Fresh(0).Samples;
                _preview = StandingPreview.ForOffsets(terrain, frame, definition, 0.21, site, false);
                _total = _peakCalls = _peakReductions = 0;
                _clock.Restart();
                return GameTestStatus.Running;
            }

            int calls = 7, reductions = 5;
            bool done = _preview.Advance(ref calls, ref reductions);
            _total += 7 - calls;
            _peakCalls = Math.Max(_peakCalls, 7 - calls);
            _peakReductions = Math.Max(_peakReductions, 5 - reductions);
            if (!done) return GameTestStatus.Running;
            _clock.Stop();
            var actual = _preview.Result.Value;
            if (_peakCalls > 7 || _peakReductions > 5 || _total != _fillSamples ||
                _preview.Trace == null || _preview.Fit == null || !Same(actual, _expected))
            {
                context.Message = "Ground preview diverged from the full planner";
                return GameTestStatus.Failed;
            }
            if (_index == 2 && (_preview.Fit.Count != 3 || actual.CheckedGrids != 1 ||
                actual.Code != StandingFailure.SmallGrid))
                throw new InvalidOperationException("The shelf did not exercise the early obstruction");
            foreach (float offset in new[] { -5f, -1.75f, -0.01f, 0, 0.25f, 2f })
            {
                Vector3D? peak;
                var replay = _preview.Fit.Evaluate(offset, out peak);
                if (!Same(replay, Fresh(offset)) || peak.HasValue != (replay.Code == StandingFailure.SmallGrid))
                    throw new InvalidOperationException("Ground replay diverged at " + offset);
            }
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: ground-preview samples=" + _total +
                " peak calls=" + _peakCalls + " reductions=" + _peakReductions + " ms=" + _clock.ElapsedMilliseconds +
                " replays=6 grids=" + _preview.Fit.Count + " requested samples=" + actual.Samples);
            _preview = null;
            return ++_index == 3 ? GameTestStatus.Passed : GameTestStatus.Running;
        }

        private Standing Fresh(float offset)
        {
            var d = new StructureDef
            {
                Piece = _definition.Piece, MaxSlope = _definition.MaxSlope,
                MaxHeightVariation = _definition.MaxHeightVariation, GroundOffset = offset,
                MinimumBurial = _definition.MinimumBurial
            };
            return PieceStand.At(_terrain, _frame, d, Vector2D.Zero, 0.21, false);
        }

        private static bool Same(Standing a, Standing b)
        {
            return a.Samples == b.Samples && a.Failure == b.Failure && a.Code == b.Code && a.Limit == b.Limit &&
                a.CheckedGrids == b.CheckedGrids && a.World == b.World && a.Low == b.Low && a.High == b.High &&
                a.Slope == b.Slope && a.Bottom == b.Bottom && a.Footprint.Centre == b.Footprint.Centre &&
                a.Footprint.Half == b.Footprint.Half && a.Footprint.Heading == b.Footprint.Heading;
        }
    }
}
