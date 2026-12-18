using System;
using System.Diagnostics;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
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
        private int _index, _peakCalls, _peakReductions, _total;

        public GameTestStatus Update(GameTestContext context)
        {
            if (_preview == null)
            {
                var planet = ClusterPlansTest.FindPlanet();
                var terrain = new PlanetTerrain(planet);
                var site = planet.WorldMatrix.Translation + Vector3D.Right * planet.AverageRadius;
                var frame = new MapFrame(terrain, site);
                var prefab = _index == 0 ? "(NPC-SY) KCLang Truck #03" : "(NPC-SY) Rail Bridge 1A";
                StructureDef definition = null;
                foreach (var piece in ScrapyardSession.Content.Structures.Values)
                    if (piece.Prefab == prefab) { definition = piece; break; }
                if (definition == null) throw new InvalidOperationException("Missing " + prefab);
                _expected = PieceStand.At(terrain, frame, definition, Vector2D.Zero, 0.21, false);
                _preview = new StandingPreview(terrain, frame, definition, 0.21);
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
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: ground-preview samples=" + _total +
                " peak calls=" + _peakCalls + " reductions=" + _peakReductions + " ms=" + _clock.ElapsedMilliseconds);
            if (_peakCalls > 7 || _peakReductions > 5 || _total != _expected.Samples ||
                _preview.Trace == null || actual.Samples != _expected.Samples || actual.Failure != _expected.Failure ||
                actual.Low != _expected.Low || actual.High != _expected.High || actual.Slope != _expected.Slope ||
                actual.Bottom != _expected.Bottom || actual.World != _expected.World ||
                actual.Footprint.Centre != _expected.Footprint.Centre || actual.Footprint.Half != _expected.Footprint.Half)
            {
                context.Message = "Ground preview diverged from the full planner";
                return GameTestStatus.Failed;
            }
            _preview = null;
            return ++_index == 2 ? GameTestStatus.Passed : GameTestStatus.Running;
        }
    }
}
